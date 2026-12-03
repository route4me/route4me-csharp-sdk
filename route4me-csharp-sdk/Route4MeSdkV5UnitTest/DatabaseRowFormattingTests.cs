using System;
using System.Data;
using System.Globalization;
using Route4MeSDK.DataTypes;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class DatabaseRowFormattingTests
    {
        [Fact]
        public void KeepsColumnNamesAndValuesInTheirOwnOutput()
        {
            using (var table = new DataTable())
            {
                table.Columns.Add("Name", typeof(string));
                table.Columns.Add("Age", typeof(int));
                var row = table.Rows.Add("John", 30);
                Assert.Equal("([Name], [Age])", DatabaseHelper.RowToColumnString(row));
                Assert.Equal("('John', '30')", DatabaseHelper.RowToValueString(row));
                table.Columns["Age"].SetOrdinal(0);
                Assert.Equal("([Age], [Name])", DatabaseHelper.RowToColumnString(row));
                Assert.Equal("('30', 'John')", DatabaseHelper.RowToValueString(row));
            }
        }

        [Theory]
        [InlineData("en-US")]
        [InlineData("fr-FR")]
        public void FormatsTypedValuesConsistently(string culture)
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using (var table = new DataTable())
                {
                    table.Columns.Add("Amount", typeof(decimal));
                    table.Columns.Add("Enabled", typeof(bool));
                    Assert.Equal("('12.5', 'True')", DatabaseHelper.RowToValueString(table.Rows.Add(12.5m, true)));
                }
            }
            finally { CultureInfo.CurrentCulture = original; }
        }

        [Fact]
        public void KeepsEmptyValuePositionsAndExistingQuoteFormatting()
        {
            using (var table = new DataTable())
            {
                table.Columns.Add("First");
                table.Columns.Add("Second");
                table.Columns.Add("Third");
                Assert.Equal("('', '', 'O`Brien')",
                    DatabaseHelper.RowToValueString(table.Rows.Add(DBNull.Value, "", "O'Brien")));
                Assert.Equal("('', '', '')", DatabaseHelper.RowToValueString(table.Rows.Add("", "", "")));
                Assert.Equal(string.Empty, DatabaseHelper.ListToDelimitedString(new string[0], "('", "', '", "')"));
            }
        }
    }
}
