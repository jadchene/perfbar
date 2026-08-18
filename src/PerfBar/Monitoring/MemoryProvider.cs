using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PerfBar.Domain;

namespace PerfBar.Monitoring
{
    internal sealed class MemoryProvider : IMetricProvider
    {
        public string Name
        {
            get { return "Memory"; }
        }

        public IEnumerable<string> MetricIds
        {
            get
            {
                return new[]
                {
                    Domain.MetricIds.MemoryUsage,
                    Domain.MetricIds.MemoryUsedBytes,
                    Domain.MetricIds.MemoryTotalBytes
                };
            }
        }

        public IDictionary<string, double?> Sample()
        {
            var status = new MemoryStatusEx();
            status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
            double? usage = null;
            double? usedBytes = null;
            double? totalBytes = null;
            if (GlobalMemoryStatusEx(ref status) && status.TotalPhysical > 0)
            {
                double used = status.TotalPhysical - status.AvailablePhysical;
                usage = Math.Max(0, Math.Min(100, used * 100.0 / status.TotalPhysical));
                usedBytes = used;
                totalBytes = status.TotalPhysical;
            }

            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.MemoryUsage, usage },
                { Domain.MetricIds.MemoryUsedBytes, usedBytes },
                { Domain.MetricIds.MemoryTotalBytes, totalBytes }
            };
        }

        public void Dispose()
        {
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhysical;
            public ulong AvailablePhysical;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }
    }
}
