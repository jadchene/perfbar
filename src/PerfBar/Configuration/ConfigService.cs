using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using PerfBar.Infrastructure;

namespace PerfBar.Configuration
{
    internal sealed class ConfigService
    {
        private readonly AppPaths paths;
        private readonly AppLogger logger;
        private readonly bool dataWritable;
        private readonly DataContractJsonSerializer serializer =
            new DataContractJsonSerializer(typeof(AppConfig), new DataContractJsonSerializerSettings
            {
                UseSimpleDictionaryFormat = true
            });

        public ConfigService(AppPaths paths, AppLogger logger, bool dataWritable)
        {
            this.paths = paths;
            this.logger = logger;
            this.dataWritable = dataWritable;
        }

        public AppConfig Load()
        {
            if (!File.Exists(paths.SettingsFile))
            {
                var initial = ConfigDefaults.Create();
                if (dataWritable)
                {
                    string ignoredError;
                    TrySave(initial, out ignoredError);
                }

                return initial;
            }

            try
            {
                var loaded = Deserialize(paths.SettingsFile);
                if (loaded.SchemaVersion > ConfigDefaults.CurrentSchemaVersion)
                {
                    throw new InvalidDataException(
                        "配置版本 " + loaded.SchemaVersion + " 高于程序支持的版本 " +
                        ConfigDefaults.CurrentSchemaVersion + "，原文件不会被覆盖。");
                }

                string validationError;
                AppConfig normalized = Normalize(loaded);
                if (!TryValidate(normalized, out validationError))
                {
                    throw new InvalidDataException(validationError);
                }

                return normalized;
            }
            catch (Exception ex)
            {
                logger.Warn("配置读取失败，本次使用默认配置。", ex);
                var fallback = ConfigDefaults.Create();
                if (dataWritable && !IsUnsupportedNewerSchema(ex))
                {
                    string ignoredError;
                    TrySave(fallback, out ignoredError);
                }

                return fallback;
            }
        }

        public bool TrySave(AppConfig config, out string error)
        {
            if (!dataWritable)
            {
                error = "数据目录不可写。";
                return false;
            }

            AppConfig normalized = Normalize(config);
            if (!TryValidate(normalized, out error))
            {
                return false;
            }

            try
            {
                Serialize(paths.SettingsTempFile, normalized);
                AppConfig verify = Deserialize(paths.SettingsTempFile);
                string verifyError;
                if (!TryValidate(verify, out verifyError))
                {
                    throw new InvalidDataException("临时配置校验失败：" + verifyError);
                }

                if (File.Exists(paths.SettingsFile))
                {
                    try
                    {
                        File.Replace(
                            paths.SettingsTempFile,
                            paths.SettingsFile,
                            paths.SettingsBackupFile,
                            true);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        ReplaceWithFallback();
                    }
                    catch (IOException)
                    {
                        ReplaceWithFallback();
                    }
                }
                else
                {
                    File.Move(paths.SettingsTempFile, paths.SettingsFile);
                    File.Copy(paths.SettingsFile, paths.SettingsBackupFile, true);
                }

                error = null;
                return true;
            }
            catch (Exception ex)
            {
                TryDeleteTempFile();
                logger.Error("配置保存失败。", ex);
                error = ex.Message;
                return false;
            }
        }

        public AppConfig Clone(AppConfig config)
        {
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, config);
                stream.Position = 0;
                return (AppConfig)serializer.ReadObject(stream);
            }
        }

        public bool TryValidate(AppConfig config, out string error)
        {
            if (config == null || config.General == null || config.Layout == null || config.Items == null)
            {
                error = "配置结构不完整。";
                return false;
            }

            if (config.SchemaVersion != ConfigDefaults.CurrentSchemaVersion)
            {
                error = "不支持的配置版本。";
                return false;
            }

            if (config.General.RefreshMs < 500 || config.General.RefreshMs > 60000)
            {
                error = "刷新间隔必须在 500 到 60000 毫秒之间。";
                return false;
            }

            if (!InSet(config.General.DoubleClickAction, "taskManager", "settings", "none"))
            {
                error = "双击动作无效。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(config.General.UiFontFamily) ||
                config.General.UiFontFamily.Length > 128)
            {
                error = "界面字体无效。";
                return false;
            }

            if (!InSet(config.Layout.Align, "left", "right"))
            {
                error = "任务栏对齐方式无效。";
                return false;
            }

            if (!IsColor(config.Layout.BackgroundColor))
            {
                error = "整体背景颜色无效。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(config.Layout.FontFamily) ||
                config.Layout.FontFamily.Length > 128 ||
                config.Layout.FontSize < 6 ||
                config.Layout.FontSize > 18)
            {
                error = "任务栏字体无效。";
                return false;
            }

            if (config.Layout.PaddingX < 0 || config.Layout.PaddingX > 80 ||
                config.Layout.RowGap < 0 || config.Layout.RowGap > 40 ||
                config.Layout.ColumnGap < 0 || config.Layout.ColumnGap > 80 ||
                config.Layout.ColumnReserve < 0 || config.Layout.ColumnReserve > 80 ||
                config.Layout.Offset < -2000 || config.Layout.Offset > 2000)
            {
                error = "整体样式的间距或偏移超出允许范围。";
                return false;
            }

            var expectedIds = new HashSet<string>(
                ConfigDefaults.Create().Items.Select(item => item.Id),
                StringComparer.OrdinalIgnoreCase);
            var actualIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MetricItemConfig item in config.Items)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) ||
                    !expectedIds.Contains(item.Id) || !actualIds.Add(item.Id))
                {
                    error = "监测项标识无效或重复。";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(item.DisplayName) || item.DisplayName.Length > 12)
                {
                    error = item.Id + " 的显示名称必须为 1 到 12 个字符。";
                    return false;
                }

                if (!IsColor(item.LabelColor) || !IsColor(item.NormalColor) ||
                    !IsColor(item.WarningColor) || !IsColor(item.DangerColor))
                {
                    error = item.Id + " 包含无效颜色。";
                    return false;
                }

                if (item.Decimals < 0 || item.Decimals > 2 ||
                    item.SpacingBefore < 0 || item.SpacingBefore > 40 ||
                    item.SpacingAfter < 0 || item.SpacingAfter > 40 ||
                    item.Width < 0 || item.Width > 200)
                {
                    error = item.Id + " 的小数位、间距或宽度超出允许范围。";
                    return false;
                }

                if (item.WarningValue.HasValue && item.DangerValue.HasValue &&
                    item.DangerValue.Value < item.WarningValue.Value)
                {
                    error = item.Id + " 的危险值不能小于警告值。";
                    return false;
                }

                if (!IsAllowedUnit(item.Id, item.Unit))
                {
                    error = item.Id + " 的单位无效。";
                    return false;
                }

                if (!IsAllowedValueUnit(item.WarningValueUnit) ||
                    !IsAllowedValueUnit(item.DangerValueUnit))
                {
                    error = item.Id + " 的警告值或危险值单位无效。";
                    return false;
                }
            }

            if (actualIds.Count != expectedIds.Count)
            {
                error = "监测项数量不完整。";
                return false;
            }

            error = null;
            return true;
        }

        private AppConfig Normalize(AppConfig config)
        {
            AppConfig defaults = ConfigDefaults.Create();
            if (config == null)
            {
                return defaults;
            }

            config.SchemaVersion = config.SchemaVersion == 0
                ? ConfigDefaults.CurrentSchemaVersion
                : config.SchemaVersion;
            config.General = config.General ?? defaults.General;
            config.Layout = config.Layout ?? defaults.Layout;
            config.General.MonitorDevice = DefaultString(config.General.MonitorDevice, "primary");
            config.General.DoubleClickAction = DefaultString(config.General.DoubleClickAction, "taskManager");
            config.General.NetworkAdapter = DefaultString(config.General.NetworkAdapter, "auto");
            config.General.DiskInstance = DefaultString(config.General.DiskInstance, "_Total");
            config.General.UiFontFamily = DefaultString(
                config.General.UiFontFamily,
                "Microsoft YaHei UI");
            config.Layout.Align = DefaultString(config.Layout.Align, "left");
            config.Layout.BackgroundColor = DefaultString(config.Layout.BackgroundColor, "#1C1C1C");
            config.Layout.FontFamily = DefaultString(
                config.Layout.FontFamily,
                defaults.Layout.FontFamily);
            config.Layout.FontSize = config.Layout.FontSize <= 0
                ? defaults.Layout.FontSize
                : config.Layout.FontSize;
            var configured = (config.Items ?? new List<MetricItemConfig>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
            var merged = new List<MetricItemConfig>();
            foreach (MetricItemConfig defaultItem in defaults.Items)
            {
                MetricItemConfig item;
                if (!configured.TryGetValue(defaultItem.Id, out item))
                {
                    merged.Add(defaultItem);
                    continue;
                }

                item.DisplayName = DefaultString(item.DisplayName, defaultItem.DisplayName);
                item.LabelColor = DefaultString(item.LabelColor, defaultItem.LabelColor);
                item.NormalColor = DefaultString(item.NormalColor, defaultItem.NormalColor);
                item.WarningColor = DefaultString(item.WarningColor, defaultItem.WarningColor);
                item.DangerColor = DefaultString(item.DangerColor, defaultItem.DangerColor);
                item.Unit = DefaultString(item.Unit, defaultItem.Unit);
                item.WarningValueUnit = DefaultString(item.WarningValueUnit, "MB");
                item.DangerValueUnit = DefaultString(item.DangerValueUnit, "MB");
                merged.Add(item);
            }

            config.Items = merged;
            return config;
        }

        private void ReplaceWithFallback()
        {
            File.Copy(paths.SettingsFile, paths.SettingsBackupFile, true);
            File.Delete(paths.SettingsFile);
            File.Move(paths.SettingsTempFile, paths.SettingsFile);
        }

        private AppConfig Deserialize(string fileName)
        {
            using (var stream = File.OpenRead(fileName))
            {
                return (AppConfig)serializer.ReadObject(stream);
            }
        }

        private void Serialize(string fileName, AppConfig config)
        {
            using (var memory = new MemoryStream())
            {
                serializer.WriteObject(memory, config);
                string json = Encoding.UTF8.GetString(memory.ToArray());
                File.WriteAllText(fileName, json, new UTF8Encoding(false));
            }
        }

        private void TryDeleteTempFile()
        {
            try
            {
                if (File.Exists(paths.SettingsTempFile))
                {
                    File.Delete(paths.SettingsTempFile);
                }
            }
            catch
            {
            }
        }

        private static bool IsUnsupportedNewerSchema(Exception exception)
        {
            return exception is InvalidDataException &&
                exception.Message.IndexOf("高于程序支持", StringComparison.Ordinal) >= 0;
        }

        private static bool InSet(string value, params string[] values)
        {
            return values.Any(candidate => string.Equals(candidate, value, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsColor(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 7 || value[0] != '#')
            {
                return false;
            }

            try
            {
                Color color = ColorTranslator.FromHtml(value);
                return color.A == byte.MaxValue;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsAllowedUnit(string id, string unit)
        {
            if (string.Equals(id, "memory.usage", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(id, "gpu.memory", StringComparison.OrdinalIgnoreCase))
            {
                return InSet(unit, "%", "MB", "GB");
            }

            if (id.EndsWith("usage", StringComparison.OrdinalIgnoreCase))
            {
                return InSet(unit, "%");
            }

            if (id.EndsWith("temperature", StringComparison.OrdinalIgnoreCase))
            {
                return InSet(unit, "C", "°C");
            }

            if (id.EndsWith("frequency", StringComparison.OrdinalIgnoreCase))
            {
                return InSet(unit, "auto", "MHz", "G");
            }

            if (id.EndsWith("power", StringComparison.OrdinalIgnoreCase))
            {
                return InSet(unit, "W");
            }

            return InSet(unit, "auto", "KB", "MB", "GB");
        }

        private static bool IsAllowedValueUnit(string unit)
        {
            return string.IsNullOrWhiteSpace(unit) || InSet(unit, "KB", "MB", "GB");
        }

        private static string DefaultString(string value, string defaultValue)
        {
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }
    }
}
