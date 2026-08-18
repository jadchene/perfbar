using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PerfBar.UI
{
    internal sealed class TaskbarAttachment
    {
        public IntPtr TaskbarHandle { get; set; }

        public Screen Screen { get; set; }

        public bool UsedFallback { get; set; }
    }

    internal static class TaskbarHost
    {
        private const int GwlStyle = -16;
        private const int GwlExStyle = -20;
        private const long WsChild = 0x40000000L;
        private const long WsVisible = 0x10000000L;
        private const long WsClipSiblings = 0x04000000L;
        private const long WsPopup = unchecked((long)0x80000000L);
        private const long WsExToolWindow = 0x00000080L;
        private const long WsExLayered = 0x00080000L;
        private const long WsExNoActivate = 0x08000000L;
        private const uint LwaAlpha = 0x00000002;
        private const uint SwpNoActivate = 0x0010;
        private const uint SwpShowWindow = 0x0040;
        private const uint SwpFrameChanged = 0x0020;
        private const int SwShowNoActivate = 4;
        private const uint RdwInvalidate = 0x0001;
        private const uint RdwUpdatenow = 0x0100;
        private const uint RdwAllChildren = 0x0080;

        public static bool TryAttach(
            Form form,
            string monitorDevice,
            string align,
            int offset,
            out TaskbarAttachment attachment,
            out string error)
        {
            attachment = null;
            error = null;
            Screen requested = ResolveRequestedScreen(monitorDevice);
            bool fallback = requested == null;
            Screen target = requested ?? Screen.PrimaryScreen;
            IntPtr taskbar = FindTaskbarForScreen(target);
            if (taskbar == IntPtr.Zero && !target.Primary)
            {
                fallback = true;
                target = Screen.PrimaryScreen;
                taskbar = FindTaskbarForScreen(target);
            }

            if (taskbar == IntPtr.Zero)
            {
                error = "未找到目标显示器的任务栏。";
                return false;
            }

            NativeRect taskbarRect;
            if (!GetWindowRect(taskbar, out taskbarRect))
            {
                error = "无法读取任务栏位置。";
                return false;
            }

            int taskbarWidth = taskbarRect.Right - taskbarRect.Left;
            int taskbarHeight = taskbarRect.Bottom - taskbarRect.Top;
            if (taskbarWidth <= taskbarHeight)
            {
                error = "首版只支持水平任务栏。";
                return false;
            }

            bool useLeft = ShouldPlaceOnLeft(align, AreTaskbarIconsCentered());
            int x;
            if (useLeft)
            {
                x = taskbarRect.Left + Math.Max(0, offset);
            }
            else
            {
                int rightBoundary = FindNotificationLeft(taskbar, taskbarRect);
                x = rightBoundary - form.Width - Math.Max(0, offset);
                x = Math.Max(taskbarRect.Left, x);
            }

            form.Height = taskbarHeight - 1;
            IntPtr handle = form.Handle;
            long style = GetWindowLong(handle, GwlStyle);
            style = (style | WsChild | WsVisible | WsClipSiblings) & ~WsPopup;
            SetWindowLong(handle, GwlStyle, style);
            long extendedStyle = GetWindowLong(handle, GwlExStyle);
            SetWindowLong(
                handle,
                GwlExStyle,
                extendedStyle | WsExToolWindow | WsExLayered | WsExNoActivate);
            SetParent(handle, taskbar);
            if (GetParent(handle) != taskbar)
            {
                error = "任务栏监控区域挂载失败。";
                return false;
            }

            SetLayeredWindowAttributes(handle, 0, 255, LwaAlpha);

            bool positioned = SetWindowPos(
                handle,
                IntPtr.Zero,
                x - taskbarRect.Left,
                1,
                form.Width,
                taskbarHeight - 1,
                SwpNoActivate | SwpShowWindow | SwpFrameChanged);
            if (!positioned)
            {
                error = "任务栏监控区域定位失败。";
                return false;
            }

            ShowWindow(handle, SwShowNoActivate);
            BringWindowToTop(handle);
            RedrawWindow(
                handle,
                IntPtr.Zero,
                IntPtr.Zero,
                RdwInvalidate | RdwUpdatenow | RdwAllChildren);

            attachment = new TaskbarAttachment
            {
                TaskbarHandle = taskbar,
                Screen = target,
                UsedFallback = fallback
            };
            return true;
        }

        private static bool AreTaskbarIconsCentered()
        {
            const string explorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(explorerAdvanced, false))
                {
                    object value = key == null ? null : key.GetValue("TaskbarAl");
                    return value == null || Convert.ToInt32(value) != 0;
                }
            }
            catch
            {
                // Windows 11 defaults to centered icons. Missing/unreadable state uses that safe default.
                return true;
            }
        }

        private static bool ShouldPlaceOnLeft(string align, bool taskbarIconsCentered)
        {
            return string.Equals(align, "left", StringComparison.OrdinalIgnoreCase) &&
                   taskbarIconsCentered;
        }

        public static bool IsWindowAlive(IntPtr handle)
        {
            return handle != IntPtr.Zero && IsWindow(handle);
        }

        private static Screen ResolveRequestedScreen(string monitorDevice)
        {
            if (string.IsNullOrWhiteSpace(monitorDevice) ||
                string.Equals(monitorDevice, "primary", StringComparison.OrdinalIgnoreCase))
            {
                return Screen.PrimaryScreen;
            }

            foreach (Screen screen in Screen.AllScreens)
            {
                if (string.Equals(screen.DeviceName, monitorDevice, StringComparison.OrdinalIgnoreCase))
                {
                    return screen;
                }
            }

            return null;
        }

        private static IntPtr FindTaskbarForScreen(Screen screen)
        {
            IntPtr main = FindWindow("Shell_TrayWnd", null);
            if (WindowBelongsToScreen(main, screen))
            {
                return main;
            }

            IntPtr result = IntPtr.Zero;
            EnumWindows(delegate(IntPtr window, IntPtr parameter)
            {
                if (string.Equals(GetClassName(window), "Shell_SecondaryTrayWnd", StringComparison.Ordinal) &&
                    WindowBelongsToScreen(window, screen))
                {
                    result = window;
                    return false;
                }

                return true;
            }, IntPtr.Zero);
            return result;
        }

        private static bool WindowBelongsToScreen(IntPtr window, Screen screen)
        {
            if (window == IntPtr.Zero)
            {
                return false;
            }

            NativeRect rect;
            if (!GetWindowRect(window, out rect))
            {
                return false;
            }

            Rectangle intersection = Rectangle.Intersect(
                Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom),
                screen.Bounds);
            return intersection.Width > 0 && intersection.Height > 0;
        }

        private static int FindNotificationLeft(IntPtr taskbar, NativeRect taskbarRect)
        {
            IntPtr notification = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            NativeRect rect;
            if (notification != IntPtr.Zero && GetWindowRect(notification, out rect))
            {
                return rect.Left;
            }

            int reserve = Math.Min(220, (taskbarRect.Right - taskbarRect.Left) / 5);
            return taskbarRect.Right - reserve;
        }

        private static string GetClassName(IntPtr window)
        {
            var builder = new StringBuilder(256);
            GetClassNameNative(window, builder, builder.Capacity);
            return builder.ToString();
        }

        private static long GetWindowLong(IntPtr window, int index)
        {
            return IntPtr.Size == 8
                ? GetWindowLongPtr(window, index).ToInt64()
                : GetWindowLong32(window, index);
        }

        private static void SetWindowLong(IntPtr window, int index, long value)
        {
            if (IntPtr.Size == 8)
            {
                SetWindowLongPtr(window, index, new IntPtr(value));
            }
            else
            {
                SetWindowLong32(window, index, unchecked((int)value));
            }
        }

        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string windowName);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
        private static extern int GetClassNameNative(IntPtr window, StringBuilder className, int maxCount);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

        [DllImport("user32.dll")]
        private static extern IntPtr GetParent(IntPtr child);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetLayeredWindowAttributes(
            IntPtr window,
            uint colorKey,
            byte alpha,
            uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(IntPtr window);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RedrawWindow(
            IntPtr window,
            IntPtr updateRectangle,
            IntPtr updateRegion,
            uint flags);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong32(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
        private static extern int SetWindowLong32(IntPtr window, int index, int value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
        private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr window,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindow(IntPtr window);
    }
}
