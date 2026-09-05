using System;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;
using BeatSaberIndependentMapsManager.Services;

namespace BeatSaberIndependentMapsManager.Tests.Services
{
    public class LogServiceTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "bsimm_log_" + Guid.NewGuid().ToString("N"));

        private LogService CreateService(int maxEntries = 2000)
        {
            Directory.CreateDirectory(_dir);
            return new LogService(maxEntries, _dir);
        }

        [Fact]
        public void Append_WritesTimestampedLineToFile()
        {
            var service = CreateService();

            service.Append("写入测试一");
            service.Append("写入测试二");

            string path = service.GetLogFilePath();
            Assert.True(File.Exists(path));
            Assert.Matches(@"^BSIMM-\d{4}-\d{2}-\d{2}\.log$", Path.GetFileName(path));

            string content = File.ReadAllText(path);
            Assert.Matches(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} - 写入测试一", content);
            Assert.Matches(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} - 写入测试二", content);
        }

        [Fact]
        public void Append_KeepsOnlyLastEntriesInSnapshot()
        {
            var service = CreateService(maxEntries: 3);

            for (int i = 1; i <= 5; i++)
                service.Append("msg" + i);

            var snapshot = service.Snapshot();
            Assert.Equal(3, snapshot.Count);
            Assert.Contains("msg3", snapshot[0]);
            Assert.Contains("msg5", snapshot[2]);
        }

        [Fact]
        public void EntryAdded_RaisedWithFormattedLine()
        {
            var service = CreateService();
            string? received = null;
            service.EntryAdded += line => received = line;

            service.Append("事件测试");

            Assert.NotNull(received);
            Assert.Contains("事件测试", received);
            Assert.Matches(@"\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} - 事件测试", received);
        }

        [Fact]
        public void Append_WhenFileUnwritable_DoesNotThrow()
        {
            // Point the service at a path that cannot be a file's directory
            var service = new LogService(2000, Path.Combine(_dir, Guid.NewGuid().ToString("N"), "notcreated"));

            var exception = Record.Exception(() => service.Append("目录不存在也应静默"));

            Assert.Null(exception);
        }

        public void Dispose()
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
        }
    }
}
