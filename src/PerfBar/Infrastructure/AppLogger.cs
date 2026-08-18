using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PerfBar.Infrastructure
{
    internal sealed class AppLogger : IDisposable
    {
        private const long MaxFileBytes = 1024 * 1024;
        private const int MaxMemoryEntries = 200;
        private readonly object syncRoot = new object();
        private readonly string logFile;
        private readonly List<string> memoryEntries = new List<string>();
        private bool fileEnabled;

        public AppLogger(AppPaths paths, bool fileEnabled)
        {
            logFile = paths.LogFile;
            this.fileEnabled = fileEnabled;
        }

        public IList<string> MemoryEntries
        {
            get
            {
                lock (syncRoot)
                {
                    return memoryEntries.ToArray();
                }
            }
        }

        public void Info(string message)
        {
            Write("INFO", message, null);
        }

        public void Warn(string message, Exception exception)
        {
            Write("WARN", message, exception);
        }

        public void Error(string message, Exception exception)
        {
            Write("ERROR", message, exception);
        }

        private void Write(string level, string message, Exception exception)
        {
            string line = string.Format(
                CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}{3}",
                DateTime.Now,
                level,
                message,
                exception == null ? string.Empty : Environment.NewLine + exception);

            lock (syncRoot)
            {
                memoryEntries.Add(line);
                if (memoryEntries.Count > MaxMemoryEntries)
                {
                    memoryEntries.RemoveAt(0);
                }

                if (!fileEnabled)
                {
                    return;
                }

                try
                {
                    RotateIfNeeded(Encoding.UTF8.GetByteCount(line) + 2);
                    File.AppendAllText(logFile, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch
                {
                    fileEnabled = false;
                }
            }
        }

        private void RotateIfNeeded(int incomingBytes)
        {
            var file = new FileInfo(logFile);
            if (!file.Exists || file.Length + incomingBytes <= MaxFileBytes)
            {
                return;
            }

            string oldest = logFile + ".2";
            if (File.Exists(oldest))
            {
                File.Delete(oldest);
            }

            string previous = logFile + ".1";
            if (File.Exists(previous))
            {
                File.Move(previous, oldest);
            }

            File.Move(logFile, logFile + ".1");
        }

        public void Dispose()
        {
        }
    }
}
