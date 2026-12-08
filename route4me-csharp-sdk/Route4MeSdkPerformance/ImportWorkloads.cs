using System.Globalization;
using System.Text;
using System.Text.Json;
using Route4MeSDK.FastProcessing;
using Contact = Route4MeSDK.DataTypes.V5.AddressBookContact;

namespace Route4MeSdkPerformance;

internal static class ImportWorkloads
{
    private const string CsvName = "import.csv-addresses";
    private const string WideCsvName = "import.csv-boundary-wide";
    private const string JsonName = "import.json-addresses";
    private const int ChunkSize = 64;
    private const int WideCsvChunkSize = 31;
    private const string CsvAlias = "Synthetic contact";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        if (name is null or CsvName)
            yield return CreateCsv(CsvName, Addresses(size), ChunkSize);
        if (name is null or WideCsvName)
            yield return CreateCsv(WideCsvName, WideAddresses(size), WideCsvChunkSize);
        if (name is null or JsonName)
            yield return CreateJson(size);
    }

    private static string[] Addresses(int size) => Enumerable.Range(1, size)
        .Select(index => index.ToString(CultureInfo.InvariantCulture) + " Example Street, Unit A")
        .ToArray();

    private static string[] WideAddresses(int size)
    {
        var addresses = new string[size];
        for (var index = 0; index < addresses.Length; index++)
        {
            if (index > 0 && index % WideCsvChunkSize == 0)
            {
                // Put the same row on both sides of the chunk boundary.
                addresses[index] = addresses[index - 1];
                continue;
            }

            var number = (index + 1).ToString(CultureInfo.InvariantCulture);
            addresses[index] = (number + " Café, \"dock\", 雪 \U0001F69A ").PadRight(4095 + index % 3, 'x');
        }
        return addresses;
    }

    private static Workload CreateCsv(string name, string[] expected, int chunkSize)
    {
        var size = expected.Length;
        var expectedChunkCount = (size + chunkSize - 1) / chunkSize;
        var input = new StringBuilder("Address,Alias\r\n");
        foreach (var address in expected)
            input.Append('"').Append(address.Replace("\"", "\"\"", StringComparison.Ordinal)).Append("\",")
                .Append(CsvAlias).Append("\r\n");

        var path = WriteFixture(input.ToString());
        var reader = new FastFileReading
        {
            chunkPause = 0,
            csvObjectsChunkSize = chunkSize,
            CsvColumnMapping = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Address"] = nameof(Contact.Address1),
                ["Alias"] = nameof(Contact.AddressAlias),
            },
        };
        var chunks = new List<IReadOnlyList<Contact>>(expectedChunkCount);
        var done = false;
        var count = 0;
        reader.CsvFileChunkIsReady += (_, chunk) =>
        {
            chunks.Add(chunk.multiContacts);
            count += chunk.multiContacts.Count;
        };
        reader.CsvFileReadingIsDone += (_, result) => done = result.IsDone;

        return new Workload(name, "addresses", size, () =>
        {
            chunks.Clear();
            done = false;
            count = 0;
            reader.readingChunksFromLargeCsvFile(path, out var error);
            if (!done || !string.IsNullOrEmpty(error))
                throw new InvalidOperationException("The synthetic CSV import did not complete.");
            return count;
        }, size, () =>
        {
            if (chunks.Count != expectedChunkCount)
                throw new InvalidOperationException("The synthetic CSV import changed the number of chunks.");

            var earlierChunks = new HashSet<IReadOnlyList<Contact>>(ReferenceEqualityComparer.Instance);
            var row = 0;
            foreach (var chunk in chunks)
            {
                if (!earlierChunks.Add(chunk) || chunk.Count != Math.Min(chunkSize, size - row))
                    throw new InvalidOperationException("The synthetic CSV import changed chunk sizes or reused a list.");
                foreach (var contact in chunk)
                {
                    if (contact.Address1 != expected[row++] || contact.AddressAlias != CsvAlias)
                        throw new InvalidOperationException("The synthetic CSV import changed contact fields or row order.");
                }
            }
        }, () => File.Delete(path));
    }

    private static Workload CreateJson(int size)
    {
        var expected = Addresses(size);
        var payload = JsonSerializer.Serialize(expected.Select(address => new { ADDRESS = address, CITY = "Example City" }));
        var path = WriteFixture(payload);
        var reader = new FastFileReading { chunkPause = 0, jsonObjectsChunkSize = ChunkSize };
        var chunks = new List<string>((size + ChunkSize - 1) / ChunkSize);
        var done = false;
        reader.JsonFileChunkIsReady += (_, chunk) => chunks.Add(chunk.AddressesChunk);
        reader.JsonFileReadingIsDone += (_, result) => done = result.IsDone;

        return new Workload(JsonName, "addresses", size, () =>
        {
            chunks.Clear();
            done = false;
            reader.readingChunksFromLargeJsonFile(path);
            if (!done)
                throw new InvalidOperationException("The synthetic JSON import did not complete.");
            return chunks.Count;
        }, (size + ChunkSize - 1) / ChunkSize, () =>
        {
            var index = 0;
            foreach (var chunk in chunks)
            {
                using var document = JsonDocument.Parse(chunk);
                foreach (var row in document.RootElement.GetProperty("rows").EnumerateArray())
                {
                    if (index == expected.Length || row.GetProperty("ADDRESS").GetString() != expected[index] ||
                        row.GetProperty("CITY").GetString() != "Example City")
                        throw new InvalidOperationException("The synthetic JSON import changed a contact field.");
                    index++;
                }
            }

            if (index != expected.Length)
                throw new InvalidOperationException("The synthetic JSON import dropped a contact.");
        }, () => File.Delete(path));
    }

    private static string WriteFixture(string contents)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, contents);
            return path;
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }
}
