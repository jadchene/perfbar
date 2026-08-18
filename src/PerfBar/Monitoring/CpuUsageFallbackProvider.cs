using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using PerfBar.Domain;

namespace PerfBar.Monitoring
{
    internal sealed class CpuUsageFallbackProvider : IMetricProvider
    {
        private const uint ErrorSuccess = 0;
        private const uint PdhFormatDouble = 0x00000200;
        private IntPtr query;
        private IntPtr counter;
        private bool hasBaseline;

        public string Name
        {
            get { return "CPU fallback"; }
        }

        public IEnumerable<string> MetricIds
        {
            get { return new[] { Domain.MetricIds.CpuUsage }; }
        }

        public IDictionary<string, double?> Sample()
        {
            EnsureQuery();
            uint status = PdhCollectQueryData(query);
            if (status != ErrorSuccess)
            {
                Reset();
                throw new InvalidOperationException("CPU PDH 采样失败：0x" + status.ToString("X8"));
            }

            if (!hasBaseline)
            {
                hasBaseline = true;
                return Value(null);
            }

            uint counterType;
            PdhFormattedCounterValue formatted;
            status = PdhGetFormattedCounterValue(counter, PdhFormatDouble, out counterType, out formatted);
            double? usage = status == ErrorSuccess && !double.IsNaN(formatted.DoubleValue) &&
                !double.IsInfinity(formatted.DoubleValue)
                ? Math.Max(0, Math.Min(100, formatted.DoubleValue))
                : (double?)null;
            return Value(usage);
        }

        public void Dispose()
        {
            Reset();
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
                throw new InvalidOperationException("CPU PDH 查询创建失败：0x" + status.ToString("X8"));
            }

            string[] paths =
            {
                "\\Processor Information(_Total)\\% Processor Utility",
                "\\Processor(_Total)\\% Processor Time"
            };
            foreach (string path in paths)
            {
                status = PdhAddEnglishCounter(query, path, IntPtr.Zero, out counter);
                if (status == ErrorSuccess)
                {
                    hasBaseline = false;
                    return;
                }
            }

            Reset();
            throw new InvalidOperationException("CPU PDH 英文计数器不可用。");
        }

        private void Reset()
        {
            if (query != IntPtr.Zero)
            {
                PdhCloseQuery(query);
            }

            query = IntPtr.Zero;
            counter = IntPtr.Zero;
            hasBaseline = false;
        }

        private static IDictionary<string, double?> Value(double? usage)
        {
            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.CpuUsage, usage }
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

