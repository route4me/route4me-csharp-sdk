using System.ComponentModel.DataAnnotations;
using System.Numerics;
using Route4MeSDK;

namespace Route4MeSdkPerformance;

internal static class ValidationWorkloads
{
    private const string ValidName = "validation.contact-fields-valid";
    private const string MixedName = "validation.contact-fields-mixed";

    internal static IEnumerable<Workload> Create(int size, string? name = null)
    {
        if (name is null or ValidName)
            yield return CreateFixture(ValidName, size, mixed: false);
        if (name is null or MixedName)
            yield return CreateFixture(MixedName, size, mixed: true);
    }

    private static Workload CreateFixture(string name, int size, bool mixed)
    {
        var rows = new ContactFields[size];
        var expectedPasses = checked(size * 3);
        for (var index = 0; index < rows.Length; index++)
        {
            var errors = mixed ? ExpectedErrors(index) : InvalidField.None;
            var validLatitude = index % 2 == 0 ? -90.0 : 40.5 + (index % 32) / 8.0;
            var validLongitude = index % 2 == 0 ? 180.0 : -74.5 + (index % 32) / 8.0;
            var validServiceSeconds = index % 2 == 0 ? 0 : 28799;
            rows[index] = new ContactFields(
                ExpectsError(errors, InvalidField.Latitude) ? 91.0 : validLatitude,
                ExpectsError(errors, InvalidField.Longitude) ? 181.0 : validLongitude,
                ExpectsError(errors, InvalidField.ServiceTime) ? 28800 : validServiceSeconds,
                errors);
            expectedPasses -= BitOperations.PopCount((uint)errors);
        }

        return new Workload(name, "contacts", size, () => CountPasses(rows), expectedPasses, () => Verify(rows));
    }

    private static InvalidField ExpectedErrors(int index) => (index % 5) switch
    {
        0 => InvalidField.Latitude,
        1 => InvalidField.None,
        2 => InvalidField.Longitude,
        3 => InvalidField.ServiceTime,
        _ => InvalidField.Latitude | InvalidField.Longitude | InvalidField.ServiceTime
    };

    private static int CountPasses(ContactFields[] rows)
    {
        var passes = 0;
        foreach (var row in rows)
        {
            var (latitude, longitude, serviceTime) = Validate(row);
            if (latitude is null) passes++;
            if (longitude is null) passes++;
            if (serviceTime is null) passes++;
        }
        return passes;
    }

    private static void Verify(ContactFields[] rows)
    {
        for (var index = 0; index < rows.Length; index++)
        {
            var row = rows[index];
            var (latitude, longitude, serviceTime) = Validate(row);
            VerifyField(latitude, row.Errors, InvalidField.Latitude, "The latitude value is wrong: 91", index);
            VerifyField(longitude, row.Errors, InvalidField.Longitude, "The longitude value is wrong: 181", index);
            VerifyField(serviceTime, row.Errors, InvalidField.ServiceTime, "The CSV service time value is wrong: 28800", index);
        }
    }

    private static bool ExpectsError(InvalidField errors, InvalidField field) => (errors & field) != InvalidField.None;

    private static void VerifyField(ValidationResult? result, InvalidField errors, InvalidField field,
        string expectedError, int index)
    {
        if (ExpectsError(errors, field) ? result?.ErrorMessage != expectedError : result is not null)
            throw new InvalidOperationException($"Unexpected {field} validation result for synthetic contact {index}.");
    }

    private static (ValidationResult? Latitude, ValidationResult? Longitude, ValidationResult? ServiceTime)
        Validate(ContactFields row) => (
            PropertyValidation.ValidateLatitude(row.Latitude),
            PropertyValidation.ValidateLongitude(row.Longitude),
            PropertyValidation.ValidateServiceTime(row.ServiceSeconds));

    [Flags]
    private enum InvalidField
    {
        None = 0,
        Latitude = 1,
        Longitude = 2,
        ServiceTime = 4
    }

    private readonly record struct ContactFields(double Latitude, double Longitude, int ServiceSeconds, InvalidField Errors);
}
