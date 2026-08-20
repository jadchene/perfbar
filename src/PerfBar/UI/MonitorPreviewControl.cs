using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using PerfBar.Configuration;
using PerfBar.Domain;

namespace PerfBar.UI
{
    internal sealed class MonitorPreviewControl : Control
    {
        private static readonly string[,] Pairs =
        {
            { MetricIds.CpuUsage, MetricIds.GpuUsage },
            { MetricIds.CpuTemperature, MetricIds.GpuTemperature },
            { MetricIds.CpuFrequency, MetricIds.GpuFrequency },
            { MetricIds.CpuPower, MetricIds.GpuPower },
            { MetricIds.MemoryUsage, MetricIds.GpuMemory },
            { MetricIds.DiskWrite, MetricIds.DiskRead },
            { MetricIds.NetworkUpload, MetricIds.NetworkDownload }
        };

        private AppConfig config;
        private MonitorSnapshot snapshot = MonitorSnapshot.Empty();

        public MonitorPreviewControl()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Height = 64;
        }

        public void UpdatePreview(AppConfig value, MonitorSnapshot currentSnapshot)
        {
            config = value;
            snapshot = currentSnapshot ?? MonitorSnapshot.Empty();
            BackColor = ParseColor(value.Layout.BackgroundColor, Color.FromArgb(28, 28, 28));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            eventArgs.Graphics.Clear(BackColor);
            if (config == null)
            {
                return;
            }

            IDictionary<string, MetricItemConfig> items = config.Items.ToDictionary(
                item => item.Id,
                StringComparer.OrdinalIgnoreCase);
            int x = config.Layout.PaddingX;
            int rowHeight = Math.Max(1, Height / 2);
            for (int column = 0; column < Pairs.GetLength(0); column++)
            {
                int topWidth = DrawItem(eventArgs.Graphics, items, Pairs[column, 0], x, 0, rowHeight);
                if (topWidth > 0)
                {
                    x += topWidth + config.Layout.ColumnGap;
                }
            }

            x = config.Layout.PaddingX;
            for (int column = 0; column < Pairs.GetLength(0); column++)
            {
                int bottomWidth = DrawItem(eventArgs.Graphics, items, Pairs[column, 1], x, rowHeight, rowHeight);
                if (bottomWidth > 0)
                {
                    x += bottomWidth + config.Layout.ColumnGap;
                }
            }
        }

        private int DrawItem(
            Graphics graphics,
            IDictionary<string, MetricItemConfig> items,
            string id,
            int x,
            int y,
            int rowHeight)
        {
            MetricItemConfig item;
            if (!items.TryGetValue(id, out item) || !item.Visible)
            {
                return 0;
            }

            using (var font = CreateFont())
            {
                const TextFormatFlags flags = TextFormatFlags.NoPadding |
                    TextFormatFlags.NoPrefix |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.VerticalCenter;
                Size labelSize = TextRenderer.MeasureText(item.DisplayName, font, Size.Empty, flags);
                TextRenderer.DrawText(
                    graphics,
                    item.DisplayName,
                    font,
                    new Rectangle(x + item.SpacingBefore, y, labelSize.Width, rowHeight),
                    ParseColor(item.LabelColor, Color.LightBlue),
                    flags);
                double? rawValue = GetRawValue(item);
                double? displayValue;
                string text = MetricFormatter.Format(item, rawValue, out displayValue);
                Size valueSize = TextRenderer.MeasureText(
                    MetricFormatter.GetMaximumTemplate(item),
                    font,
                    Size.Empty,
                    flags);
                int valueX = x + item.SpacingBefore + labelSize.Width + 4;
                TextRenderer.DrawText(
                    graphics,
                    text,
                    font,
                    new Rectangle(valueX, y, valueSize.Width, rowHeight),
                    ValueColor(item, displayValue, rawValue),
                    flags);
                return item.Width > 0
                    ? item.Width
                    : item.SpacingBefore + labelSize.Width + 4 + valueSize.Width + item.SpacingAfter;
            }
        }

        private Font CreateFont()
        {
            try
            {
                return new Font(
                    config.Layout.FontFamily,
                    config.Layout.FontSize,
                    config.Layout.Bold ? FontStyle.Bold : FontStyle.Regular,
                    GraphicsUnit.Point);
            }
            catch
            {
                return new Font(
                    "Microsoft YaHei UI",
                    config.Layout.FontSize,
                    config.Layout.Bold ? FontStyle.Bold : FontStyle.Regular,
                    GraphicsUnit.Point);
            }
        }

        private double? GetRawValue(MetricItemConfig item)
        {
            if (!string.Equals(item.Unit, "%", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(item.Id, MetricIds.MemoryUsage, StringComparison.OrdinalIgnoreCase))
                {
                    return snapshot.GetValue(MetricIds.MemoryUsedBytes);
                }

                if (string.Equals(item.Id, MetricIds.GpuMemory, StringComparison.OrdinalIgnoreCase))
                {
                    return snapshot.GetValue(MetricIds.GpuMemoryUsedBytes);
                }
            }

            return snapshot.GetValue(item.Id);
        }

        private static Color ValueColor(MetricItemConfig item, double? value, double? rawValue)
        {
            if (IsSpeedMetric(item.Id) && rawValue.HasValue)
            {
                if (item.DangerValue.HasValue &&
                    rawValue.Value / UnitDivider(item.DangerValueUnit) >= item.DangerValue.Value)
                {
                    return ParseColor(item.DangerColor, Color.Red);
                }

                if (item.WarningValue.HasValue &&
                    rawValue.Value / UnitDivider(item.WarningValueUnit) >= item.WarningValue.Value)
                {
                    return ParseColor(item.WarningColor, Color.Gold);
                }

                return ParseColor(item.NormalColor, Color.PaleGreen);
            }

            if (value.HasValue && item.DangerValue.HasValue && value.Value >= item.DangerValue.Value)
            {
                return ParseColor(item.DangerColor, Color.Red);
            }

            if (value.HasValue && item.WarningValue.HasValue && value.Value >= item.WarningValue.Value)
            {
                return ParseColor(item.WarningColor, Color.Gold);
            }

            return ParseColor(item.NormalColor, Color.PaleGreen);
        }

        private static bool IsSpeedMetric(string id)
        {
            return id.StartsWith("disk.", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("network.", StringComparison.OrdinalIgnoreCase);
        }

        private static double UnitDivider(string unit)
        {
            return 1024.0 * 1024.0;
        }

        private static Color ParseColor(string value, Color fallback)
        {
            try
            {
                return ColorTranslator.FromHtml(value);
            }
            catch
            {
                return fallback;
            }
        }
    }
}
