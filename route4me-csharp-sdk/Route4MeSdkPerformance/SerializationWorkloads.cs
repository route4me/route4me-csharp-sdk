using System.Globalization;
using System.Text.Json;
using System.Web;
using Newtonsoft.Json;
using Route4MeSDK;
using Route4MeSDK.QueryTypes;

namespace Route4MeSdkPerformance;

internal static class SerializationWorkloads
{
    private const string SingleTypeName = "serialization.query-single-type";
    private const string MixedTypesName = "serialization.query-mixed-types";
    private const string ConvertedJsonName = "serialization.json-custom-converter";
    private const string FixtureKey = "offline-fixture";
    private const string SuppliedLabel = "supplied + label";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        if (name is null or SingleTypeName)
            yield return CreateQueryWorkload(SingleTypeName, size, mixed: false);
        if (name is null or MixedTypesName)
            yield return CreateQueryWorkload(MixedTypesName, size, mixed: true);
        if (name is null or ConvertedJsonName)
            yield return CreateJsonWorkload(size);
    }

    private static Workload CreateQueryWorkload(string name, int size, bool mixed)
    {
        var queries = new CallerQuery[size];
        for (var index = 0; index < queries.Length; index++)
        {
            CallerQuery query = mixed && index % 2 != 0 ? new CountQuery() : new FlagQuery();
            query.Label = "élément +&/ " + index.ToString(CultureInfo.InvariantCulture);
            query.Amount = index + 0.25m;
            query.ParametersCollection.Add("origin", "caller");
            query.ParametersCollection.Add("label", SuppliedLabel);
            queries[index] = query;
        }

        return new Workload(name, "queries", size, () => EncodeQueries(queries), EncodeQueries(queries), () =>
        {
            foreach (var query in queries)
                VerifyQuery(query);

            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                VerifyQuery(queries[0]);
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        });
    }

    private static int EncodeQueries(CallerQuery[] queries)
    {
        var length = 0;
        foreach (var query in queries)
            length = checked(length + query.Serialize(FixtureKey).Length);
        return length;
    }

    private static void VerifyQuery(CallerQuery input)
    {
        var scalarName = input is FlagQuery ? "enabled" : "count";
        var encoded = input.Serialize(FixtureKey);
        const string prefix = "?api_key=offline-fixture&origin=caller&label=";
        var query = HttpUtility.ParseQueryString(encoded);
        if (!encoded.StartsWith(prefix, StringComparison.Ordinal) || query.Count != 5 ||
            query["api_key"] != FixtureKey || query["origin"] != "caller" ||
            query.GetValues("label") is not { Length: 2 } labels ||
            labels[0] != SuppliedLabel || labels[1] != input.Label ||
            query[scalarName] != "0" || query["amount"] != input.Amount.ToString(CultureInfo.CurrentCulture))
            throw new InvalidOperationException("The caller-defined query changed its wire values or supplied parameter order.");
    }

    private static Workload CreateJsonWorkload(int size)
    {
        var rows = Enumerable.Range(0, size).Select(index => new ConvertedRow(
            "Étage +&/ " + index.ToString(CultureInfo.InvariantCulture), false, 0, null)).ToArray();
        var request = new { rows };
        string Serialize() => R4MeUtils.SerializeObjectToJson(request, ignoreNullValues: true);
        return new Workload(ConvertedJsonName, "rows", size, () => Serialize().Length, Serialize().Length, () =>
        {
            using var document = JsonDocument.Parse(Serialize());
            var serialized = document.RootElement.GetProperty("rows");
            if (serialized.GetArrayLength() != rows.Length)
                throw new InvalidOperationException("The custom-converter request changed its row count.");

            for (var index = 0; index < rows.Length; index++)
            {
                var actual = serialized[index];
                if (actual.GetProperty("code").GetString() != "fixture:" + rows[index].Code ||
                    actual.GetProperty("enabled").GetBoolean() || actual.GetProperty("count").GetInt32() != 0 ||
                    actual.TryGetProperty("optional", out _))
                    throw new InvalidOperationException("The custom-converter request changed its serialized row values.");
            }
        });
    }

    private abstract class CallerQuery : GenericParameters
    {
        [HttpQueryMember(Name = "label")]
        public string Label { get; set; } = string.Empty;

        [HttpQueryMember(Name = "amount")]
        public decimal Amount { get; set; }

        [HttpQueryMember(Name = "optional", EmitDefaultValue = false)]
        public string? Optional => null;
    }

    private sealed class FlagQuery : CallerQuery
    {
        [HttpQueryMember(Name = "enabled")]
        public bool Enabled => false;
    }

    private sealed class CountQuery : CallerQuery
    {
        [HttpQueryMember(Name = "count")]
        public int Count => 0;
    }

    private sealed record ConvertedRow(
        [property: JsonProperty("code"), JsonConverter(typeof(FixtureCodeConverter))] string Code,
        [property: JsonProperty("enabled")] bool Enabled,
        [property: JsonProperty("count")] int Count,
        [property: JsonProperty("optional", NullValueHandling = NullValueHandling.Ignore)] string? Optional);

    public sealed class FixtureCodeConverter : JsonConverter<string>
    {
        public override bool CanRead => false;

        public override void WriteJson(JsonWriter writer, string? value, Newtonsoft.Json.JsonSerializer serializer)
        {
            writer.WriteValue("fixture:" + value);
        }

        public override string? ReadJson(JsonReader reader, Type objectType, string? existingValue,
            bool hasExistingValue, Newtonsoft.Json.JsonSerializer serializer) => throw new NotSupportedException();
    }
}
