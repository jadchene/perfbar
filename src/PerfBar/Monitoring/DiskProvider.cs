using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PerfBar.Domain;

namespace PerfBar.Monitoring
{
    internal sealed class DiskProvider : IMetricProvider
    {
        private const uint ErrorSuccess = 0;
        private const uint PdhFormatDouble = 0x00000200;
        private readonly string instanceName;
        private IntPtr query;
        private IntPtr readCounter;
        private IntPtr writeCounter;
        private bool hasBaseline;

        public DiskProvider(string instanceName)
        {
            this.instanceName = string.IsNullOrWhiteSpace(instanceName) ? "_Total" : instanceName;
        }

        public string Name
        {
            get { return "Disk"; }
        }

        public IEnumerable<string> MetricIds
        {
            get { return new[] { Domain.MetricIds.DiskRead, Domain.MetricIds.DiskWrite }; }
        }

        public IDictionary<string, double?> Sample()
        {
            EnsureQuery();
            uint status = PdhCollectQueryData(query);
            if (status != ErrorSuccess)
            {
                ResetQuery();
                throw new InvalidOperationException("PDH 采样失败：0x" + status.ToString("X8"));
            }

            if (!hasBaseline)
            {
                hasBaseline = true;
                return Unavailable();
            }

            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.DiskRead, ReadCounter(readCounter) },
                { Domain.MetricIds.DiskWrite, ReadCounter(writeCounter) }
            };
        }

        public void Dispose()
        {
            ResetQuery();
        }

        private void EnsureQuery()
        {
            if (query != IntPtr.Zero)
            {
                return;
            }

            uint status = PdhOpenQuery(null, IntPtr.Zero, out query);
            if (status != ErrorSuccess)
            {
                query = IntPtr.Zero;
                throw new InvalidOperationException("PDH 查询创建失败：0x" + status.ToString("X8"));
            }

            try
            {
                string prefix = "\\PhysicalDisk(" + instanceName + ")\\";
                AddCounter(prefix + "Disk Read Bytes/sec", out readCounter);
                AddCounter(prefix + "Disk Write Bytes/sec", out writeCounter);
                hasBaseline = false;
            }
            catch
            {
                ResetQuery();
                throw;
            }
        }

        private void AddCounter(string path, out IntPtr counter)
        {
            uint status = PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter);
            if (status != ErrorSuccess)
            {
                throw new InvalidOperationException(
                    "PDH 计数器不可用：" + path + "，状态 0x" + status.ToString("X8"));
            }
        }

        private static double? ReadCounter(IntPtr counter)
        {
            uint counterType;
            PdhFormattedCounterValue value;
            uint status = PdhGetFormattedCounterValue(counter, PdhFormatDouble, out counterType, out value);
            if (status != ErrorSuccess || double.IsNaN(value.DoubleValue) ||
                double.IsInfinity(value.DoubleValue) || value.DoubleValue < 0)
            {
                return null;
            }

            return value.DoubleValue;
        }

        private void ResetQuery()
        {
            if (query != IntPtr.Zero)
            {
                PdhCloseQuery(query);
            }

            query = IntPtr.Zero;
            readCounter = IntPtr.Zero;
            writeCounter = IntPtr.Zero;
            hasBaseline = false;
        }

        private static IDictionary<string, double?> Unavailable()
        {
            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.DiskRead, null },
                { Domain.MetricIds.DiskWrite, null }
            };
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct PdhFormattedCounterValue
        {
            [FieldOffset(0)]
            public uint Status;

            [FieldOffset(8)]
            public double DoubleValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")]
        private static extern uint PdhAddEnglishCounter(
            IntPtr query,
            string fullCounterPath,
            IntPtr userData,
            out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll")]
        private static extern uint PdhGetFormattedCounterValue(
            IntPtr counter,
            uint format,
            out uint counterType,
            out PdhFormattedCounterValue value);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);
    }
}

