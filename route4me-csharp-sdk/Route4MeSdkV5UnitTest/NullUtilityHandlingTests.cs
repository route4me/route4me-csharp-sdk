using System;
using System.Collections.Generic;
using System.IO;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Route4MeSDK.FastProcessing;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class NullUtilityHandlingTests
    {
        [Theory]
        [InlineData("Enabled", null, false)]
        [InlineData("Enabled", true, true)]
        [InlineData("Enabled", "1", false)]
        [InlineData("From", null, false)]
        [InlineData("From", "2026-12-03", true)]
        [InlineData("From", "12/03/2026", false)]
        [InlineData("UseNth", null, false)]
        [InlineData("UseNth", false, true)]
        [InlineData("UseNth", "1", false)]
        [InlineData("Every", null, false)]
        [InlineData("Every", -1, true)]
        [InlineData("Every", "daily", false)]
        [InlineData("NthN", null, false)]
        [InlineData("NthN", -1, true)]
        [InlineData("NthN", 0, false)]
        [InlineData("NthWhat", null, false)]
        [InlineData("NthWhat", 10, true)]
        [InlineData("NthWhat", 11, false)]
        public void ScheduleValidationRejectsNullAndPreservesExistingRules(string property, object value, bool expected)
        {
            var schedule = new Schedule();
            var validators = new Dictionary<string, Func<object, bool>>
            {
                { "Enabled", schedule.ValidateScheduleEnabled }, { "From", schedule.ValidateScheduleFrom },
                { "UseNth", schedule.ValidateScheduleUseNth }, { "Every", schedule.ValidateScheduleEvery },
                { "NthN", schedule.ValidateScheduleNthN }, { "NthWhat", schedule.ValidateScheduleNthWhat }
            };
            Assert.Equal(expected, validators[property](value));
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData(123, true)]
        [InlineData(-1, true)]
        [InlineData("123", false)]
        public void EpochValidationRejectsNullAndPreservesNumericRules(object value, bool valid)
        {
            var result = PropertyValidation.ValidateEpochTime(value);
            Assert.Equal(valid, result == null);
            if (value == null) Assert.Equal("The property time can not have the value null", result.ErrorMessage);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", "")]
        [InlineData("O'Brien", "O`Brien")]
        public void QuoteEscapingPreservesNullAndExistingText(string value, string expected)
        {
            Assert.Equal(expected, DatabaseHelper.EscapeSingleQuotes(value));
        }

        [Fact]
        public void DelimitedListsKeepNullItemPositions()
        {
            Assert.Equal("('')", DatabaseHelper.ListToDelimitedString(new object[] { null }, "('", "', '", "')"));
            Assert.Equal("('', 'O`Brien', '')",
                DatabaseHelper.ListToDelimitedString(new object[] { null, "O'Brien", null }, "('", "', '", "')"));
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        [InlineData(true, true)]
        public void ConversionReturnsNullForMissingValueOrProperty(bool missingValue, bool missingProperty)
        {
            var property = missingProperty ? null : typeof(ConversionTarget).GetProperty(nameof(ConversionTarget.Count));
            Assert.Null(R4MeUtils.ConvertObjectToPropertyType(missingValue ? null : "42", property));
        }

        [Fact]
        public void ConversionPreservesNullableAndDictionaryBehavior()
        {
            Assert.Equal(42, R4MeUtils.ConvertObjectToPropertyType("42",
                typeof(ConversionTarget).GetProperty(nameof(ConversionTarget.Count))));
            var values = new Dictionary<string, string> { { "fixture", "value" } };
            Assert.Same(values, R4MeUtils.ConvertObjectToPropertyType(values,
                typeof(ConversionTarget).GetProperty(nameof(ConversionTarget.Values))));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("MissingProperty")]
        public void InvalidCsvMappingReturnsAnErrorBeforeEmittingRows(string mappedProperty)
        {
            WithCsvFile(fileName =>
            {
                var reader = new FastFileReading
                {
                    CsvColumnMapping = new Dictionary<string, string> { { "Address", mappedProperty } },
                    chunkPause = 0
                };
                var events = 0;
                reader.CsvFileChunkIsReady += (_, __) => events++;
                reader.CsvFileReadingIsDone += (_, __) => events++;
                reader.readingChunksFromLargeCsvFile(fileName, out var error);
                Assert.Contains("CSV address mapping property", error);
                Assert.Contains("for header Address", error);
                Assert.Equal(0, events);
            });
        }

        [Fact]
        public void ValidCsvMappingStillEmitsContacts()
        {
            WithCsvFile(fileName =>
            {
                var reader = new FastFileReading
                {
                    CsvColumnMapping = new Dictionary<string, string> { { "Address", "Address1" } },
                    chunkPause = 0
                };
                var contacts = new List<Route4MeSDK.DataTypes.V5.AddressBookContact>();
                var finished = false;
                reader.CsvFileChunkIsReady += (_, chunk) => contacts.AddRange(chunk.multiContacts);
                reader.CsvFileReadingIsDone += (_, result) => finished = result.IsDone;
                reader.readingChunksFromLargeCsvFile(fileName, out var error);
                Assert.Null(error);
                Assert.True(finished);
                Assert.Equal("Fixture address", Assert.Single(contacts).Address1);
            });
        }

        private static void WithCsvFile(Action<string> action)
        {
            var fileName = Path.GetTempFileName();
            try
            {
                File.WriteAllText(fileName, "Address\nFixture address\n");
                action(fileName);
            }
            finally { File.Delete(fileName); }
        }

        public class ConversionTarget
        {
            public int? Count { get; set; }
            public Dictionary<string, string> Values { get; set; }
        }
    }
}
