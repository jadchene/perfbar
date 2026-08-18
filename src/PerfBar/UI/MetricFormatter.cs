using System;
using System.Globalization;
using PerfBar.Configuration;
using PerfBar.Domain;

namespace PerfBar.UI
{
    internal static class MetricFormatter
    {
        public static string Format(MetricItemConfig item, double? rawValue, out double? displayValue)
        {
            displayValue = null;
            if (!rawValue.HasValue || rawValue.Value < 0 ||
                double.IsNaN(rawValue.Value) || double.IsInfinity(rawValue.Value))
            {
                return "--";
            }

            double value = rawValue.Value;
            string unit = item.Unit;
            if (IsMemory(item.Id) && !string.Equals(unit, "%", StringComparison.OrdinalIgnoreCase))
            {
                value /= string.Equals(unit, "GB", StringComparison.OrdinalIgnoreCase)
                    ? 1024.0 * 1024.0 * 1024.0
                    : 1024.0 * 1024.0;
            }
            else if (item.Id.EndsWith("frequency", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(unit, "G", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(unit, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    value /= 1000.0;
                    unit = "G";
                }
                else
                {
                    unit = "MHz";
                }
            }
            else if (IsSpeed(item.Id))
            {
                return FormatSpeed(item, value, out displayValue);
            }

            displayValue = value;
            return value.ToString("F" + item.Decimals, CultureInfo.InvariantCulture) + unit;
        }

        public static string GetMaximumTemplate(MetricItemConfig item)
        {
            if (IsMemory(item.Id) && !string.Equals(item.Unit, "%", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(item.Unit, "GB", StringComparison.OrdinalIgnoreCase)
                    ? "999.9GB"
                    : "99999MB";
            }

            if (item.Id.EndsWith("usage", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.Id, MetricIds.GpuMemory, StringComparison.OrdinalIgnoreCase))
            {
                return item.Decimals == 2 ? "100.00%" : "100.0%";
            }

            if (item.Id.EndsWith("temperature", StringComparison.OrdinalIgnoreCase))
            {
                return "100.0" + item.Unit;
            }

            if (item.Id.EndsWith("frequency", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(item.Unit, "MHz", StringComparison.OrdinalIgnoreCase)
                    ? "9999MHz"
                    : "9.9G";
            }

            if (item.Id.EndsWith("power", StringComparison.OrdinalIgnoreCase))
            {
                return "999.9W";
            }

            if (IsSpeed(item.Id))
            {
                return string.Equals(item.Unit, "GB", StringComparison.OrdinalIgnoreCase)
                    ? "999GB"
                    : "999MB";
            }

            return "100.0%";
        }

        private static string FormatSpeed(MetricItemConfig item, double bytesPerSecond, out double? displayValue)
        {
            double divisor;
            string unit;
            if (string.Equals(item.Unit, "KB", StringComparison.OrdinalIgnoreCase))
            {
                divisor = 1024.0;
                unit = "KB";
            }
            else if (string.Equals(item.Unit, "MB", StringComparison.OrdinalIgnoreCase))
            {
                divisor = 1024.0 * 1024.0;
                unit = "MB";
            }
            else if (string.Equals(item.Unit, "GB", StringComparison.OrdinalIgnoreCase))
            {
                divisor = 1024.0 * 1024.0 * 1024.0;
                unit = "GB";
            }
            else if (bytesPerSecond >= 1024.0 * 1024.0 * 1024.0)
            {
                divisor = 1024.0 * 1024.0 * 1024.0;
                unit = "GB";
            }
            else if (bytesPerSecond >= 1024.0 * 1024.0)
            {
                divisor = 1024.0 * 1024.0;
                unit = "MB";
            }
            else
            {
                divisor = 1024.0;
                unit = "KB";
            }

            double value = bytesPerSecond / divisor;
            displayValue = value;
            int decimals = value < 10 ? 2 : value < 100 ? 1 : 0;
            if (!string.Equals(item.Unit, "auto", StringComparison.OrdinalIgnoreCase))
            {
                decimals = item.Decimals;
            }

            return value.ToString("F" + decimals, CultureInfo.InvariantCulture) + unit;
        }

        private static bool IsSpeed(string id)
        {
            return id.StartsWith("disk.", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("network.", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsMemory(string id)
        {
            return string.Equals(id, MetricIds.MemoryUsage, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, MetricIds.GpuMemory, StringComparison.OrdinalIgnoreCase);
        }
    }
}
