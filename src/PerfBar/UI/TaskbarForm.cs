using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using PerfBar.Configuration;
using PerfBar.Domain;
using PerfBar.Infrastructure;

namespace PerfBar.UI
{
    internal sealed class TaskbarForm : Form
    {
        private const int WmDisplayChange = 0x007E;
        private static readonly string[,] ColumnMetricIds =
        {
            { MetricIds.CpuUsage, MetricIds.GpuUsage },
            { MetricIds.CpuTemperature, MetricIds.GpuTemperature },
            { MetricIds.CpuFrequency, MetricIds.GpuFrequency },
            { MetricIds.CpuPower, MetricIds.GpuPower },
            { MetricIds.MemoryUsage, MetricIds.GpuMemory },
            { MetricIds.DiskWrite, MetricIds.DiskRead },
            { MetricIds.NetworkUpload, MetricIds.NetworkDownload }
        };

        private readonly AppLogger logger;
        private readonly Timer hostTimer;
        private readonly ContextMenuStrip contextMenu;
        private readonly IDictionary<string, Font> fonts = new Dictionary<string, Font>();
        private readonly int taskbarCreatedMessage;
        private AppConfig config;
        private MonitorSnapshot snapshot = MonitorSnapshot.Empty();
        private IDictionary<string, MetricItemConfig> items;
        private TaskbarAttachment attachment;
        private bool allowClose;
        private bool lastAttachFailed;

        public TaskbarForm(AppConfig config, AppLogger logger)
        {
            this.logger = logger;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "PerfBar";

            contextMenu = CreateContextMenu();
            ApplyConfig(config);
            taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
            hostTimer = new Timer { Interval = 2000 };
            hostTimer.Tick += HostTimerOnTick;
            hostTimer.Start();
            SystemEvents.DisplaySettingsChanged += SystemEventsOnDisplaySettingsChanged;
        }

        public event EventHandler SettingsRequested;

        public event EventHandler RestartRequested;

        public event EventHandler ExitRequested;

        public event EventHandler MonitorDoubleClicked;

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int WsExToolWindow = 0x00000080;
                const int WsExLayered = 0x00080000;
                const int WsExNoActivate = 0x08000000;
                CreateParams parameters = base.CreateParams;
                parameters.ExStyle |= WsExToolWindow | WsExLayered | WsExNoActivate;
                return parameters;
            }
        }

        public void InitializeHost()
        {
            if (!IsHandleCreated)
            {
                CreateControl();
            }

            TryAttach();
        }

        public void ApplyConfig(AppConfig value)
        {
            config = value;
            items = config.Items.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            DisposeFonts();
            BackColor = ParseColor(config.Layout.BackgroundColor, Color.FromArgb(28, 28, 28));
            RecalculateLayout();
            Invalidate();
            if (IsHandleCreated)
            {
                TryAttach();
            }
        }

        public void UpdateSnapshot(MonitorSnapshot value)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action<MonitorSnapshot>(UpdateSnapshot), value);
                return;
            }

            snapshot = value ?? MonitorSnapshot.Empty();
            Invalidate();
        }

        public void CloseForExit()
        {
            allowClose = true;
            Close();
        }

        protected override void OnPaint(PaintEventArgs eventArgs)
        {
            eventArgs.Graphics.Clear(BackColor);
            int scalePadding = ScaleLogical(config.Layout.PaddingX);
            int rowGap = ScaleLogical(config.Layout.RowGap);
            int rowHeight = Math.Max(1, (ClientSize.Height - rowGap) / 2);
            int gap = ScaleLogical(config.Layout.ColumnGap);
            int x = scalePadding;
            for (int column = 0; column < ColumnMetricIds.GetLength(0); column++)
            {
                int topWidth = GetItemWidth(ColumnMetricIds[column, 0]);
                DrawItem(eventArgs.Graphics, ColumnMetricIds[column, 0], x, 0, topWidth, rowHeight);
                if (topWidth > 0)
                {
                    x += topWidth + gap;
                }
            }

            x = scalePadding;
            for (int column = 0; column < ColumnMetricIds.GetLength(0); column++)
            {
                int bottomWidth = GetItemWidth(ColumnMetricIds[column, 1]);
                DrawItem(
                    eventArgs.Graphics,
                    ColumnMetricIds[column, 1],
                    x,
                    rowHeight + rowGap,
                    bottomWidth,
                    rowHeight);
                if (bottomWidth > 0)
                {
                    x += bottomWidth + gap;
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs eventArgs)
        {
            base.OnMouseDoubleClick(eventArgs);
            if (eventArgs.Button == MouseButtons.Left)
            {
                Raise(MonitorDoubleClicked);
            }
        }

        protected override void OnMouseUp(MouseEventArgs eventArgs)
        {
            base.OnMouseUp(eventArgs);
            if (eventArgs.Button == MouseButtons.Right)
            {
                contextMenu.Show(this, eventArgs.Location);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (!allowClose)
            {
                eventArgs.Cancel = true;
                return;
            }

            base.OnFormClosing(eventArgs);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.DisplaySettingsChanged -= SystemEventsOnDisplaySettingsChanged;
                hostTimer.Stop();
                hostTimer.Dispose();
                contextMenu.Dispose();
                DisposeFonts();
            }

            base.Dispose(disposing);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == taskbarCreatedMessage || message.Msg == WmDisplayChange)
            {
                BeginInvoke(new Action(TryAttach));
            }

            base.WndProc(ref message);
        }

        private ContextMenuStrip CreateContextMenu()
        {
            var menu = new ContextMenuStrip
            {
                ShowImageMargin = false,
                Renderer = new CenteredTextRenderer()
            };
            menu.Items.Add(CreateMenuEntry("设置", delegate { Raise(SettingsRequested); }));
            menu.Items.Add(CreateMenuEntry("重启", delegate { Raise(RestartRequested); }));
            menu.Items.Add(CreateMenuEntry("关闭", delegate { Raise(ExitRequested); }));
            menu.Items.Add(new ToolStripSeparator());
            string version = Assembly.GetExecutingAssembly()
                .GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false)
                .Cast<AssemblyInformationalVersionAttribute>()
                .Select(attribute => attribute.InformationalVersion)
                .FirstOrDefault() ?? "0.1.0";
            menu.Items.Add(new ToolStripMenuItem(version)
            {
                Enabled = false,
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = false,
                Width = 96
            });
            return menu;
        }

        private static ToolStripMenuItem CreateMenuEntry(string text, EventHandler onClick)
        {
            return new ToolStripMenuItem(text, null, onClick)
            {
                TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = false,
                Width = 96
            };
        }

        private sealed class CenteredTextRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs eventArgs)
            {
                Rectangle bounds = eventArgs.Item.ContentRectangle;
                using (var format = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center
                })
                {
                    Color textColor = eventArgs.Item.Enabled
                        ? eventArgs.TextColor
                        : SystemColors.GrayText;
                    eventArgs.Graphics.DrawString(
                        eventArgs.Text,
                        eventArgs.TextFont,
                        new SolidBrush(textColor),
                        bounds,
                        format);
                }
            }
        }

        private void DrawItem(Graphics graphics, string metricId, int columnX, int rowY, int columnWidth, int rowHeight)
        {
            MetricItemConfig item;
            if (!items.TryGetValue(metricId, out item) || !item.Visible)
            {
                return;
            }

            Font font = GetFont(item);
            int before = ScaleLogical(item.SpacingBefore);
            int labelWidth = MeasureText(item.DisplayName, font).Width;
            var labelRectangle = new Rectangle(columnX + before, rowY, labelWidth, rowHeight);
            const TextFormatFlags flags = TextFormatFlags.NoPadding |
                TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine |
                TextFormatFlags.VerticalCenter;
            TextRenderer.DrawText(
                graphics,
                item.DisplayName,
                font,
                labelRectangle,
                ParseColor(item.LabelColor, Color.LightBlue),
                flags);

            double? rawValue = GetRawValue(item);
            double? displayValue;
            string text = MetricFormatter.Format(item, rawValue, out displayValue);
            int valueX = labelRectangle.Right + ScaleLogical(4);
            var valueRectangle = new Rectangle(
                valueX,
                rowY,
                Math.Max(1, columnX + columnWidth - valueX),
                rowHeight);
            TextRenderer.DrawText(
                graphics,
                text,
                font,
                valueRectangle,
                GetValueColor(item, displayValue, rawValue),
                flags);
        }

        private void RecalculateLayout()
        {
            int scalePadding = ScaleLogical(config.Layout.PaddingX);
            int gap = ScaleLogical(config.Layout.ColumnGap);
            int topTotal = scalePadding * 2;
            int bottomTotal = scalePadding * 2;
            for (int column = 0; column < ColumnMetricIds.GetLength(0); column++)
            {
                int topWidth = MeasureItemWidth(ColumnMetricIds[column, 0]);
                int bottomWidth = MeasureItemWidth(ColumnMetricIds[column, 1]);
                if (topWidth > 0)
                {
                    topTotal += topWidth + gap;
                }

                if (bottomWidth > 0)
                {
                    bottomTotal += bottomWidth + gap;
                }
            }

            int rowTopWidth = topTotal > scalePadding * 2 ? topTotal - gap : topTotal;
            int rowBottomWidth = bottomTotal > scalePadding * 2 ? bottomTotal - gap : bottomTotal;
            Width = Math.Max(200, Math.Max(rowTopWidth, rowBottomWidth));
        }

        private int MeasureItemWidth(string metricId)
        {
            MetricItemConfig item;
            if (!items.TryGetValue(metricId, out item) || !item.Visible)
            {
                return 0;
            }

            if (item.Width > 0)
            {
                return ScaleLogical(item.Width);
            }

            Font font = GetFont(item);
            return ScaleLogical(item.SpacingBefore) +
                MeasureText(item.DisplayName, font).Width +
                ScaleLogical(4) +
                MeasureText(MetricFormatter.GetMaximumTemplate(item), font).Width +
                ScaleLogical(item.SpacingAfter) +
                ScaleLogical(config.Layout.ColumnReserve);
        }

        private int GetItemWidth(string metricId)
        {
            return Math.Max(0, MeasureItemWidth(metricId));
        }

        private static Size MeasureText(string text, Font font)
        {
            return TextRenderer.MeasureText(
                text,
                font,
                Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        private Font GetFont(MetricItemConfig item)
        {
            string family = config.Layout.FontFamily;
            float size = config.Layout.FontSize;
            bool bold = config.Layout.Bold;
            string key = family + "|" + size + "|" + bold;
            Font font;
            if (fonts.TryGetValue(key, out font))
            {
                return font;
            }

            try
            {
                font = new Font(
                    family,
                    size,
                    bold ? FontStyle.Bold : FontStyle.Regular,
                    GraphicsUnit.Point);
            }
            catch
            {
                font = new Font(
                    "Microsoft YaHei UI",
                    size,
                    bold ? FontStyle.Bold : FontStyle.Regular,
                    GraphicsUnit.Point);
            }

            fonts[key] = font;
            return font;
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

        private Color GetValueColor(MetricItemConfig item, double? value, double? rawValue)
        {
            string color = item.NormalColor;
            if (IsSpeedMetric(item.Id) && rawValue.HasValue)
            {
                if (item.DangerValue.HasValue &&
                    rawValue.Value / UnitDivider(item.DangerValueUnit) >= item.DangerValue.Value)
                {
                    color = item.DangerColor;
                }
                else if (item.WarningValue.HasValue &&
                    rawValue.Value / UnitDivider(item.WarningValueUnit) >= item.WarningValue.Value)
                {
                    color = item.WarningColor;
                }

                return ParseColor(color, Color.PaleGreen);
            }

            if (value.HasValue && item.DangerValue.HasValue && value.Value >= item.DangerValue.Value)
            {
                color = item.DangerColor;
            }
            else if (value.HasValue && item.WarningValue.HasValue && value.Value >= item.WarningValue.Value)
            {
                color = item.WarningColor;
            }

            return ParseColor(color, Color.PaleGreen);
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

        private void HostTimerOnTick(object sender, EventArgs eventArgs)
        {
            if (attachment == null || !TaskbarHost.IsWindowAlive(attachment.TaskbarHandle))
            {
                TryAttach();
            }
        }

        private void SystemEventsOnDisplaySettingsChanged(object sender, EventArgs eventArgs)
        {
            if (!IsDisposed)
            {
                BeginInvoke(new Action(TryAttach));
            }
        }

        private void TryAttach()
        {
            if (IsDisposed)
            {
                return;
            }

            RecalculateLayout();
            TaskbarAttachment result;
            string error;
            if (TaskbarHost.TryAttach(
                this,
                config.General.MonitorDevice,
                config.Layout.Align,
                config.Layout.Offset,
                out result,
                out error))
            {
                attachment = result;
                if (!Visible)
                {
                    Show();
                }

                if (lastAttachFailed)
                {
                    logger.Info("任务栏监控区域已恢复。" +
                        (result.UsedFallback ? " 当前临时使用主显示器。" : string.Empty));
                }

                lastAttachFailed = false;
                Invalidate();
            }
            else
            {
                attachment = null;
                if (!lastAttachFailed)
                {
                    logger.Warn("任务栏监控区域暂不可用：" + error, null);
                }

                lastAttachFailed = true;
            }
        }

        private int ScaleLogical(int value)
        {
            int dpi = IsHandleCreated ? DeviceDpi : 96;
            return (int)Math.Round(value * dpi / 96.0);
        }

        private void DisposeFonts()
        {
            foreach (Font font in fonts.Values)
            {
                font.Dispose();
            }

            fonts.Clear();
        }

        private static Color ParseColor(string html, Color fallback)
        {
            try
            {
                return ColorTranslator.FromHtml(html);
            }
            catch
            {
                return fallback;
            }
        }

        private static void Raise(EventHandler handler)
        {
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string message);
    }
}
