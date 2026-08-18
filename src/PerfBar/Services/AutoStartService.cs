using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Xml.Linq;
using PerfBar.Infrastructure;

namespace PerfBar.Services
{
    internal sealed class AutoStartStatus
    {
        public bool Exists { get; set; }

        public bool Enabled { get; set; }

        public bool MatchesCurrentExecutable { get; set; }

        public string Command { get; set; }

        public string WorkingDirectory { get; set; }

        public string Error { get; set; }
    }

    internal sealed class AutoStartService
    {
        private readonly AppLogger logger;
        private readonly string executablePath;
        private readonly string workingDirectory;
        private readonly string taskName;

        public AutoStartService(AppLogger logger)
            : this(logger, Process.GetCurrentProcess().MainModule.FileName)
        {
        }

        internal AutoStartService(AppLogger logger, string currentExecutablePath)
        {
            this.logger = logger;
            executablePath = Path.GetFullPath(currentExecutablePath);
            workingDirectory = Path.GetDirectoryName(executablePath);
            SecurityIdentifier sid = WindowsIdentity.GetCurrent().User;
            taskName = "PerfBar_AutoStart_" +
                (sid == null ? Environment.UserName : sid.Value);
        }

        public AutoStartStatus Query()
        {
            ProcessResult result = RunSchtasks("/Query /TN " + Quote(taskName) + " /XML");
            if (result.ExitCode != 0)
            {
                return new AutoStartStatus
                {
                    Exists = false,
                    Error = result.Error
                };
            }

            try
            {
                XDocument document = XDocument.Parse(result.Output);
                XNamespace ns = document.Root.Name.Namespace;
                XElement exec = document.Descendants(ns + "Exec").FirstOrDefault();
                string command = Value(exec, ns + "Command");
                string arguments = Value(exec, ns + "Arguments");
                string directory = Value(exec, ns + "WorkingDirectory");
                XElement settings = document.Root.Element(ns + "Settings");
                string enabledText = Value(settings, ns + "Enabled");
                bool enabled = !string.Equals(enabledText, "false", StringComparison.OrdinalIgnoreCase);
                bool matches = PathEquals(command, executablePath) &&
                    string.Equals(arguments, "--autostart", StringComparison.OrdinalIgnoreCase) &&
                    PathEquals(directory, workingDirectory);
                return new AutoStartStatus
                {
                    Exists = true,
                    Enabled = enabled,
                    MatchesCurrentExecutable = matches,
                    Command = command,
                    WorkingDirectory = directory
                };
            }
            catch (Exception ex)
            {
                logger.Warn("计划任务 XML 解析失败。", ex);
                return new AutoStartStatus
                {
                    Exists = true,
                    Error = ex.Message
                };
            }
        }

        public bool TrySetEnabled(bool enabled, out string error)
        {
            if (!enabled)
            {
                AutoStartStatus current = Query();
                if (!current.Exists)
                {
                    error = null;
                    return true;
                }

                ProcessResult deleted = RunSchtasks("/Delete /TN " + Quote(taskName) + " /F");
                if (deleted.ExitCode == 0 && !Query().Exists)
                {
                    error = null;
                    return true;
                }

                error = NonEmpty(deleted.Error, "删除开机自启计划任务失败。");
                logger.Warn(error, null);
                return false;
            }

            if (!IsSupportedLocation(out error))
            {
                return false;
            }

            string temporaryFile = Path.Combine(
                Path.GetTempPath(),
                "PerfBar-autostart-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                CreateTaskDocument().Save(temporaryFile, SaveOptions.DisableFormatting);
                ProcessResult created = RunSchtasks(
                    "/Create /TN " + Quote(taskName) + " /XML " + Quote(temporaryFile) + " /F");
                if (created.ExitCode != 0)
                {
                    error = NonEmpty(created.Error, "创建开机自启计划任务失败。");
                    logger.Warn(error, null);
                    return false;
                }

                AutoStartStatus verified = Query();
                if (!verified.Exists || !verified.Enabled || !verified.MatchesCurrentExecutable)
                {
                    error = "计划任务已创建，但命令、参数或工作目录核验失败。";
                    logger.Warn(error, null);
                    return false;
                }

                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                logger.Warn("创建开机自启计划任务失败。", ex);
                return false;
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryFile))
                    {
                        File.Delete(temporaryFile);
                    }
                }
                catch
                {
                }
            }
        }

        private XDocument CreateTaskDocument()
        {
            XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
            string userId = WindowsIdentity.GetCurrent().User == null
                ? WindowsIdentity.GetCurrent().Name
                : WindowsIdentity.GetCurrent().User.Value;
            return new XDocument(
                new XDeclaration("1.0", "UTF-16", null),
                new XElement(ns + "Task",
                    new XAttribute("version", "1.4"),
                    new XElement(ns + "RegistrationInfo",
                        new XElement(ns + "Description", "Start PerfBar after the current user logs on.")),
                    new XElement(ns + "Triggers",
                        new XElement(ns + "LogonTrigger",
                            new XElement(ns + "Enabled", "true"),
                            new XElement(ns + "Delay", "PT5S"),
                            new XElement(ns + "UserId", userId))),
                    new XElement(ns + "Principals",
                        new XElement(ns + "Principal",
                            new XAttribute("id", "Author"),
                            new XElement(ns + "UserId", userId),
                            new XElement(ns + "LogonType", "InteractiveToken"),
                            new XElement(ns + "RunLevel", "HighestAvailable"))),
                    new XElement(ns + "Settings",
                        new XElement(ns + "MultipleInstancesPolicy", "IgnoreNew"),
                        new XElement(ns + "DisallowStartIfOnBatteries", "false"),
                        new XElement(ns + "StopIfGoingOnBatteries", "false"),
                        new XElement(ns + "AllowHardTerminate", "true"),
                        new XElement(ns + "StartWhenAvailable", "true"),
                        new XElement(ns + "RunOnlyIfNetworkAvailable", "false"),
                        new XElement(ns + "IdleSettings",
                            new XElement(ns + "StopOnIdleEnd", "false"),
                            new XElement(ns + "RestartOnIdle", "false")),
                        new XElement(ns + "AllowStartOnDemand", "true"),
                        new XElement(ns + "Enabled", "true"),
                        new XElement(ns + "Hidden", "false"),
                        new XElement(ns + "RunOnlyIfIdle", "false"),
                        new XElement(ns + "WakeToRun", "false"),
                        new XElement(ns + "ExecutionTimeLimit", "PT0S"),
                        new XElement(ns + "Priority", "7")),
                    new XElement(ns + "Actions",
                        new XAttribute("Context", "Author"),
                        new XElement(ns + "Exec",
                            new XElement(ns + "Command", executablePath),
                            new XElement(ns + "Arguments", "--autostart"),
                            new XElement(ns + "WorkingDirectory", workingDirectory)))));
        }

        private bool IsSupportedLocation(out string error)
        {
            if (new Uri(executablePath).IsUnc)
            {
                error = "网络路径不能启用开机自启，请先移动到本地固定目录。";
                return false;
            }

            string temporary = Path.GetFullPath(Path.GetTempPath());
            if (executablePath.StartsWith(temporary, StringComparison.OrdinalIgnoreCase))
            {
                error = "临时目录不能启用开机自启，请先移动到本地固定目录。";
                return false;
            }

            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(executablePath));
                if (drive.DriveType != DriveType.Fixed)
                {
                    error = "只有本地固定磁盘路径可以启用开机自启。";
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = "无法确认程序所在磁盘：" + ex.Message;
                return false;
            }

            error = null;
            return true;
        }

        private static ProcessResult RunSchtasks(string arguments)
        {
            try
            {
                var info = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "schtasks.exe"),
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process process = Process.Start(info))
                {
                    Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> errorTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(15000))
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }

                        process.WaitForExit();
                    }

                    return new ProcessResult
                    {
                        ExitCode = process.ExitCode,
                        Output = SafeRead(outputTask),
                        Error = SafeRead(errorTask)
                    };
                }
            }
            catch (Exception ex)
            {
                return new ProcessResult { ExitCode = -1, Error = ex.Message };
            }
        }

        private static string Value(XElement parent, XName name)
        {
            XElement element = parent == null ? null : parent.Element(name);
            return element == null ? string.Empty : element.Value.Trim();
        }

        private static bool PathEquals(string first, string second)
        {
            try
            {
                return string.Equals(
                    Path.GetFullPath(first.Trim('"')),
                    Path.GetFullPath(second.Trim('"')),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private static string NonEmpty(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string SafeRead(Task<string> task)
        {
            try
            {
                return task.Result;
            }
            catch
            {
                return string.Empty;
            }
        }

        private sealed class ProcessResult
        {
            public int ExitCode { get; set; }

            public string Output { get; set; }

            public string Error { get; set; }
        }
    }
}
