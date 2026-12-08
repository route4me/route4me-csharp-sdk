using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Quobject.EngineIoClientDotNet.Client.Transports;
using Quobject.SocketIoClientDotNet.Client;
using Route4MeSDK.DataTypes;
using Route4MeSDK.QueryTypes;
using Route4MeSDKLibrary;
using AddressBookContact = Route4MeSDK.DataTypes.V5.AddressBookContact;

namespace Route4MeSDK.FastProcessing
{
    /// <summary>
    ///     The class for the geocoding of bulk addresses
    /// </summary>
    public class FastBulkGeocoding : Connection
    {
        public static Connection con = new Connection();
        public string Message;

        private static List<List<AddressBookContact>> _threadPackage;
        private FastFileReading _fileReading;
        private bool _geocodedAddressesDownloadingIsDone;
        private bool _largeJsonFileProcessingIsDone;
        private ManualResetEvent _mainResetEvent;
        private int _totalCsvChunks;
        private GeocodingDownload _legacyDownload;
        private readonly Func<IGeocodingSocket> _createGeocodingSocket;
        private readonly Func<string, HttpClientHolder> _acquireHttpClientHolder;

        [Obsolete("EnableTraceSource is not used anymore. Use overloaded constructor without EnableTraceSource")]
        public FastBulkGeocoding(string ApiKey, bool EnableTraceSource = false) : this(ApiKey)
        {
        }

        public FastBulkGeocoding(string ApiKey)
            : this(ApiKey, HttpClientHolderManager.AcquireHttpClientHolder)
        {
        }

        internal FastBulkGeocoding(string ApiKey, Func<string, HttpClientHolder> acquireHttpClientHolder,
            Func<IGeocodingSocket> createGeocodingSocket = null)
        {
            _createGeocodingSocket = createGeocodingSocket ?? CreateGeocodingSocket;
            _acquireHttpClientHolder = acquireHttpClientHolder ?? throw new ArgumentNullException(nameof(acquireHttpClientHolder));
            if (ApiKey != "") apiKey = ApiKey;
            _threadPackage = new List<List<AddressBookContact>>();
        }

        public string apiKey { get; set; }

        public int CsvChunkSize { get; set; } = 300;
        public int JsonChunkSize { get; set; } = 300;
        public int ChunkPause { get; set; } = 2000;

        public string[] MandatoryFields { get; set; }

        public bool DoGeocoding { get; set; } = false;

        /// <summary>
        ///     Geocode only addresses with empty coordinates (latitude longitude)
        /// </summary>
        public bool GeocodeOnlyEmpty { get; set; } = false;


        /// <summary>
        ///     Upload and geocode large JSON file
        /// </summary>
        /// <param name="fileName">JSON file name</param>
        public void uploadAndGeocodeLargeJsonFile(string fileName)
        {
            _largeJsonFileProcessingIsDone = false;

            _fileReading = new FastFileReading();

            _fileReading.jsonObjectsChunkSize = 200;

            _fileReading.JsonFileChunkIsReady += FileReading_JsonFileChunkIsReady;

            _fileReading.JsonFileReadingIsDone += FileReading_JsonFileReadingIsDone;

            _mainResetEvent = new ManualResetEvent(false);

            _fileReading.readingChunksFromLargeJsonFile(fileName);
        }

        /// <summary>
        ///     Event handler for the JsonFileReadingIsDone event
        /// </summary>
        /// <param name="sender">Event raiser object</param>
        /// <param name="e">Event arguments of the type JsonFileReadingIsDoneArgs</param>
        private void FileReading_JsonFileReadingIsDone(object sender, FastFileReading.JsonFileReadingIsDoneArgs e)
        {
            var isDone = e.IsDone;
            if (isDone)
            {
                _largeJsonFileProcessingIsDone = true;
                _mainResetEvent.Set();
                if (_geocodedAddressesDownloadingIsDone)
                    OnGeocodingIsFinished(new GeocodingIsFinishedArgs {isFinished = true});
                // fire here event for external (test) code
            }
        }


        /// <summary>
        ///     Event handler for the JsonFileChunkIsReady event
        /// </summary>
        /// <param name="sender">Event raiser object</param>
        /// <param name="e">Event arguments of the type JsonFileChunkIsReadyArgs</param>
        private void FileReading_JsonFileChunkIsReady(object sender, FastFileReading.JsonFileChunkIsReadyArgs e)
        {
            var jsonAddressesChunk = e.AddressesChunk;

            var uploadAddressesResponse = uploadAddressesToTemporaryStorage(jsonAddressesChunk);

            if (uploadAddressesResponse != null)
            {
                var tempAddressesStorageID = uploadAddressesResponse.OptimizationProblemId;
                var addressesInChunk = (int) uploadAddressesResponse.AddressCount;

                downloadGeocodedAddresses(tempAddressesStorageID, addressesInChunk);
            }
        }

        public void uploadLargeContactsCsvFile(string fileName, out string errorString)
        {
            errorString = null;
            _totalCsvChunks = 0;

            if (!File.Exists(fileName))
            {
                errorString = "The file " + fileName + " doesn't exist.";
                return;
            }

            _fileReading = new FastFileReading();

            _fileReading.csvObjectsChunkSize = CsvChunkSize;
            _fileReading.chunkPause = ChunkPause;
            _fileReading.jsonObjectsChunkSize = JsonChunkSize;

            _fileReading.CsvFileChunkIsReady += FileReading_CsvFileChunkIsReady;

            //fileReading.CsvFileReadingIsDone += FileReading_CsvFileReadingIsDone;

            //fileReading.JsonFileChunkIsReady += FileReading_JsonFileChunkIsReady;

            _fileReading.CsvFileReadingIsDone += FileReading_CsvFileReadingIsDone;

            _mainResetEvent = new ManualResetEvent(false);

            _fileReading.readingChunksFromLargeCsvFile(fileName, out errorString);

            if ((errorString?.Length ?? 0) > 0)
                Console.WriteLine("Contacts file uploading canceled:" + Environment.NewLine + errorString);
        }

        private void FileReading_CsvFileReadingIsDone(object sender, FastFileReading.CsvFileReadingIsDoneArgs e)
        {
            var isDone = e.IsDone;
            if (isDone)
            {
                Parallel.ForEach(_threadPackage,
                    new ParallelOptions {MaxDegreeOfParallelism = Environment.ProcessorCount}, CsvFileChunkIsReady);

                _threadPackage = new List<List<AddressBookContact>>();

                /*
                largeCsvFileProcessingIsDone = true;
                mainResetEvent.Set();
                if (geocodedAddressesDownloadingIsDone)
                {
                    OnGeocodingIsFinished(new GeocodingIsFinishedArgs() { isFinished = true });
                }
                */
                // fire here event for external (test) code
            }
        }

        private void FileReading_CsvFileChunkIsReady(object sender, FastFileReading.CsvFileChunkIsReadyArgs e)
        {
            _threadPackage.Add(e.multiContacts);

            if (_threadPackage.Count > 15)
            {
                Parallel.ForEach(_threadPackage,
                    new ParallelOptions {MaxDegreeOfParallelism = Environment.ProcessorCount}, CsvFileChunkIsReady);

                _threadPackage = new List<List<AddressBookContact>>();
            }

            /* This works: 30 000 contacts in 3 min
            taskList.Add(Task.Run(() => CsvFileChunkIsReady(e.multiContacts)));

            if (taskList.Count>9)
            {
                Task.WaitAll(taskList.ToArray());

                taskList = new List<Task>();
            }
            */
        }

        private void CsvFileChunkIsReady(List<AddressBookContact> contactsChunk)
        {
            var route4Me = new Route4MeManagerV5(apiKey, _acquireHttpClientHolder);
            var route4MeV4 = new Route4MeManager(apiKey, _acquireHttpClientHolder);

            if (DoGeocoding && contactsChunk != null)
            {
                var contactsToGeocode = new Dictionary<int, AddressBookContact>();

                if (GeocodeOnlyEmpty)
                {
                    var emptyContacts = contactsChunk.Where(x => x.CachedLat == 0 && x.CachedLng == 0);
                    if (emptyContacts != null)
                        foreach (var econt in emptyContacts)
                            contactsToGeocode.Add(contactsChunk.IndexOf(econt), econt);
                }
                else
                {
                    for (var i = 0; i < (contactsChunk?.Count ?? 0); i++) contactsToGeocode.Add(i, contactsChunk[i]);
                }

                var lsAddressesToGeocode = contactsToGeocode
                    .Select(x => x.Value)
                    .Select(x => x.Address1 +
                                 ((x?.AddressCity?.Length ?? 0) > 0 ? ", " + x.AddressCity : "") +
                                 ((x?.AddressStateId?.Length ?? 0) > 0 ? ", " + x.AddressStateId : "") +
                                 ((x?.AddressZip?.Length ?? 0) > 0 ? ", " + x.AddressZip : "") +
                                 ((x?.AddressCountryId?.Length ?? 0) > 0 ? ", " + x.AddressCountryId : "")
                    )
                    .ToList();

                var addressesToGeocode = string.Join(Environment.NewLine, lsAddressesToGeocode);

                var geoParams = new GeocodingParameters
                {
                    Addresses = addressesToGeocode,
                    ExportFormat = "json"
                };

                var geocodedAddresses = route4MeV4.BatchGeocodingAsync(geoParams, out var errorString);

                if ((geocodedAddresses?.Length ?? 0) > 50)
                {
                    var geocodedObjects =
                        JsonConvert.DeserializeObject<GeocodingResponse[]>(geocodedAddresses).ToList();

                    // If returned objects not equal to input contacts, remove with duplicated original
                    if (geocodedObjects != null && geocodedObjects.Count > contactsToGeocode.Count)
                    {
                        var dupicates = new List<GeocodingResponse>();

                        for (var i = 1; i < geocodedObjects.Count; i++)
                            if (geocodedObjects[i].Original == geocodedObjects[i - 1].Original)
                                dupicates.Add(geocodedObjects[i]);

                        foreach (var duplicate in dupicates) geocodedObjects.Remove(duplicate);
                    }

                    if (geocodedObjects != null && geocodedObjects.Count == contactsToGeocode.Count)
                    {
                        var indexList = contactsToGeocode.Keys.ToList();

                        for (var i = 0; i < geocodedObjects.Count; i++)
                        {
                            contactsChunk[indexList[i]].CachedLat = geocodedObjects[i].Lat;
                            contactsChunk[indexList[i]].CachedLng = geocodedObjects[i].Lng;
                        }
                    }
                }
            }

            var contactParams = new Route4MeManagerV5.BatchCreatingAddressBookContactsRequest
            {
                Data = contactsChunk.ToArray()
            };

            var response = route4Me.BatchCreateAdressBookContacts(
                contactParams,
                MandatoryFields,
                out var resultResponse);

            if (response?.status ?? false) Interlocked.Add(ref _totalCsvChunks, contactsChunk.Count);

            Console.WriteLine(
                response?.status ?? false
                    ? _totalCsvChunks + " address book contacts added to database"
                    : "Faild to add " + contactsChunk.Count + " address book contacts");

            if (!(response?.status ?? false))
            {
                Console.WriteLine("Exit code: " + resultResponse.ExitCode + Environment.NewLine +
                                  "Code: " + resultResponse.Code + Environment.NewLine +
                                  "Status: " + resultResponse.Status + Environment.NewLine
                );

                foreach (var msg in resultResponse.Messages)
                    Console.WriteLine(msg.Key + ": " + string.Join(", ", msg.Value));

                Console.WriteLine("Start address: " + contactsChunk[0].Address1);
                Console.WriteLine("End address: " + contactsChunk[contactsChunk.Count - 1].Address1);
                Console.WriteLine("-------------------------------");
            }
        }

        /// <summary>
        ///     Upload JSON addresses to a temporary storage
        /// </summary>
        /// <param name="streamSource">Input stream source - file name or JSON text</param>
        /// <returns>Response object of the type uploadAddressesToTemporaryStorageResponse</returns>
        public Route4MeManager.UploadAddressesToTemporaryStorageResponse uploadAddressesToTemporaryStorage(
            string streamSource)
        {
            var route4Me = new Route4MeManager(apiKey);

            //List<AddressField> lsAddresses = readLargeJsonFileOfAddresse(sFileName);

            var jsonText = "";

            if (streamSource.Contains("{") && streamSource.Contains("}"))
                jsonText = streamSource;
            else
                jsonText = readJsonTextFromLargeJsonFileOfAddresses(streamSource);

            var errorString = "";

            var uploadResponse =
                route4Me.UploadAddressesToTemporaryStorage(jsonText, out errorString);


            if (uploadResponse == null || !uploadResponse.Status) return null;

            return uploadResponse;
        }

        /// <summary>Downloads geocoded addresses before returning and raises the chunk completion events.</summary>
        /// <param name="temporaryAddressesStorageID">ID of the temporary address storage.</param>
        /// <param name="addressesInFile">Expected address count, or zero to use the server count.</param>
        public void downloadGeocodedAddresses(string temporaryAddressesStorageID, int addressesInFile)
        {
            _geocodedAddressesDownloadingIsDone = false;
            try
            {
                RunGeocodingDownloadAsync(temporaryAddressesStorageID, addressesInFile, true)
                    .GetAwaiter().GetResult();
            }
            catch (IOException error)
            {
                // The legacy void entry point reported socket failures without publishing a completed chunk.
                Debug.Print(error.Message);
            }
        }

        /// <summary>Asynchronously downloads one geocoded batch from temporary storage.</summary>
        /// <param name="temporaryAddressesStorageID">ID of the temporary address storage.</param>
        /// <param name="addressesInFile">Expected address count, or zero to use the server count.</param>
        /// <returns>The ordered addresses for this operation. Socket and response failures fault the task.</returns>
        /// <remarks>Each task owns its socket and result list. The synchronous file pipeline uses its legacy events.</remarks>
        public Task<List<AddressGeocoded>> DownloadGeocodedAddressesAsync(
            string temporaryAddressesStorageID, int addressesInFile)
        {
            return RunGeocodingDownloadAsync(temporaryAddressesStorageID, addressesInFile, false);
        }

        private async Task<List<AddressGeocoded>> RunGeocodingDownloadAsync(
            string storageId, int count, bool publishEvents)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            using (var socket = _createGeocodingSocket())
            {
                var download = new GeocodingDownload(socket, storageId, count);
                if (publishEvents) Volatile.Write(ref _legacyDownload, download);
                try
                {
                    var addresses = await download.Start().ConfigureAwait(false);
                    if (publishEvents)
                    {
                        OnAddressesChunkGeocoded(new AddressesChunkGeocodedArgs {lsAddressesChunkGeocoded = addresses});
                        _geocodedAddressesDownloadingIsDone = true;
                        if (_largeJsonFileProcessingIsDone)
                            OnGeocodingIsFinished(new GeocodingIsFinishedArgs {isFinished = true});
                    }
                    return addresses;
                }
                finally
                {
                    if (publishEvents) Interlocked.CompareExchange(ref _legacyDownload, null, download);
                }
            }
        }

        private IGeocodingSocket CreateGeocodingSocket()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls
                                                   | SecurityProtocolType.Tls11
                                                   | SecurityProtocolType.Tls12
                                                   | (SecurityProtocolType) 12288;

            var options = CreateOptions();
            options.Path = "/socket.io";
            options.Host = "validator.route4me.com/";
            options.AutoConnect = false;
            options.IgnoreServerCertificateValidation = true;
            options.Timeout = 60000;
            options.Upgrade = true;
            options.ForceJsonp = true;
            options.Transports = ImmutableList.Create(Polling.NAME, WebSocket.NAME);
            return new GeocodingSocket(IO.Socket(CreateUri(), options));
        }

        /// <summary>Requests a page during the active synchronous download.</summary>
        /// <param name="start">The starting address index.</param>
        public void download(int start)
        {
            Volatile.Read(ref _legacyDownload)?.RequestPage(start);
        }

        public string readJsonTextFromLargeJsonFileOfAddresses(string sFileName)
        {
            var fileRead = new FastFileReading();

            return fileRead != null ? fileRead.readJsonTextFromFile(sFileName) : string.Empty;
        }


        #region // Addresses chunk's geocoding is finished event handler

        public event EventHandler<AddressesChunkGeocodedArgs> AddressesChunkGeocoded;

        protected virtual void OnAddressesChunkGeocoded(AddressesChunkGeocodedArgs e)
        {
            var handler = AddressesChunkGeocoded;

            if (handler != null) handler(this, e);
        }

        public class AddressesChunkGeocodedArgs : EventArgs
        {
            public List<AddressGeocoded> lsAddressesChunkGeocoded { get; set; }
        }

        public delegate void AddressesChunkGeocodedEventHandler(object sender, AddressesChunkGeocodedArgs e);

        #endregion

        #region // geocoding is finished event handler

        public event EventHandler<GeocodingIsFinishedArgs> GeocodingIsFinished;

        protected virtual void OnGeocodingIsFinished(GeocodingIsFinishedArgs e)
        {
            var handler = GeocodingIsFinished;

            if (handler != null) handler(this, e);
        }

        public class GeocodingIsFinishedArgs : EventArgs
        {
            public bool isFinished { get; set; }
        }

        public delegate void GeocodingIsFinishedEventHandler(object sender, AddressesChunkGeocodedArgs e);

        #endregion
    }

    /// <summary>
    ///     Response class of the received event about geocoding progress
    /// </summary>
    internal class clsProgress
    {
        public int total { get; set; }

        public int done { get; set; }
    }
}
