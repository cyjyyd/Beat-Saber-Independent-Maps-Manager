using System;
using System.Collections.Generic;
using System.IO;

namespace BeatSaberIndependentMapsManager.Services
{
    /// <summary>
    /// Timestamped logger mirroring the WinForms behaviour: every entry is appended to a daily
    /// BSIMM-yyyy-MM-dd.log next to the executable and exposed through an event for in-app display.
    /// </summary>
    internal class LogService
    {
        public static LogService Default { get; } = new LogService();

        private readonly object _lock = new();
        private readonly Queue<string> _entries;
        private readonly int _maxEntries;
        private readonly string _logDirectory;

        /// <summary>Raised on the calling thread for every appended entry.</summary>
        public event Action<string> EntryAdded;

        public LogService(int maxEntries = 2000, string logDirectory = null)
        {
            _maxEntries = maxEntries;
            _logDirectory = logDirectory ?? AppContext.BaseDirectory;
            _entries = new Queue<string>();
        }

        public string GetLogFilePath() =>
            Path.Combine(_logDirectory, "BSIMM-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");

        public void Append(string message)
        {
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {message}";
            Action<string> handler;
            lock (_lock)
            {
                _entries.Enqueue(line);
                while (_entries.Count > _maxEntries)
                    _entries.Dequeue();
                handler = EntryAdded;
            }
            WriteToFile(line);
            handler?.Invoke(line);
        }

        public IReadOnlyList<string> Snapshot()
        {
            lock (_lock)
            {
                return _entries.ToArray();
            }
        }

        private void WriteToFile(string line)
        {
            try
            {
                File.AppendAllText(GetLogFilePath(), line + Environment.NewLine);
            }
            catch
            {
                // Logging must never break the app (file locked, read-only install dir, etc.)
            }
        }
    }
}
