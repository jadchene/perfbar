using System;
using System.IO;

namespace PerfBar.Infrastructure
{
    internal sealed class AppPaths
    {
        public AppPaths()
            : this(AppContext.BaseDirectory)
        {
        }

        internal AppPaths(string baseDirectory)
        {
            BaseDirectory = Path.GetFullPath(baseDirectory);
            DataDirectory = Path.Combine(BaseDirectory, "data");
            LogsDirectory = Path.Combine(DataDirectory, "logs");
            SettingsFile = Path.Combine(DataDirectory, "settings.json");
            SettingsBackupFile = Path.Combine(DataDirectory, "settings.json.bak");
            SettingsTempFile = Path.Combine(DataDirectory, "settings.json.tmp");
            LogFile = Path.Combine(LogsDirectory, "PerfBar.log");
        }

        public string BaseDirectory { get; private set; }

        public string DataDirectory { get; private set; }

        public string LogsDirectory { get; private set; }

        public string SettingsFile { get; private set; }

        public string SettingsBackupFile { get; private set; }

        public string SettingsTempFile { get; private set; }

        public string LogFile { get; private set; }

        public bool TryEnsureDataDirectories(out Exception error)
        {
            try
            {
                Directory.CreateDirectory(DataDirectory);
                Directory.CreateDirectory(LogsDirectory);
                string probe = Path.Combine(DataDirectory, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                return false;
            }
        }
    }
}
