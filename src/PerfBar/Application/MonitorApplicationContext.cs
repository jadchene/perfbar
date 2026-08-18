using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using PerfBar.Configuration;
using PerfBar.Infrastructure;
using PerfBar.Monitoring;
using PerfBar.Services;
using PerfBar.UI;

namespace PerfBar.Application
{
    internal sealed class MonitorApplicationContext : ApplicationContext
    {
        private readonly AppLogger logger;
        private readonly HardwareSampler sampler;
        private readonly TaskbarForm taskbarForm;
        private readonly NetworkProvider networkProvider;
        private readonly PawnIoStatusService pawnIoStatusService;
        private readonly AutoStartService autoStartService;
        private readonly Timer startupCleanupTimer;
        private SettingsForm settingsForm;
        private bool exiting;

        public MonitorApplicationContext(
            AppConfig config,
            ConfigService configService,
            AppLogger logger,
            bool dataWritable,
            bool isAutoStart)
        {
            CurrentConfig = config;
            ConfigService = configService;
            this.logger = logger;
            pawnIoStatusService = new PawnIoStatusService();
            autoStartService = new AutoStartService(logger);
            taskbarForm = new TaskbarForm(config, logger);
            taskbarForm.SettingsRequested += TaskbarFormOnSettingsRequested;
            taskbarForm.RestartRequested += TaskbarFormOnRestartRequested;
            taskbarForm.ExitRequested += TaskbarFormOnExitRequested;
            taskbarForm.MonitorDoubleClicked += TaskbarFormOnMonitorDoubleClicked;
            taskbarForm.InitializeHost();

            networkProvider = new NetworkProvider(config.General.NetworkAdapter);
            sampler = new HardwareSampler(
                new List<IMetricProvider>
                {
                    new CpuUsageFallbackProvider(),
                    new LibreHardwareProvider(logger),
                    new MemoryProvider(),
                    new DiskProvider(config.General.DiskInstance),
                    networkProvider
                },
                logger);
            sampler.SnapshotUpdated += SamplerOnSnapshotUpdated;
            sampler.Start(config.General.RefreshMs);
            startupCleanupTimer = new Timer { Interval = 10000 };
            startupCleanupTimer.Tick += delegate
            {
                startupCleanupTimer.Stop();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true);
            };
            startupCleanupTimer.Start();
            logger.Info("PerfBar 已启动。");
            taskbarForm.BeginInvoke(new Action(delegate
            {
                if (!dataWritable)
                {
                    MessageBox.Show(
                        "数据目录不可写。本次将使用默认配置和内存日志，请把软件移动到可写目录。",
                        "PerfBar",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }

                CheckAutoStartPath(isAutoStart);
            }));
        }

        public AppConfig CurrentConfig { get; private set; }

        public ConfigService ConfigService { get; private set; }

        protected override void ExitThreadCore()
        {
            if (exiting)
            {
                return;
            }

            exiting = true;
            startupCleanupTimer.Stop();
            startupCleanupTimer.Dispose();
            sampler.SnapshotUpdated -= SamplerOnSnapshotUpdated;
            sampler.Dispose();
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                SettingsForm form = settingsForm;
                settingsForm = null;
                form.Close();
                form.Dispose();
            }

            taskbarForm.CloseForExit();
            taskbarForm.Dispose();
            logger.Info("PerfBar 已退出。");
            base.ExitThreadCore();
        }

        private void SamplerOnSnapshotUpdated(object sender, EventArgs eventArgs)
        {
            taskbarForm.UpdateSnapshot(sampler.CurrentSnapshot);
        }

        private void TaskbarFormOnSettingsRequested(object sender, EventArgs eventArgs)
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                if (settingsForm.WindowState == FormWindowState.Minimized)
                {
                    settingsForm.WindowState = FormWindowState.Normal;
                }

                settingsForm.Show();
                settingsForm.Activate();
                return;
            }

            settingsForm = new SettingsForm(
                CurrentConfig,
                ConfigService,
                autoStartService,
                pawnIoStatusService,
                delegate { return sampler.CurrentSnapshot; },
                delegate { return networkProvider.GetAdapters(); },
                ApplyConfig);
            settingsForm.FormClosed += delegate(object closedSender, FormClosedEventArgs closedEventArgs)
            {
                var closedForm = closedSender as SettingsForm;
                if (closedForm != null)
                {
                    closedForm.Dispose();
                }

                if (ReferenceEquals(settingsForm, closedSender))
                {
                    settingsForm = null;
                }
            };
            settingsForm.Show();
            settingsForm.Activate();
        }

        private void TaskbarFormOnRestartRequested(object sender, EventArgs eventArgs)
        {
            string error;
            if (RestartCoordinator.TryStartReplacement(out error))
            {
                ExitThread();
                return;
            }

            MessageBox.Show(
                "重启软件失败：" + error,
                "PerfBar",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }

        private void TaskbarFormOnExitRequested(object sender, EventArgs eventArgs)
        {
            ExitThread();
        }

        private void TaskbarFormOnMonitorDoubleClicked(object sender, EventArgs eventArgs)
        {
            if (string.Equals(CurrentConfig.General.DoubleClickAction, "none", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (string.Equals(CurrentConfig.General.DoubleClickAction, "settings", StringComparison.OrdinalIgnoreCase))
            {
                TaskbarFormOnSettingsRequested(sender, eventArgs);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "taskmgr.exe",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                logger.Warn("打开任务管理器失败。", ex);
            }
        }

        private void ApplyConfig(AppConfig config)
        {
            CurrentConfig = config;
            taskbarForm.ApplyConfig(config);
            sampler.ChangeInterval(config.General.RefreshMs);
            networkProvider.ChangeAdapter(config.General.NetworkAdapter);
        }

        private void CheckAutoStartPath(bool isAutoStart)
        {
            if (isAutoStart || !CurrentConfig.General.AutoStart)
            {
                return;
            }

            AutoStartStatus status = autoStartService.Query();
            if (!status.Exists || status.MatchesCurrentExecutable)
            {
                return;
            }

            if (MessageBox.Show(
                "检测到软件目录已经变化，是否把开机自启更新到当前目录？",
                "自启路径已变化",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            string error;
            if (!autoStartService.TrySetEnabled(true, out error))
            {
                MessageBox.Show(
                    "修复开机自启失败：" + error,
                    "PerfBar",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
