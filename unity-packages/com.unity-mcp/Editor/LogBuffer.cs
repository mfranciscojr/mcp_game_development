// LogBuffer.cs
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityMCP
{
    public struct LogEntry
    {
        public string Message;
        public string StackTrace;
        public string Type;       // "Error", "Warning", "Log"
        public double Timestamp;  // Unix epoch seconds UTC
    }

    [InitializeOnLoad]
    public static class LogBuffer
    {
        private const int Capacity = 1000;
        private static readonly object _lock = new object();
        private static readonly List<LogEntry> _entries = new List<LogEntry>(Capacity);

        static LogBuffer()
        {
            Application.logMessageReceived += OnLog;
            AssemblyReloadEvents.beforeAssemblyReload += () => Application.logMessageReceived -= OnLog;
        }

        private static void OnLog(string message, string stackTrace, LogType type)
        {
            var entry = new LogEntry
            {
                Message    = message,
                StackTrace = stackTrace,
                Type       = type switch
                {
                    LogType.Error or LogType.Exception or LogType.Assert => "Error",
                    LogType.Warning => "Warning",
                    _               => "Log"
                },
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0
            };

            lock (_lock)
            {
                if (_entries.Count >= Capacity)
                    _entries.RemoveAt(0);
                _entries.Add(entry);
            }
        }

        /// <summary>
        /// Returns up to <paramref name="count"/> recent entries, optionally filtered by type.
        /// Returns a new copied list — callers must not hold references to internal state.
        /// Must be called on the main thread (called from inside MainThreadQueue.Dispatch).
        /// </summary>
        public static List<LogEntry> GetEntries(int count, string filter)
        {
            lock (_lock)
            {
                var source = _entries;
                var result = new List<LogEntry>(Math.Min(count, source.Count));

                // Iterate newest-first to collect `count` matching entries
                for (int i = source.Count - 1; i >= 0 && result.Count < count; i--)
                {
                    var e = source[i];
                    if (filter == null || string.Equals(e.Type, filter, StringComparison.OrdinalIgnoreCase))
                        result.Add(e);
                }

                result.Reverse(); // return in chronological order
                return result;
            }
        }
    }
}
