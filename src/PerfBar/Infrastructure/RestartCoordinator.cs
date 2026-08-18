using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace PerfBar.Infrastructure
{
    internal static class RestartCoordinator
    {
        public static void WaitForParentIfRequested(string[] args)
        {
            int parentId;
            if (!TryGetParentId(args, out parentId) || parentId <= 0 || parentId == Process.GetCurrentProcess().Id)
            {
                return;
            }

            try
            {
                using (Process parent = Process.GetProcessById(parentId))
                {
                    parent.WaitForExit(30000);
                }
            }
            catch (ArgumentException)
            {
            }
        }

        public static bool TryStartReplacement(out string error)
        {
            try
            {
                string executable = Process.GetCurrentProcess().MainModule.FileName;
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "--restart-parent " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),
                    WorkingDirectory = Path.GetDirectoryName(executable),
                    UseShellExecute = true
                };
                Process.Start(startInfo);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryGetParentId(string[] args, out int parentId)
        {
            parentId = 0;
            for (int index = 0; index < args.Length - 1; index++)
            {
                if (string.Equals(args[index], "--restart-parent", StringComparison.OrdinalIgnoreCase))
                {
                    return int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out parentId);
                }
            }

            return false;
        }
    }
}

