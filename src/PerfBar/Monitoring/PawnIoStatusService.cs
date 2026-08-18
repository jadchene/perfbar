using System;
using LibreHardwareMonitor.PawnIo;

namespace PerfBar.Monitoring
{
    internal sealed class PawnIoStatus
    {
        public bool IsInstalled { get; set; }

        public Version Version { get; set; }

        public bool IsOutdated { get; set; }
    }

    internal sealed class PawnIoStatusService
    {
        public static readonly Uri OfficialReleasesUri =
            new Uri("https://github.com/namazso/PawnIO/releases/latest");
        public static readonly Version MinimumVersion = new Version(2, 2, 0, 0);

        public PawnIoStatus Detect()
        {
            try
            {
                Version version = PawnIo.Version;
                return new PawnIoStatus
                {
                    IsInstalled = PawnIo.IsInstalled,
                    Version = version,
                    IsOutdated = version != null && version < MinimumVersion
                };
            }
            catch
            {
                return new PawnIoStatus();
            }
        }
    }
}

