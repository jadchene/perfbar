using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using PerfBar.Application;
using PerfBar.Configuration;
using PerfBar.Infrastructure;

namespace PerfBar
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            RestartCoordinator.WaitForParentIfRequested(args);
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

            if (!WindowsVersionService.IsWindows11OrLater())
            {
                MessageBox.Show(
                    "PerfBar 仅支持 Windows 11。",
                    "PerfBar",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            using (SingleInstanceGuard instance = SingleInstanceGuard.TryAcquire())
            {
                if (!instance.IsOwner)
                {
                    return;
                }

                var paths = new AppPaths();
                Exception directoryError;
                bool dataWritable = paths.TryEnsureDataDirectories(out directoryError);
                using (var logger = new AppLogger(paths, dataWritable))
                {
                    if (directoryError != null)
                    {
                        logger.Warn("数据目录不可写，本次会话使用内置默认配置和内存日志。", directoryError);
                    }

                    ConfigureUnhandledExceptionLogging(logger);
                    var configService = new ConfigService(paths, logger, dataWritable);
                    AppConfig config = configService.Load();

                    bool isAutoStart = args.Any(argument =>
                        string.Equals(argument, "--autostart", StringComparison.OrdinalIgnoreCase));
                    using (var context = new MonitorApplicationContext(
                        config,
                        configService,
                        logger,
                        dataWritable,
                        isAutoStart))
                    {
                        System.Windows.Forms.Application.Run(context);
                    }
                }
            }
        }

        private static void ConfigureUnhandledExceptionLogging(AppLogger logger)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            System.Windows.Forms.Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs eventArgs)
            {
                logger.Error("UI 线程发生未处理异常。", eventArgs.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs eventArgs)
            {
                logger.Error("后台线程发生未处理异常。", eventArgs.ExceptionObject as Exception);
            };
        }
    }
}
