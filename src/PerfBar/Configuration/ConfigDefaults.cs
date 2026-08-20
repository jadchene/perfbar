using System.Collections.Generic;

namespace PerfBar.Configuration
{
    internal static class ConfigDefaults
    {
        public const int CurrentSchemaVersion = 1;

        public static AppConfig Create()
        {
            return new AppConfig
            {
                SchemaVersion = CurrentSchemaVersion,
                General = new GeneralConfig
                {
                    RefreshMs = 1000,
                    MonitorDevice = "primary",
                    AutoStart = false,
                    DoubleClickAction = "taskManager",
                    NetworkAdapter = "auto",
                    DiskInstance = "_Total",
                    UiFontFamily = "Microsoft YaHei UI"
                },
                Layout = new LayoutConfig
                {
                    Align = "left",
                    Offset = 0,
                    BackgroundColor = "#1C1C1C",
                    PaddingX = 6,
                    RowGap = 0,
                    ColumnGap = 3,
                    ColumnReserve = 0,
                    FontFamily = "Microsoft YaHei UI",
                    FontSize = 9,
                    Bold = false
                },
                Items = CreateItems()
            };
        }

        private static List<MetricItemConfig> CreateItems()
        {
            return new List<MetricItemConfig>
            {
                Item("cpu.usage", "CPUU:", "%", 2, 80, 95),
                Item("gpu.usage", "GPUU:", "%", 2, 80, 95),
                Item("cpu.temperature", "CPUT:", "C", 1, 80, 95),
                Item("gpu.temperature", "GPUT:", "C", 1, 80, 95),
                Item("cpu.frequency", "CPUF:", "G", 1, null, null),
                Item("gpu.frequency", "GPUF:", "G", 1, null, null),
                Item("cpu.power", "CPUP:", "W", 1, null, null),
                Item("gpu.power", "GPUP:", "W", 1, null, null),
                Item("memory.usage", "CMEM:", "%", 1, 80, 95),
                Item("gpu.memory", "GMEM:", "%", 1, 80, 95),
                Item("disk.write", "SSD↑:", "auto", 2, null, null),
                Item("disk.read", "SSD↓:", "auto", 2, null, null),
                Item("network.upload", "NET↑:", "auto", 2, null, null),
                Item("network.download", "NET↓:", "auto", 2, null, null)
            };
        }

        private static MetricItemConfig Item(
            string id,
            string displayName,
            string unit,
            int decimals,
            double? warningValue,
            double? dangerValue)
        {
            return new MetricItemConfig
            {
                Id = id,
                Visible = true,
                DisplayName = displayName,
                LabelColor = "#B0D8FF",
                NormalColor = "#C1FFC1",
                WarningColor = "#FFC107",
                DangerColor = "#FF5252",
                WarningValue = warningValue,
                DangerValue = dangerValue,
                Unit = unit,
                Decimals = decimals,
                SpacingBefore = 0,
                SpacingAfter = 3,
                WarningValueUnit = "MB",
                DangerValueUnit = "MB"
            };
        }
    }
}
