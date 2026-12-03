using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;
using Newtonsoft.Json.Linq;
using Route4MeSDK;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class WeeklyScheduleValidationTests
    {
        public static IEnumerable<object[]> ValidWeekdays
        {
            get
            {
                yield return new object[] { null };
                yield return new object[] { Array.Empty<int>() };
                yield return new object[] { new[] { 1 } };
                yield return new object[] { new[] { 7 } };
                yield return new object[] { new[] { 1, 2, 3, 4, 5, 6, 7 } };
                yield return new object[] { new[] { 7, 1, 7 } };
            }
        }

        [Theory]
        [MemberData(nameof(ValidWeekdays))]
        public void ObjectValidationAcceptsOptionalAndInRangeWeekdays(int[] weekdays)
        {
            var schedule = new ScheduleWeekly { Every = 1, Weekdays = weekdays };
            var results = new List<ValidationResult>();

            Assert.True(Validator.TryValidateObject(schedule, new ValidationContext(schedule), results, true));
            Assert.Empty(results);
            Assert.Same(weekdays, schedule.Weekdays);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(8)]
        [InlineData(-1)]
        [InlineData(int.MinValue)]
        [InlineData(int.MaxValue)]
        public void ObjectValidationReportsOutOfRangeElementsWithoutThrowing(int invalidDay)
        {
            var weekdays = new[] { 1, invalidDay, 7 };
            var schedule = new ScheduleWeekly { Every = 1, Weekdays = weekdays };
            var results = new List<ValidationResult>();

            Assert.False(Validator.TryValidateObject(schedule, new ValidationContext(schedule), results, true));
            var result = Assert.Single(results);
            Assert.Equal("Weekday must be between 1 and 7", result.ErrorMessage);
            Assert.Contains(nameof(ScheduleWeekly.Weekdays), result.MemberNames);
            Assert.Equal(new[] { 1, invalidDay, 7 }, schedule.Weekdays);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(7, true)]
        [InlineData(0, false)]
        [InlineData(8, false)]
        public void PropertyValidationUsesTheSameElementBounds(int day, bool expected)
        {
            var schedule = new ScheduleWeekly { Every = 1, Weekdays = new[] { day } };
            var context = new ValidationContext(schedule) { MemberName = nameof(ScheduleWeekly.Weekdays) };
            var results = new List<ValidationResult>();

            Assert.Equal(expected, Validator.TryValidateProperty(schedule.Weekdays, context, results));
            Assert.Equal(expected ? 0 : 1, results.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void SerializationPreservesWeekdayArrayAndOrder(bool useNewtonsoft)
        {
            var expected = new[] { 7, 1, 7 };
            var schedule = new ScheduleWeekly { Every = 2, Weekdays = expected };
            string json;
            if (useNewtonsoft)
            {
                json = R4MeUtils.SerializeObjectToJson(schedule, true);
            }
            else
            {
                using (var output = new MemoryStream())
                {
                    new DataContractJsonSerializer(typeof(ScheduleWeekly)).WriteObject(output, schedule);
                    json = Encoding.UTF8.GetString(output.ToArray());
                }
            }

            var body = JObject.Parse(json);
            Assert.Equal(2, (int)body["every"]);
            Assert.True(JToken.DeepEquals(new JArray(expected), body["weekdays"]));
            Assert.Null(body["Weekdays"]);

            using (var input = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var restored = useNewtonsoft ? input.ReadObjectNew<ScheduleWeekly>() : input.ReadObject<ScheduleWeekly>();
                Assert.Equal(2, restored.Every);
                Assert.Equal(expected, restored.Weekdays);
                Assert.True(Validator.TryValidateObject(restored, new ValidationContext(restored),
                    new List<ValidationResult>(), true));
            }
        }
    }
}
