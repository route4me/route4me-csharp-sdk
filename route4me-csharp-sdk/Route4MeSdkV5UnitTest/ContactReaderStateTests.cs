using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Route4MeSDK.FastProcessing;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    [CollectionDefinition("Contact reader process state", DisableParallelization = true)]
    public class ContactReaderCollection { }

    [Collection("Contact reader process state")]
    public class ContactReaderStateTests
    {
        [Fact]
        public void LegacyMappingIsStableUntilTheReadFinishes()
        {
            var previous = FastFileReading.csvAddressMapping;
            var file = Path.GetTempFileName();
            try
            {
                File.WriteAllLines(file, new[] { "value", "first", "second" });
                FastFileReading.csvAddressMapping = new Dictionary<string, string> { ["value"] = "Address1" };
                var reader = new FastFileReading { csvObjectsChunkSize = 1, chunkPause = 0 };
                var addresses = new List<string>();
                reader.CsvFileChunkIsReady += (sender, args) =>
                {
                    addresses.Add(args.multiContacts.Single().Address1);
                    FastFileReading.csvAddressMapping["value"] = "AddressAlias";
                };
                reader.readingChunksFromLargeCsvFile(file, out var error);
                Assert.Null(error);
                Assert.Equal(new[] { "first", "second" }, addresses);
            }
            finally
            {
                FastFileReading.csvAddressMapping = previous;
                File.Delete(file);
            }
        }

        [Fact]
        public void ConcurrentValidatorsKeepTheirOwnMappingsAndPendingContacts()
        {
            const int count = 21;
            var latitudes = Path.GetTempFileName();
            var longitudes = Path.GetTempFileName();
            var originalOutput = Console.Out;
            using (var output = new StringWriter())
            {
                try
                {
                    WriteContacts(latitudes, "north", count);
                    WriteContacts(longitudes, "east", count);
                    var first = Validator("north", "CachedLat");
                    var second = Validator("east", "CachedLng");
                    Console.SetOut(TextWriter.Synchronized(output));
                    string firstError = null, secondError = null;
                    Parallel.Invoke(
                        () => first.readLargeContactsCsvFile(latitudes, out firstError),
                        () => second.readLargeContactsCsvFile(longitudes, out secondError));
                    Assert.Null(firstError);
                    Assert.Null(secondError);
                    var actual = output.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries)
                        .Where(line => line.StartsWith("Wrong ")).OrderBy(line => line).ToArray();
                    var expected = Enumerable.Range(0, count).SelectMany(i => new[]
                    {
                        $"Wrong CachedLat: 999 in the address: north-{i}",
                        $"Wrong CachedLng: 999 in the address: east-{i}"
                    }).OrderBy(line => line).ToArray();
                    Assert.Equal(expected, actual);
                }
                finally
                {
                    Console.SetOut(originalOutput);
                    File.Delete(latitudes);
                    File.Delete(longitudes);
                }
            }
        }

        private static FastValidateData Validator(string header, string field)
        {
            return new FastValidateData("")
            {
                CsvChunkSize = 1, ChunkPause = 1, ConsoleWriteMessage = true, MandatoryFields = new[] { field },
                CsvColumnMapping = new Dictionary<string, string> { ["name"] = "Address1", [header] = field }
            };
        }

        private static void WriteContacts(string file, string header, int count)
        {
            File.WriteAllLines(file, new[] { "name," + header }.Concat(
                Enumerable.Range(0, count).Select(i => $"{header}-{i},999")));
        }
    }
}
