using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using PerfBar.Domain;
using PerfBar.Infrastructure;

namespace PerfBar.Monitoring
{
    internal sealed class LibreHardwareProvider : IMetricProvider
    {
        private static readonly int[] GpuRetrySeconds = { 1, 2, 5, 10, 30 };
        private readonly object syncRoot = new object();
        private readonly AppLogger logger;
        private Computer computer;
        private bool cpuAvailable;
        private bool gpuAvailable;
        private DateTime cpuUnavailableSinceUtc;
        private DateTime gpuUnavailableSinceUtc;
        private DateTime nextOpenAttemptUtc;
        private DateTime nextGpuRetryUtc;
        private int gpuRetryIndex;
        private bool disposed;

        public LibreHardwareProvider(AppLogger logger)
        {
            this.logger = logger;
        }

        public string Name
        {
            get { return "LibreHardwareMonitor"; }
        }

        public IEnumerable<string> MetricIds
        {
            get
            {
                return new[]
                {
                    Domain.MetricIds.CpuUsage,
                    Domain.MetricIds.CpuTemperature,
                    Domain.MetricIds.CpuFrequency,
                    Domain.MetricIds.CpuPower,
                    Domain.MetricIds.GpuUsage,
                    Domain.MetricIds.GpuTemperature,
                    Domain.MetricIds.GpuFrequency,
                    Domain.MetricIds.GpuPower,
                    Domain.MetricIds.GpuMemory,
                    Domain.MetricIds.GpuMemoryUsedBytes,
                    Domain.MetricIds.GpuMemoryTotalBytes
                };
            }
        }

        public IDictionary<string, double?> Sample()
        {
            lock (syncRoot)
            {
                var values = CreateUnavailableValues();
                if (disposed)
                {
                    return values;
                }

                if (!EnsureComputerOpen())
                {
                    return values;
                }

                SampleCpu(values);
                SampleGpu(values);
                return values;
            }
        }

        public void Dispose()
        {
            lock (syncRoot)
            {
                disposed = true;
                CloseComputer();
            }
        }

        private bool EnsureComputerOpen()
        {
            if (computer != null)
            {
                return true;
            }

            if (DateTime.UtcNow < nextOpenAttemptUtc)
            {
                return false;
            }

            try
            {
                var created = new Computer
                {
                    IsCpuEnabled = true,
                    IsGpuEnabled = true,
                    IsBatteryEnabled = false,
                    IsControllerEnabled = false,
                    IsMemoryEnabled = false,
                    IsMotherboardEnabled = false,
                    IsNetworkEnabled = false,
                    IsPsuEnabled = false,
                    IsStorageEnabled = false
                };
                created.Open();
                computer = created;
                nextOpenAttemptUtc = DateTime.MinValue;
                return true;
            }
            catch (Exception ex)
            {
                CloseComputer();
                nextOpenAttemptUtc = DateTime.UtcNow.AddSeconds(5);
                SetCpuAvailable(false, ex.Message);
                SetGpuAvailable(false, ex.Message);
                return false;
            }
        }

        private void SampleCpu(IDictionary<string, double?> values)
        {
            try
            {
                List<IHardware> cpuHardware = computer.Hardware
                    .Where(hardware => hardware.HardwareType == HardwareType.Cpu)
                    .ToList();
                if (cpuHardware.Count == 0)
                {
                    throw new InvalidOperationException("未枚举到 CPU 节点。");
                }

                var sensors = new List<ISensor>();
                foreach (IHardware hardware in cpuHardware)
                {
                    UpdateAndCollect(hardware, sensors);
                }

                values[Domain.MetricIds.CpuUsage] = SelectCpuUsage(sensors);
                values[Domain.MetricIds.CpuTemperature] = SelectCpuTemperature(sensors);
                values[Domain.MetricIds.CpuFrequency] = SelectCpuFrequency(sensors);
                values[Domain.MetricIds.CpuPower] = SelectByName(
                    sensors,
                    SensorType.Power,
                    "package",
                    "cpu package");
                SetCpuAvailable(true, null);
            }
            catch (Exception ex)
            {
                SetCpuAvailable(false, ex.Message);
            }
        }

        private void SampleGpu(IDictionary<string, double?> values)
        {
            if (!computer.IsGpuEnabled)
            {
                if (DateTime.UtcNow < nextGpuRetryUtc)
                {
                    return;
                }

                try
                {
                    computer.IsGpuEnabled = true;
                }
                catch (Exception ex)
                {
                    ScheduleGpuRetry(ex.Message);
                    return;
                }
            }

            try
            {
                List<IHardware> gpuHardware = computer.Hardware
                    .Where(hardware => hardware.HardwareType == HardwareType.GpuNvidia)
                    .ToList();
                if (gpuHardware.Count == 0)
                {
                    throw new InvalidOperationException("未枚举到 NVIDIA GPU 节点。");
                }

                var sensors = new List<ISensor>();
                foreach (IHardware hardware in gpuHardware)
                {
                    UpdateAndCollect(hardware, sensors);
                }

                values[Domain.MetricIds.GpuUsage] = SelectByName(
                    sensors,
                    SensorType.Load,
                    "gpu core",
                    "core");
                values[Domain.MetricIds.GpuTemperature] = SelectByName(
                    sensors,
                    SensorType.Temperature,
                    "gpu core",
                    "core");
                values[Domain.MetricIds.GpuFrequency] = SelectByName(
                    sensors,
                    SensorType.Clock,
                    "gpu core",
                    "core");
                values[Domain.MetricIds.GpuPower] = SelectByName(
                    sensors,
                    SensorType.Power,
                    "gpu package",
                    "gpu power",
                    "board power");
                double? usedBytes;
                double? totalBytes;
                values[Domain.MetricIds.GpuMemory] = SelectGpuMemoryUsage(sensors, out usedBytes, out totalBytes);
                values[Domain.MetricIds.GpuMemoryUsedBytes] = usedBytes;
                values[Domain.MetricIds.GpuMemoryTotalBytes] = totalBytes;
                gpuRetryIndex = 0;
                nextGpuRetryUtc = DateTime.MinValue;
                SetGpuAvailable(true, null);
            }
            catch (Exception ex)
            {
                try
                {
                    computer.IsGpuEnabled = false;
                }
                catch
                {
                }

                ScheduleGpuRetry(ex.Message);
            }
        }

        private void ScheduleGpuRetry(string reason)
        {
            int seconds = gpuRetryIndex < GpuRetrySeconds.Length
                ? GpuRetrySeconds[gpuRetryIndex]
                : 30;
            if (gpuRetryIndex < GpuRetrySeconds.Length)
            {
                gpuRetryIndex++;
            }

            nextGpuRetryUtc = DateTime.UtcNow.AddSeconds(seconds);
            SetGpuAvailable(false, reason);
        }

        private void SetCpuAvailable(bool available, string reason)
        {
            if (cpuAvailable == available)
            {
                return;
            }

            cpuAvailable = available;
            if (!available)
            {
                cpuUnavailableSinceUtc = DateTime.UtcNow;
                logger.Warn("CPU 传感器已不可用：" + reason, null);
            }
            else
            {
                logger.Info("CPU 传感器已恢复，可用中断 " + FormatDuration(cpuUnavailableSinceUtc) + "。");
            }
        }

        private void SetGpuAvailable(bool available, string reason)
        {
            if (gpuAvailable == available)
            {
                return;
            }

            gpuAvailable = available;
            if (!available)
            {
                gpuUnavailableSinceUtc = DateTime.UtcNow;
                logger.Warn("NVIDIA GPU 传感器已不可用：" + reason, null);
            }
            else
            {
                logger.Info("NVIDIA GPU 传感器已恢复，可用中断 " + FormatDuration(gpuUnavailableSinceUtc) + "。");
            }
        }

        private void CloseComputer()
        {
            if (computer == null)
            {
                return;
            }

            try
            {
                computer.Close();
            }
            catch
            {
            }

            computer = null;
        }

        private static IDictionary<string, double?> CreateUnavailableValues()
        {
            return new Dictionary<string, double?>
            {
                { Domain.MetricIds.CpuUsage, null },
                { Domain.MetricIds.CpuTemperature, null },
                { Domain.MetricIds.CpuFrequency, null },
                { Domain.MetricIds.CpuPower, null },
                { Domain.MetricIds.GpuUsage, null },
                { Domain.MetricIds.GpuTemperature, null },
                { Domain.MetricIds.GpuFrequency, null },
                { Domain.MetricIds.GpuPower, null },
                { Domain.MetricIds.GpuMemory, null },
                { Domain.MetricIds.GpuMemoryUsedBytes, null },
                { Domain.MetricIds.GpuMemoryTotalBytes, null }
            };
        }

        private static void UpdateAndCollect(IHardware hardware, ICollection<ISensor> sensors)
        {
            hardware.Update();
            foreach (ISensor sensor in hardware.Sensors)
            {
                sensors.Add(sensor);
            }

            foreach (IHardware subHardware in hardware.SubHardware)
            {
                UpdateAndCollect(subHardware, sensors);
            }
        }

        private static double? SelectCpuUsage(IEnumerable<ISensor> sensors)
        {
            double? total = SelectByName(sensors, SensorType.Load, "cpu total", "total");
            return total ?? AverageValid(
                sensors.Where(sensor => sensor.SensorType == SensorType.Load &&
                    ContainsAny(sensor.Name, "cpu core", "core")));
        }

        private static double? SelectCpuTemperature(IEnumerable<ISensor> sensors)
        {
            double? package = SelectByName(
                sensors,
                SensorType.Temperature,
                "cpu package",
                "package");
            if (package.HasValue)
            {
                return package;
            }

            var coreValues = sensors
                .Where(sensor => sensor.SensorType == SensorType.Temperature &&
                    ContainsAny(sensor.Name, "core max", "cpu core", "core"))
                .Select(GetValidValue)
                .Where(value => value.HasValue)
                .Select(value => value.Value)
                .ToArray();
            return coreValues.Length == 0 ? (double?)null : coreValues.Max();
        }

        private static double? SelectCpuFrequency(IEnumerable<ISensor> sensors)
        {
            return AverageValid(
                sensors.Where(sensor => sensor.SensorType == SensorType.Clock &&
                    ContainsAny(sensor.Name, "cpu core", "core")));
        }

        private static double? SelectGpuMemoryUsage(
            IEnumerable<ISensor> sensors,
            out double? usedBytes,
            out double? totalBytes)
        {
            usedBytes = null;
            totalBytes = null;
            double? load = SelectByName(sensors, SensorType.Load, "gpu memory", "memory");
            double? used = SelectByName(sensors, SensorType.SmallData, "memory used", "gpu memory used");
            double? total = SelectByName(sensors, SensorType.SmallData, "memory total", "gpu memory total");
            double multiplier = 1024.0 * 1024.0;
            if (!used.HasValue || !total.HasValue || total.Value <= 0)
            {
                used = SelectByName(sensors, SensorType.Data, "memory used", "gpu memory used");
                total = SelectByName(sensors, SensorType.Data, "memory total", "gpu memory total");
                multiplier = 1024.0 * 1024.0 * 1024.0;
            }

            if (used.HasValue && total.HasValue && total.Value > 0)
            {
                usedBytes = used.Value * multiplier;
                totalBytes = total.Value * multiplier;
                return ClampPercent(used.Value * 100.0 / total.Value);
            }

            return load.HasValue ? ClampPercent(load.Value) : (double?)null;
        }

        private static double? SelectByName(
            IEnumerable<ISensor> sensors,
            SensorType sensorType,
            params string[] names)
        {
            foreach (string name in names)
            {
                ISensor sensor = sensors.FirstOrDefault(candidate =>
                    candidate.SensorType == sensorType &&
                    candidate.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 &&
                    GetValidValue(candidate).HasValue);
                if (sensor != null)
                {
                    return GetValidValue(sensor);
                }
            }

            return null;
        }

        private static double? AverageValid(IEnumerable<ISensor> sensors)
        {
            double[] values = sensors
                .Select(GetValidValue)
                .Where(value => value.HasValue && value.Value > 0)
                .Select(value => value.Value)
                .ToArray();
            return values.Length == 0 ? (double?)null : values.Average();
        }

        private static double? GetValidValue(ISensor sensor)
        {
            if (sensor == null || !sensor.Value.HasValue)
            {
                return null;
            }

            double value = sensor.Value.Value;
            return double.IsNaN(value) || double.IsInfinity(value) || value < 0 ? (double?)null : value;
        }

        private static bool ContainsAny(string value, params string[] parts)
        {
            return parts.Any(part => value.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static double ClampPercent(double value)
        {
            return Math.Max(0, Math.Min(100, value));
        }

        private static string FormatDuration(DateTime unavailableSinceUtc)
        {
            if (unavailableSinceUtc == DateTime.MinValue)
            {
                return "0 秒";
            }

            return Math.Max(0, (int)(DateTime.UtcNow - unavailableSinceUtc).TotalSeconds) + " 秒";
        }
    }
}
