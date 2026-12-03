using System;
using System.IO;
using Route4MeSDK.FastProcessing;
using Xunit;

namespace Route4MeSdkV5UnitTest
{
    public class FastFilePathTests
    {
        [Fact]
        public void KeepsTheAbsolutePathOnTheHostPlatform()
        {
            var absolute = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "contact data.json"));
            Assert.Equal(absolute, FastFileReading.ResolveInputPath(absolute));
        }

        [Fact]
        public void ResolvesRelativePathsFromTheApplicationBase()
        {
            var relative = Path.Combine("fixtures", "contact data.json");
            Assert.Equal(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative),
                FastFileReading.ResolveInputPath(relative));
        }

        [Fact]
        public void AcceptsASingleCharacterFilename()
        {
            Assert.Equal(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "a"),
                FastFileReading.ResolveInputPath("a"));
            var exception = Record.Exception(() => new FastFileReading().fastReadFromFile("a"));
            Assert.Null(exception);
        }
    }
}
