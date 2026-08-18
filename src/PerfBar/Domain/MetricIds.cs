using System.Collections.Generic;

namespace PerfBar.Domain
{
    internal static class MetricIds
    {
        public const string CpuUsage = "cpu.usage";
        public const string CpuTemperature = "cpu.temperature";
        public const string CpuFrequency = "cpu.frequency";
        public const string CpuPower = "cpu.power";
        public const string GpuUsage = "gpu.usage";
        public const string GpuTemperature = "gpu.temperature";
        public const string GpuFrequency = "gpu.frequency";
        public const string GpuPower = "gpu.power";
        public const string MemoryUsage = "memory.usage";
        public const string MemoryUsedBytes = "memory.usedBytes";
        public const string MemoryTotalBytes = "memory.totalBytes";
        public const string GpuMemory = "gpu.memory";
        public const string GpuMemoryUsedBytes = "gpu.memory.usedBytes";
        public const string GpuMemoryTotalBytes = "gpu.memory.totalBytes";
        public const string DiskRead = "disk.read";
        public const string DiskWrite = "disk.write";
        public const string NetworkDownload = "network.download";
        public const string NetworkUpload = "network.upload";

        public static readonly IList<string> All = new[]
        {
            CpuUsage,
            CpuTemperature,
            CpuFrequency,
            CpuPower,
            GpuUsage,
            GpuTemperature,
            GpuFrequency,
            GpuPower,
            MemoryUsage,
            MemoryUsedBytes,
            MemoryTotalBytes,
            GpuMemory,
            GpuMemoryUsedBytes,
            GpuMemoryTotalBytes,
            DiskRead,
            DiskWrite,
            NetworkDownload,
            NetworkUpload
        };
    }
}
