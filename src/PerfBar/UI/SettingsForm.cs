using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using PerfBar.Configuration;
using PerfBar.Domain;
using PerfBar.Monitoring;
using PerfBar.Services;

namespace PerfBar.UI
{
    internal sealed class SettingsForm : Form
    {
        private readonly ConfigService configService;
        private readonly AutoStartService autoStartService;
        private readonly PawnIoStatusService pawnIoStatusService;
        private readonly Func<MonitorSnapshot> snapshotProvider;
        private readonly Func<IList<NetworkAdapterInfo>> adapterProvider;
        private readonly Action<AppConfig> applyCallback;
        private readonly Panel basicPage = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White
        };
        private readonly Panel itemsPage = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White
        };
        private readonly Panel layoutPage = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White
        };
        private readonly Button[] navigationButtons = new Button[3];
        private readonly NumericUpDown refreshInput = NumberInput(500, 60000);
        private readonly ComboBox uiFontInput = ChoiceInput();
        private readonly ComboBox displayInput = ChoiceInput();
        private readonly ComboBox networkInput = ChoiceInput();
        private readonly CheckBox autoStartInput = new CheckBox { Text = "登录 Windows 后自动启动", AutoSize = true };
        private readonly ComboBox doubleClickInput = ChoiceInput();
        private readonly Label autoStartStatusLabel = new Label { AutoSize = true };
        private readonly Label pawnIoStatusLabel = new Label { AutoSize = true };
        private readonly ListBox itemList = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            BorderStyle = BorderStyle.FixedSingle
        };
        private readonly MonitorPreviewControl preview = new MonitorPreviewControl { Dock = DockStyle.Top };
        private readonly CheckBox itemVisible = new CheckBox { Text = "显示", AutoSize = true };
        private readonly TextBox itemName = new TextBox();
        private readonly ComboBox layoutFontInput = ChoiceInput();
        private readonly NumericUpDown layoutFontSizeInput = NumberInput(6, 18);
        private readonly CheckBox layoutBoldInput = new CheckBox { Text = "粗体", AutoSize = true };
        private readonly Button itemLabelColor = ColorButton();
        private readonly Button itemNormalColor = ColorButton();
        private readonly Button itemWarningColor = ColorButton();
        private readonly Button itemDangerColor = ColorButton();
        private readonly TextBox itemWarningValue = new TextBox();
        private readonly TextBox itemDangerValue = new TextBox();
        private readonly Label itemWarningHint = HintLabel("留空则关闭");
        private readonly Label itemDangerHint = HintLabel("留空则关闭");
        private readonly ComboBox itemUnit = ChoiceInput();
        private readonly NumericUpDown itemDecimals = NumberInput(0, 2);
        private readonly NumericUpDown itemSpacingBefore = NumberInput(0, 40);
        private readonly NumericUpDown itemSpacingAfter = NumberInput(0, 40);
        private readonly NumericUpDown itemWidthInput = NumberInput(0, 200);
        private readonly Button backgroundColor = ColorButton();
        private readonly NumericUpDown paddingInput = NumberInput(0, 80);
        private readonly NumericUpDown rowGapInput = NumberInput(0, 40);
        private readonly NumericUpDown columnGapInput = NumberInput(0, 80);
        private readonly NumericUpDown columnReserveInput = NumberInput(0, 80);
        private readonly ComboBox alignInput = ChoiceInput();
        private readonly NumericUpDown offsetInput = NumberInput(-2000, 2000);
        private readonly Timer previewTimer = new Timer { Interval = 500 };
        private AppConfig working;
        private MetricItemConfig activeItem;
        private bool loadingItem;
        private bool closingWithSave;
        private Font navigationRegularFont;
        private Font navigationSelectedFont;
        private readonly List<Font> ownedFonts = new List<Font>();
        private int selectedPageIndex;

        public SettingsForm(
            AppConfig current,
            ConfigService configService,
            AutoStartService autoStartService,
            PawnIoStatusService pawnIoStatusService,
            Func<MonitorSnapshot> snapshotProvider,
            Func<IList<NetworkAdapterInfo>> adapterProvider,
            Action<AppConfig> applyCallback)
        {
            this.configService = configService;
            this.autoStartService = autoStartService;
            this.pawnIoStatusService = pawnIoStatusService;
            this.snapshotProvider = snapshotProvider;
            this.adapterProvider = adapterProvider;
            this.applyCallback = applyCallback;
            working = configService.Clone(current);

            Text = "PerfBar 设置";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(780, 600);
            MinimumSize = new Size(720, 560);
            ShowInTaskbar = true;
            ShowIcon = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.Sizable;
            Font = CreateUiFont(working.General.UiFontFamily);
            ownedFonts.Add(Font);
            navigationRegularFont = new Font(Font.FontFamily, 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            navigationSelectedFont = new Font(Font.FontFamily, 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            BackColor = Color.FromArgb(245, 246, 248);

            basicPage.Controls.Add(CreateBasicContent());
            itemsPage.Controls.Add(CreateItemsContent());
            layoutPage.Controls.Add(CreateLayoutContent());
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                BackColor = Color.White
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 164));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.Controls.Add(CreateNavigation(), 0, 0);
            var content = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0),
                Margin = Padding.Empty,
                BackColor = Color.White
            };
            content.Controls.Add(basicPage);
            content.Controls.Add(itemsPage);
            content.Controls.Add(layoutPage);
            body.Controls.Add(content, 1, 0);
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            root.Controls.Add(body, 0, 0);
            root.Controls.Add(CreateFooter(), 0, 1);
            Controls.Add(root);

            LoadFontChoices();
            LoadChoices();
            LoadWorkingToControls();
            HookLivePreviewEvents();
            previewTimer.Tick += PreviewTimerOnTick;
            previewTimer.Start();
            SelectPage(0);
        }

        protected override void OnFormClosing(FormClosingEventArgs eventArgs)
        {
            if (!closingWithSave)
            {
                DialogResult = DialogResult.Cancel;
            }

            base.OnFormClosing(eventArgs);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                previewTimer.Stop();
                previewTimer.Dispose();
                navigationRegularFont.Dispose();
                navigationSelectedFont.Dispose();
                foreach (Font font in ownedFonts)
                {
                    font.Dispose();
                }

                ownedFonts.Clear();
            }

            base.Dispose(disposing);
        }

        private Control CreateNavigation()
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14, 12, 14, 14),
                Margin = Padding.Empty,
                BackColor = Color.FromArgb(247, 248, 250)
            };
            var navigation = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 150,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0),
                Margin = Padding.Empty
            };
            string[] labels = { "常规", "显示项", "外观" };
            for (int index = 0; index < labels.Length; index++)
            {
                int pageIndex = index;
                var button = new Button
                {
                    Text = labels[index],
                    Width = 136,
                    Height = 40,
                    Margin = new Padding(0, 2, 0, 2),
                    Padding = new Padding(14, 0, 0, 0),
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Cursor = Cursors.Hand
                };
                button.FlatAppearance.BorderSize = 0;
                button.Click += delegate { SelectPage(pageIndex); };
                navigationButtons[index] = button;
                navigation.Controls.Add(button);
            }

            panel.Controls.Add(navigation);
            return panel;
        }

        private void UpdateNavigation()
        {
            for (int index = 0; index < navigationButtons.Length; index++)
            {
                Button button = navigationButtons[index];
                if (button == null)
                {
                    continue;
                }

                bool selected = IsPageSelected(index);
                button.BackColor = selected
                    ? Color.FromArgb(0, 103, 192)
                    : Color.FromArgb(247, 248, 250);
                button.ForeColor = selected
                    ? Color.White
                    : Color.FromArgb(45, 45, 45);
                button.Font = selected ? navigationSelectedFont : navigationRegularFont;
                button.FlatAppearance.MouseOverBackColor = selected
                    ? Color.FromArgb(0, 88, 164)
                    : Color.FromArgb(236, 241, 247);
            }
        }

        private bool IsPageSelected(int index)
        {
            return index == selectedPageIndex;
        }

        private void SelectPage(int index)
        {
            selectedPageIndex = index;
            basicPage.Visible = index == 0;
            itemsPage.Visible = index == 1;
            layoutPage.Visible = index == 2;
            UpdateNavigation();
        }

        private void RefreshUiFont()
        {
            string oldFamily = Font.FontFamily.Name;
            string newFamily = working.General.UiFontFamily;
            if (string.IsNullOrWhiteSpace(newFamily))
            {
                newFamily = "Microsoft YaHei UI";
            }

            if (string.Equals(oldFamily, newFamily, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Font previous = Font;
            Font = CreateUiFont(newFamily);
            ownedFonts.Remove(previous);
            previous.Dispose();
            ownedFonts.Add(Font);
            navigationRegularFont.Dispose();
            navigationSelectedFont.Dispose();
            navigationRegularFont = new Font(Font.FontFamily, 9.5F, FontStyle.Regular, GraphicsUnit.Point);
            navigationSelectedFont = new Font(Font.FontFamily, 9.5F, FontStyle.Bold, GraphicsUnit.Point);
            UpdateNavigation();
            foreach (Control page in new Control[] { basicPage, itemsPage, layoutPage })
            {
                page.Font = Font;
                RefreshExplicitFonts(page, oldFamily, Font);
            }
        }

        private static void RefreshExplicitFonts(Control parent, string oldFamily, Font replacement)
        {
            foreach (Control child in parent.Controls)
            {
                Font childFont = child.Font;
                if (childFont != null &&
                    string.Equals(childFont.FontFamily.Name, oldFamily, StringComparison.OrdinalIgnoreCase))
                {
                    child.Font = new Font(
                        replacement.FontFamily,
                        childFont.Size,
                        childFont.Style,
                        GraphicsUnit.Point);
                }

                RefreshExplicitFonts(child, oldFamily, replacement);
            }
        }

        private Control CreateBasicContent()
        {
            var table = CreateTable(116);
            AddPageHeader(table, "常规", "配置显示位置、数据来源与启动行为");
            AddRow(table, "界面字体", uiFontInput);
            AddRow(table, "刷新频率", Wrap(refreshInput, HintLabel("毫秒")));
            AddRow(table, "显示器", displayInput);
            AddRow(table, "网络", networkInput);
            AddRow(table, "双击操作", doubleClickInput);
            AddRow(table, "开机自启", Wrap(autoStartInput, autoStartStatusLabel));

            AddDivider(table);
            var pawnIoLink = new LinkLabel
            {
                Text = "下载 / 更新",
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline
            };
            pawnIoLink.LinkClicked += OpenPawnIoOnClick;
            AddRow(table, "PawnIO", Wrap(pawnIoStatusLabel, pawnIoLink));

            return table;
        }

        private Control CreateItemsContent()
        {
            preview.Height = 68;
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterDistance = 174,
                SplitterWidth = 6,
                Padding = new Padding(12, 8, 12, 12)
            };
            itemList.SelectedIndexChanged += ItemListOnSelectedIndexChanged;
            split.Panel1.Controls.Add(itemList);
            split.Panel2.AutoScroll = true;
            var editor = CreateTable(104);
            AddSection(editor, "文字");
            AddRow(editor, "显示", itemVisible);
            AddRow(editor, "名称", itemName);
            AddSection(editor, "颜色与阈值");
            AddRow(editor, "标签颜色", itemLabelColor);
            AddRow(editor, "正常颜色", itemNormalColor);
            AddRow(editor, "警告颜色", itemWarningColor);
            AddRow(editor, "危险颜色", itemDangerColor);
            AddRow(editor, "警告值", Wrap(itemWarningValue, itemWarningHint));
            AddRow(editor, "危险值", Wrap(itemDangerValue, itemDangerHint));
            AddSection(editor, "数值格式");
            AddRow(editor, "单位", itemUnit);
            AddRow(editor, "小数位", itemDecimals);
            AddRow(editor, "前间距", itemSpacingBefore);
            AddRow(editor, "后间距", itemSpacingAfter);
            AddRow(editor, "宽度", Wrap(itemWidthInput, HintLabel("0=自动")));
            split.Panel2.Controls.Add(editor);
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(CreatePageHeaderControl("显示项", "选择项目并调整文字、颜色、阈值和格式"), 0, 0);
            root.Controls.Add(preview, 0, 1);
            root.Controls.Add(split, 0, 2);
            return root;
        }

        private Control CreateLayoutContent()
        {
            var table = CreateTable(116);
            AddPageHeader(table, "外观", "调整任务栏监控区域的背景、间距和位置");
            AddSection(table, "任务栏字体");
            AddRow(table, "字体", layoutFontInput);
            AddRow(table, "字号", layoutFontSizeInput);
            AddRow(table, "样式", layoutBoldInput);
            AddDivider(table);
            AddRow(table, "背景颜色", backgroundColor);
            AddRow(table, "横向内边距", Wrap(paddingInput, HintLabel("像素")));
            AddRow(table, "行间距", rowGapInput);
            AddRow(table, "列间距", columnGapInput);
            AddRow(table, "列宽预留", Wrap(columnReserveInput, HintLabel("像素")));
            AddDivider(table);
            AddRow(table, "显示位置", alignInput);
            AddRow(table, "横向偏移", Wrap(offsetInput, HintLabel("像素")));
            return table;
        }

        private Control CreateFooter()
        {
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(12, 10, 12, 10),
                BackColor = Color.White
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var reset = DialogButton("恢复默认", 96, false);
            reset.Anchor = AnchorStyles.Left;
            reset.Click += ResetCurrentPageOnClick;
            var actions = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty,
                Anchor = AnchorStyles.Right
            };
            var ok = DialogButton("确定", 82, true);
            var cancel = DialogButton("取消", 82, false);
            var apply = DialogButton("应用", 82, false);
            cancel.Click += delegate { Close(); };
            ok.Click += delegate
            {
                if (ApplySettings())
                {
                    closingWithSave = true;
                    DialogResult = DialogResult.OK;
                    Close();
                }
            };
            apply.Click += delegate { ApplySettings(); };
            actions.Controls.Add(ok);
            actions.Controls.Add(cancel);
            actions.Controls.Add(apply);
            footer.Controls.Add(reset, 0, 0);
            footer.Controls.Add(actions, 1, 0);
            AcceptButton = ok;
            CancelButton = cancel;
            return footer;
        }

        private void LoadChoices()
        {
            displayInput.Items.Clear();
            displayInput.Items.Add(new Choice("primary", "主显示器（自动跟随）"));
            int displayNumber = 1;
            foreach (Screen screen in Screen.AllScreens)
            {
                displayInput.Items.Add(new Choice(
                    screen.DeviceName,
                    "显示器 " + displayNumber + " · " + screen.Bounds.Width + "×" + screen.Bounds.Height));
                displayNumber++;
            }

            networkInput.Items.Clear();
            networkInput.Items.Add(new Choice("auto", "自动（跟随系统）"));
            try
            {
                foreach (NetworkAdapterInfo adapter in adapterProvider())
                {
                    networkInput.Items.Add(new Choice(adapter.Id.ToString("D"), adapter.ToString()));
                }
            }
            catch
            {
            }

            doubleClickInput.Items.Add(new Choice("taskManager", "打开任务管理器"));
            doubleClickInput.Items.Add(new Choice("settings", "打开设置"));
            doubleClickInput.Items.Add(new Choice("none", "无操作"));
            alignInput.Items.Add(new Choice("left", "左侧优先（自动避让）"));
            alignInput.Items.Add(new Choice("right", "通知区域左侧"));
        }

        private void LoadFontChoices()
        {
            using (var fonts = new InstalledFontCollection())
            {
                foreach (FontFamily family in fonts.Families.OrderBy(value => value.Name))
                {
                    layoutFontInput.Items.Add(new Choice(family.Name, family.Name));
                    uiFontInput.Items.Add(new Choice(family.Name, family.Name));
                }
            }
        }

        private void LoadWorkingToControls()
        {
            refreshInput.Value = Clamp(refreshInput, working.General.RefreshMs);
            SelectChoice(uiFontInput, working.General.UiFontFamily);
            SelectChoice(displayInput, working.General.MonitorDevice);
            SelectChoice(networkInput, working.General.NetworkAdapter);
            SelectChoice(doubleClickInput, working.General.DoubleClickAction);
            autoStartInput.Checked = working.General.AutoStart;
            RefreshAutoStartStatus();
            RefreshPawnIoStatus();

            SetColorButton(backgroundColor, working.Layout.BackgroundColor);
            SelectChoice(layoutFontInput, working.Layout.FontFamily);
            layoutFontSizeInput.Value = Clamp(layoutFontSizeInput, (decimal)working.Layout.FontSize);
            layoutBoldInput.Checked = working.Layout.Bold;
            paddingInput.Value = Clamp(paddingInput, working.Layout.PaddingX);
            rowGapInput.Value = Clamp(rowGapInput, working.Layout.RowGap);
            columnGapInput.Value = Clamp(columnGapInput, working.Layout.ColumnGap);
            columnReserveInput.Value = Clamp(columnReserveInput, working.Layout.ColumnReserve);
            offsetInput.Value = Clamp(offsetInput, working.Layout.Offset);
            SelectChoice(alignInput, working.Layout.Align);

            itemList.Items.Clear();
            foreach (MetricItemConfig item in working.Items)
            {
                itemList.Items.Add(new ItemListEntry(item));
            }

            itemList.DisplayMember = "Text";
            if (itemList.Items.Count > 0)
            {
                itemList.SelectedIndex = 0;
            }

            UpdatePreview();
        }

        private void LoadItem(MetricItemConfig item)
        {
            loadingItem = true;
            activeItem = item;
            itemVisible.Checked = item.Visible;
            itemName.Text = item.DisplayName;
            SetColorButton(itemLabelColor, item.LabelColor);
            SetColorButton(itemNormalColor, item.NormalColor);
            SetColorButton(itemWarningColor, item.WarningColor);
            SetColorButton(itemDangerColor, item.DangerColor);
            itemWarningValue.Text = FormatNullable(item.WarningValue);
            itemDangerValue.Text = FormatNullable(item.DangerValue);
            bool speedItem = IsSpeedMetric(item.Id);
            itemWarningHint.Text = speedItem ? "MB，留空则关闭" : "留空则关闭";
            itemDangerHint.Text = speedItem ? "MB，留空则关闭" : "留空则关闭";
            itemDecimals.Value = Clamp(itemDecimals, item.Decimals);
            itemSpacingBefore.Value = Clamp(itemSpacingBefore, item.SpacingBefore);
            itemSpacingAfter.Value = Clamp(itemSpacingAfter, item.SpacingAfter);
            itemWidthInput.Value = Clamp(itemWidthInput, item.Width);
            LoadUnitChoices(item.Id, item.Unit);
            loadingItem = false;
        }

        private bool SaveActiveItem(bool showError)
        {
            if (activeItem == null || loadingItem)
            {
                return true;
            }

            double? warning;
            double? danger;
            if (!TryParseNullable(itemWarningValue.Text, out warning) ||
                !TryParseNullable(itemDangerValue.Text, out danger))
            {
                if (showError)
                {
                    ShowValidation("警告值和危险值必须是数字或留空。", itemWarningValue);
                }

                return false;
            }

            activeItem.Visible = itemVisible.Checked;
            activeItem.DisplayName = itemName.Text.Trim();
            activeItem.LabelColor = ColorValue(itemLabelColor);
            activeItem.NormalColor = ColorValue(itemNormalColor);
            activeItem.WarningColor = ColorValue(itemWarningColor);
            activeItem.DangerColor = ColorValue(itemDangerColor);
            activeItem.WarningValue = warning;
            activeItem.DangerValue = danger;
            activeItem.Unit = ChoiceValue(itemUnit);
            activeItem.Decimals = (int)itemDecimals.Value;
            activeItem.SpacingBefore = (int)itemSpacingBefore.Value;
            activeItem.SpacingAfter = (int)itemSpacingAfter.Value;
            activeItem.Width = (int)itemWidthInput.Value;
            itemList.Refresh();
            return true;
        }

        private bool ApplySettings()
        {
            if (!SaveActiveItem(true))
            {
                SelectPage(1);
                return false;
            }

            string previousFontFamily = working.General.UiFontFamily;
            working.General.RefreshMs = (int)refreshInput.Value;
            working.General.UiFontFamily = ChoiceValue(uiFontInput);
            working.General.MonitorDevice = ChoiceValue(displayInput);
            working.General.NetworkAdapter = ChoiceValue(networkInput);
            working.General.DoubleClickAction = ChoiceValue(doubleClickInput);
            working.Layout.FontFamily = ChoiceValue(layoutFontInput);
            working.Layout.FontSize = (float)layoutFontSizeInput.Value;
            working.Layout.Bold = layoutBoldInput.Checked;
            working.Layout.BackgroundColor = ColorValue(backgroundColor);
            working.Layout.PaddingX = (int)paddingInput.Value;
            working.Layout.RowGap = (int)rowGapInput.Value;
            working.Layout.ColumnGap = (int)columnGapInput.Value;
            working.Layout.ColumnReserve = (int)columnReserveInput.Value;
            working.Layout.Align = ChoiceValue(alignInput);
            working.Layout.Offset = (int)offsetInput.Value;

            string validationError;
            if (!configService.TryValidate(working, out validationError))
            {
                MessageBox.Show(validationError, "配置无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            AutoStartStatus status = autoStartService.Query();
            bool effective = status.Exists && status.Enabled && status.MatchesCurrentExecutable;
            if (autoStartInput.Checked != effective || (autoStartInput.Checked && !status.MatchesCurrentExecutable))
            {
                string autoStartError;
                if (!autoStartService.TrySetEnabled(autoStartInput.Checked, out autoStartError))
                {
                    MessageBox.Show(autoStartError, "开机自启", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    RefreshAutoStartStatus();
                    return false;
                }
            }

            working.General.AutoStart = autoStartInput.Checked;
            string saveError;
            if (!configService.TrySave(working, out saveError))
            {
                MessageBox.Show("保存配置失败：" + saveError, "PerfBar", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            AppConfig applied = configService.Clone(working);
            applyCallback(applied);
            working = configService.Clone(applied);
            RebindWorkingItems();
            if (!string.Equals(
                previousFontFamily,
                working.General.UiFontFamily,
                StringComparison.OrdinalIgnoreCase))
            {
                RefreshUiFont();
            }

            RefreshAutoStartStatus();
            UpdatePreview();
            return true;
        }

        private void RebindWorkingItems()
        {
            ItemListEntry selectedEntry = itemList.SelectedItem as ItemListEntry;
            activeItem = null;
            for (int index = 0; index < itemList.Items.Count; index++)
            {
                var entry = itemList.Items[index] as ItemListEntry;
                if (entry == null)
                {
                    continue;
                }

                MetricItemConfig replacement = working.Items.FirstOrDefault(item =>
                    string.Equals(item.Id, entry.Item.Id, StringComparison.OrdinalIgnoreCase));
                if (replacement != null)
                {
                    entry.Item = replacement;
                }

                if (selectedEntry != null && ReferenceEquals(entry, selectedEntry))
                {
                    activeItem = replacement;
                }
            }
        }

        private void ItemListOnSelectedIndexChanged(object sender, EventArgs eventArgs)
        {
            if (loadingItem)
            {
                return;
            }

            ItemListEntry selected = itemList.SelectedItem as ItemListEntry;
            if (selected != null)
            {
                SaveActiveItem(false);
                LoadItem(selected.Item);
                UpdatePreview();
            }
        }

        private void ResetCurrentPageOnClick(object sender, EventArgs eventArgs)
        {
            if (MessageBox.Show(
                "恢复当前页面的默认设置？",
                "恢复默认",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            AppConfig defaults = ConfigDefaults.Create();
            if (selectedPageIndex == 0)
            {
                working.General = defaults.General;
            }
            else if (selectedPageIndex == 1)
            {
                working.Items = defaults.Items;
                activeItem = null;
            }
            else
            {
                working.Layout = defaults.Layout;
            }

            LoadWorkingToControls();
        }

        private void HookLivePreviewEvents()
        {
            itemVisible.CheckedChanged += AnyPreviewValueChanged;
            itemName.TextChanged += AnyPreviewValueChanged;
            layoutFontInput.SelectedIndexChanged += AnyPreviewValueChanged;
            layoutFontSizeInput.ValueChanged += AnyPreviewValueChanged;
            layoutBoldInput.CheckedChanged += AnyPreviewValueChanged;
            itemUnit.SelectedIndexChanged += AnyPreviewValueChanged;
            itemDecimals.ValueChanged += AnyPreviewValueChanged;
            itemSpacingBefore.ValueChanged += AnyPreviewValueChanged;
            itemSpacingAfter.ValueChanged += AnyPreviewValueChanged;
            itemWidthInput.ValueChanged += AnyPreviewValueChanged;
            itemWarningValue.TextChanged += AnyPreviewValueChanged;
            itemDangerValue.TextChanged += AnyPreviewValueChanged;
            itemLabelColor.Click += AnyPreviewValueChanged;
            itemNormalColor.Click += AnyPreviewValueChanged;
            itemWarningColor.Click += AnyPreviewValueChanged;
            itemDangerColor.Click += AnyPreviewValueChanged;
            backgroundColor.Click += AnyPreviewValueChanged;
            paddingInput.ValueChanged += AnyPreviewValueChanged;
            rowGapInput.ValueChanged += AnyPreviewValueChanged;
            columnGapInput.ValueChanged += AnyPreviewValueChanged;
            columnReserveInput.ValueChanged += AnyPreviewValueChanged;
        }

        private void AnyPreviewValueChanged(object sender, EventArgs eventArgs)
        {
            if (!loadingItem)
            {
                SaveActiveItem(false);
                ReadLayoutForPreview();
                UpdatePreview();
            }
        }

        private void ReadLayoutForPreview()
        {
            working.Layout.FontFamily = ChoiceValue(layoutFontInput);
            working.Layout.FontSize = (float)layoutFontSizeInput.Value;
            working.Layout.Bold = layoutBoldInput.Checked;
            working.Layout.BackgroundColor = ColorValue(backgroundColor);
            working.Layout.PaddingX = (int)paddingInput.Value;
            working.Layout.RowGap = (int)rowGapInput.Value;
            working.Layout.ColumnGap = (int)columnGapInput.Value;
            working.Layout.ColumnReserve = (int)columnReserveInput.Value;
        }

        private void PreviewTimerOnTick(object sender, EventArgs eventArgs)
        {
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            preview.UpdatePreview(working, snapshotProvider());
        }

        private void RefreshPawnIoStatus()
        {
            PawnIoStatus status = pawnIoStatusService.Detect();
            pawnIoStatusLabel.Text = !status.IsInstalled
                ? "未检测到"
                : status.IsOutdated
                    ? "版本较旧 · " + status.Version
                    : "已安装 · " + status.Version;
            pawnIoStatusLabel.ForeColor = status.IsInstalled && !status.IsOutdated
                ? Color.ForestGreen
                : Color.DarkOrange;
        }

        private void RefreshAutoStartStatus()
        {
            AutoStartStatus status = autoStartService.Query();
            if (!status.Exists)
            {
                autoStartInput.Checked = false;
                autoStartStatusLabel.Visible = false;
            }
            else if (!status.MatchesCurrentExecutable)
            {
                autoStartStatusLabel.Text = "路径已变化，应用后更新";
                autoStartStatusLabel.ForeColor = Color.DarkOrange;
                autoStartStatusLabel.Visible = true;
            }
            else
            {
                autoStartInput.Checked = status.Enabled;
                autoStartStatusLabel.Visible = false;
            }
        }

        private void OpenPawnIoOnClick(object sender, EventArgs eventArgs)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = PawnIoStatusService.OfficialReleasesUri.AbsoluteUri,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开下载页失败：" + ex.Message, "PawnIO", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadUnitChoices(string id, string selected)
        {
            itemUnit.Items.Clear();
            string[] values;
            if (string.Equals(id, MetricIds.MemoryUsage, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, MetricIds.GpuMemory, StringComparison.OrdinalIgnoreCase))
            {
                values = new[] { "%", "MB", "GB" };
            }
            else if (id.EndsWith("usage", StringComparison.OrdinalIgnoreCase))
            {
                values = new[] { "%" };
            }
            else if (id.EndsWith("temperature", StringComparison.OrdinalIgnoreCase))
            {
                values = new[] { "C", "°C" };
            }
            else if (id.EndsWith("frequency", StringComparison.OrdinalIgnoreCase))
            {
                values = new[] { "auto", "MHz", "G" };
            }
            else if (id.EndsWith("power", StringComparison.OrdinalIgnoreCase))
            {
                values = new[] { "W" };
            }
            else
            {
                values = new[] { "auto", "KB", "MB", "GB" };
            }

            foreach (string value in values)
            {
                itemUnit.Items.Add(new Choice(value, value == "auto" ? "自动" : value));
            }

            SelectChoice(itemUnit, selected);
        }

        private static bool IsSpeedMetric(string id)
        {
            return id.StartsWith("disk.", StringComparison.OrdinalIgnoreCase) ||
                id.StartsWith("network.", StringComparison.OrdinalIgnoreCase);
        }

        private Control CreatePageHeaderControl(string title, string description)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 10, 20, 4),
                Margin = Padding.Empty,
                BackColor = Color.White
            };
            var descriptionLabel = new Label
            {
                Text = description,
                AutoSize = false,
                Dock = DockStyle.Bottom,
                Height = 22,
                ForeColor = Color.FromArgb(105, 105, 105),
                TextAlign = ContentAlignment.MiddleLeft
            };
            var titleFont = new Font(this.Font.FontFamily, 14F, FontStyle.Bold, GraphicsUnit.Point);
            ownedFonts.Add(titleFont);
            var titleLabel = new Label
            {
                Text = title,
                AutoSize = false,
                Dock = DockStyle.Fill,
                Font = titleFont,
                ForeColor = Color.FromArgb(28, 28, 28),
                TextAlign = ContentAlignment.MiddleLeft
            };
            panel.Controls.Add(titleLabel);
            panel.Controls.Add(descriptionLabel);
            return panel;
        }

        private TableLayoutPanel CreateTable(int labelWidth)
        {
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                AutoScroll = false,
                Padding = new Padding(20, 14, 20, 20),
                ColumnCount = 2,
                RowCount = 0,
                Font = this.Font
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, labelWidth));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return table;
        }

        private void AddSection(TableLayoutPanel table, string title)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            var sectionFont = new Font(table.Font, FontStyle.Bold);
            ownedFonts.Add(sectionFont);
            var label = new Label
            {
                Text = title,
                AutoSize = false,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.BottomLeft,
                Font = sectionFont,
                ForeColor = Color.FromArgb(55, 55, 55),
                Padding = new Padding(0, 0, 0, 5),
                Margin = new Padding(3, 2, 3, 2)
            };
            table.Controls.Add(label, 0, row);
            table.SetColumnSpan(label, 2);
        }

        private void AddPageHeader(TableLayoutPanel table, string title, string description)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            Control header = CreatePageHeaderControl(title, description);
            header.Padding = new Padding(0, 4, 0, 8);
            table.Controls.Add(header, 0, row);
            table.SetColumnSpan(header, 2);
        }

        private static void AddDivider(TableLayoutPanel table)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            var divider = new Panel
            {
                Height = 1,
                Dock = DockStyle.Top,
                BackColor = Color.FromArgb(226, 226, 226),
                Margin = new Padding(3, 11, 3, 0)
            };
            table.Controls.Add(divider, 0, row);
            table.SetColumnSpan(divider, 2);
        }

        private static void AddRow(TableLayoutPanel table, string label, Control control, int rowHeight = 0)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(new RowStyle(
                rowHeight > 0 ? SizeType.Absolute : SizeType.AutoSize,
                rowHeight));
            var text = new Label
            {
                Text = label,
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill,
                AutoSize = false,
                Height = 30,
                Margin = new Padding(3, 4, 8, 4)
            };
            bool fill = control is ComboBox || control is TextBox;
            control.Anchor = fill
                ? AnchorStyles.Left | AnchorStyles.Right
                : AnchorStyles.Left;
            control.Margin = new Padding(3, 4, 3, 4);
            table.Controls.Add(text, 0, row);
            table.Controls.Add(control, 1, row);
        }

        private static FlowLayoutPanel Wrap(params Control[] controls)
        {
            var panel = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            foreach (Control control in controls)
            {
                control.Margin = new Padding(0, 4, 10, 0);
                panel.Controls.Add(control);
            }

            return panel;
        }

        private static ComboBox ChoiceInput()
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 340,
                DropDownHeight = 260,
                FlatStyle = FlatStyle.System
            };
        }

        private static NumericUpDown NumberInput(decimal minimum, decimal maximum)
        {
            return new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                Width = 112
            };
        }

        private static Button ColorButton()
        {
            var button = new Button
            {
                Text = "选择颜色",
                Width = 180,
                Height = 30,
                AutoSize = false,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            button.Click += ColorButtonOnClick;
            return button;
        }

        private static Label HintLabel(string text)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = SystemColors.GrayText,
                Margin = new Padding(0, 7, 0, 0)
            };
        }

        private static Font CreateUiFont(string familyName)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(familyName))
                {
                    return new Font(familyName, 9F, FontStyle.Regular, GraphicsUnit.Point);
                }
            }
            catch
            {
            }

            return new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        }

        private static Button DialogButton(string text, int width, bool primary)
        {
            var button = new Button
            {
                Text = text,
                Width = width,
                Height = 30,
                Margin = new Padding(6, 0, 0, 0),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                BackColor = primary ? Color.FromArgb(0, 103, 192) : Color.White,
                ForeColor = primary ? Color.White : Color.FromArgb(35, 35, 35),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Color.FromArgb(190, 190, 190);
            button.FlatAppearance.MouseOverBackColor = primary
                ? Color.FromArgb(0, 88, 164)
                : Color.FromArgb(242, 242, 242);
            return button;
        }

        private static void ColorButtonOnClick(object sender, EventArgs eventArgs)
        {
            var button = (Button)sender;
            using (var dialog = new ColorDialog
            {
                Color = button.Tag == null ? button.BackColor : ColorTranslator.FromHtml(button.Tag.ToString()),
                FullOpen = true
            })
            {
                if (dialog.ShowDialog(button.FindForm()) == DialogResult.OK)
                {
                    SetColorButton(button, ColorTranslator.ToHtml(dialog.Color));
                    MonitorPreviewControl previewControl = button.FindForm()
                        .Controls.Find(string.Empty, true)
                        .OfType<MonitorPreviewControl>()
                        .FirstOrDefault();
                    if (previewControl != null)
                    {
                        previewControl.Invalidate();
                    }
                }
            }
        }

        private static void SetColorButton(Button button, string value)
        {
            button.Tag = value;
            button.BackColor = ColorTranslator.FromHtml(value);
            button.ForeColor = button.BackColor.GetBrightness() < 0.5F ? Color.White : Color.Black;
            button.Text = value.ToUpperInvariant();
        }

        private static string ColorValue(Button button)
        {
            return button.Tag == null ? "#000000" : button.Tag.ToString();
        }

        private static decimal Clamp(NumericUpDown control, decimal value)
        {
            return Math.Max(control.Minimum, Math.Min(control.Maximum, value));
        }

        private static void SelectChoice(ComboBox box, string value)
        {
            for (int index = 0; index < box.Items.Count; index++)
            {
                Choice choice = box.Items[index] as Choice;
                if (choice != null && string.Equals(choice.Value, value, StringComparison.OrdinalIgnoreCase))
                {
                    box.SelectedIndex = index;
                    return;
                }
            }

            if (box.Items.Count > 0)
            {
                box.SelectedIndex = 0;
            }
        }

        private static string ChoiceValue(ComboBox box)
        {
            Choice choice = box.SelectedItem as Choice;
            return choice == null ? box.Text : choice.Value;
        }

        private static string FormatNullable(double? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : string.Empty;
        }

        private static bool TryParseNullable(string text, out double? value)
        {
            value = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                return true;
            }

            double parsed;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
                !double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed))
            {
                return false;
            }

            value = parsed;
            return !double.IsNaN(parsed) && !double.IsInfinity(parsed);
        }

        private static void ShowValidation(string message, Control control)
        {
            MessageBox.Show(message, "配置无效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            control.Focus();
        }

        private sealed class ItemListEntry
        {
            public ItemListEntry(MetricItemConfig item)
            {
                Item = item;
            }

            public MetricItemConfig Item { get; set; }

            public string Text
            {
                get { return FriendlyName(Item.Id); }
            }

            private static string FriendlyName(string id)
            {
                if (string.Equals(id, MetricIds.CpuUsage, StringComparison.OrdinalIgnoreCase)) return "CPU 使用率";
                if (string.Equals(id, MetricIds.GpuUsage, StringComparison.OrdinalIgnoreCase)) return "GPU 使用率";
                if (string.Equals(id, MetricIds.CpuTemperature, StringComparison.OrdinalIgnoreCase)) return "CPU 温度";
                if (string.Equals(id, MetricIds.GpuTemperature, StringComparison.OrdinalIgnoreCase)) return "GPU 温度";
                if (string.Equals(id, MetricIds.CpuFrequency, StringComparison.OrdinalIgnoreCase)) return "CPU 频率";
                if (string.Equals(id, MetricIds.GpuFrequency, StringComparison.OrdinalIgnoreCase)) return "GPU 频率";
                if (string.Equals(id, MetricIds.CpuPower, StringComparison.OrdinalIgnoreCase)) return "CPU 功率";
                if (string.Equals(id, MetricIds.GpuPower, StringComparison.OrdinalIgnoreCase)) return "GPU 功率";
                if (string.Equals(id, MetricIds.MemoryUsage, StringComparison.OrdinalIgnoreCase)) return "内存占用";
                if (string.Equals(id, MetricIds.GpuMemory, StringComparison.OrdinalIgnoreCase)) return "显存占用";
                if (string.Equals(id, MetricIds.DiskWrite, StringComparison.OrdinalIgnoreCase)) return "磁盘写入";
                if (string.Equals(id, MetricIds.DiskRead, StringComparison.OrdinalIgnoreCase)) return "磁盘读取";
                if (string.Equals(id, MetricIds.NetworkUpload, StringComparison.OrdinalIgnoreCase)) return "网络上传";
                if (string.Equals(id, MetricIds.NetworkDownload, StringComparison.OrdinalIgnoreCase)) return "网络下载";
                return id;
            }
        }

        private sealed class Choice
        {
            public Choice(string value, string text)
            {
                Value = value;
                Text = text;
            }

            public string Value { get; private set; }

            public string Text { get; private set; }

            public override string ToString()
            {
                return Text;
            }
        }
    }
}
