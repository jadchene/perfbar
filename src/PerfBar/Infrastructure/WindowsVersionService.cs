using System;
using System.Runtime.InteropServices;

namespace PerfBar.Infrastructure
{
    internal static class WindowsVersionService
    {
        private const int Windows11MinimumBuild = 22000;

        public static bool IsWindows11OrLater()
        {
            var version = new OsVersionInfo
            {
                Size = Marshal.SizeOf(typeof(OsVersionInfo))
            };
            return RtlGetVersion(ref version) == 0 &&
                   (version.MajorVersion > 10 ||
                    (version.MajorVersion == 10 && version.BuildNumber >= Windows11MinimumBuild));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OsVersionInfo
        {
            public int Size;
            public int MajorVersion;
            public int MinorVersion;
            public int BuildNumber;
            public int PlatformId;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string ServicePack;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        private static extern int RtlGetVersion(ref OsVersionInfo versionInfo);
    }
}
