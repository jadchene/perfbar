using System.Collections.Generic;
using System.Runtime.Serialization;

namespace PerfBar.Configuration
{
    [DataContract]
    internal sealed class AppConfig
    {
        [DataMember(Name = "schemaVersion", Order = 1)]
        public int SchemaVersion { get; set; }

        [DataMember(Name = "general", Order = 2)]
        public GeneralConfig General { get; set; }

        [DataMember(Name = "layout", Order = 3)]
        public LayoutConfig Layout { get; set; }

        [DataMember(Name = "items", Order = 4)]
        public List<MetricItemConfig> Items { get; set; }
    }

    [DataContract]
    internal sealed class GeneralConfig
    {
        [DataMember(Name = "refreshMs", Order = 1)]
        public int RefreshMs { get; set; }

        [DataMember(Name = "monitorDevice", Order = 2)]
        public string MonitorDevice { get; set; }

        [DataMember(Name = "autoStart", Order = 3)]
        public bool AutoStart { get; set; }

        [DataMember(Name = "doubleClickAction", Order = 4)]
        public string DoubleClickAction { get; set; }

        [DataMember(Name = "networkAdapter", Order = 5)]
        public string NetworkAdapter { get; set; }

        [DataMember(Name = "diskInstance", Order = 6)]
        public string DiskInstance { get; set; }

        [DataMember(Name = "uiFontFamily", Order = 7)]
        public string UiFontFamily { get; set; }
    }

    [DataContract]
    internal sealed class LayoutConfig
    {
        [DataMember(Name = "align", Order = 1)]
        public string Align { get; set; }

        [DataMember(Name = "offset", Order = 2)]
        public int Offset { get; set; }

        [DataMember(Name = "backgroundColor", Order = 3)]
        public string BackgroundColor { get; set; }

        [DataMember(Name = "paddingX", Order = 4)]
        public int PaddingX { get; set; }

        [DataMember(Name = "rowGap", Order = 5)]
        public int RowGap { get; set; }

        [DataMember(Name = "columnGap", Order = 6)]
        public int ColumnGap { get; set; }

        [DataMember(Name = "columnReserve", Order = 7)]
        public int ColumnReserve { get; set; }

        [DataMember(Name = "fontFamily", Order = 8)]
        public string FontFamily { get; set; }

        [DataMember(Name = "fontSize", Order = 9)]
        public float FontSize { get; set; }

        [DataMember(Name = "bold", Order = 10)]
        public bool Bold { get; set; }
    }

    [DataContract]
    internal sealed class MetricItemConfig
    {
        [DataMember(Name = "id", Order = 1)]
        public string Id { get; set; }

        [DataMember(Name = "visible", Order = 2)]
        public bool Visible { get; set; }

        [DataMember(Name = "displayName", Order = 3)]
        public string DisplayName { get; set; }

        [DataMember(Name = "labelColor", Order = 4)]
        public string LabelColor { get; set; }

        [DataMember(Name = "normalColor", Order = 5)]
        public string NormalColor { get; set; }

        [DataMember(Name = "warningColor", Order = 6)]
        public string WarningColor { get; set; }

        [DataMember(Name = "dangerColor", Order = 7)]
        public string DangerColor { get; set; }

        [DataMember(Name = "warningValue", Order = 8, EmitDefaultValue = true)]
        public double? WarningValue { get; set; }

        [DataMember(Name = "dangerValue", Order = 9, EmitDefaultValue = true)]
        public double? DangerValue { get; set; }

        [DataMember(Name = "unit", Order = 10)]
        public string Unit { get; set; }

        [DataMember(Name = "decimals", Order = 11)]
        public int Decimals { get; set; }

        [DataMember(Name = "spacingBefore", Order = 12)]
        public int SpacingBefore { get; set; }

        [DataMember(Name = "spacingAfter", Order = 13)]
        public int SpacingAfter { get; set; }

        [DataMember(Name = "width", Order = 14)]
        public int Width { get; set; }

        [DataMember(Name = "warningValueUnit", Order = 15)]
        public string WarningValueUnit { get; set; }

        [DataMember(Name = "dangerValueUnit", Order = 16)]
        public string DangerValueUnit { get; set; }
    }
}
