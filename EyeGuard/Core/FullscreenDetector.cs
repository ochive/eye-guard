using System;
using System.Runtime.InteropServices;
using System.Text;

namespace EyeGuard.Core
{
    /// <summary>
    /// 判断当前前台窗口是否正在以全屏方式运行。
    /// 只检查前台普通窗口，桌面、任务栏和本程序自身窗口不算。
    /// </summary>
    public class FullscreenDetector
    {
        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const int FullscreenTolerancePixels = 2;

        private static readonly string[] ShellWindowClasses =
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd"
        };

        public bool IsForegroundFullscreen()
        {
            try
            {
                var foregroundWindow = GetForegroundWindow();
                if (foregroundWindow == IntPtr.Zero ||
                    !IsWindowVisible(foregroundWindow) ||
                    IsIconic(foregroundWindow))
                {
                    return false;
                }

                GetWindowThreadProcessId(foregroundWindow, out var processId);
                if (processId == Environment.ProcessId)
                {
                    return false;
                }

                if (IsShellWindow(foregroundWindow) || IsCloaked(foregroundWindow))
                {
                    return false;
                }

                // 独占全屏（尤其是 Direct3D 游戏）可能仍带标题样式，用系统通知状态补充判断。
                if (IsSystemBusyWithFullscreen())
                {
                    return true;
                }

                // 普通最大化窗口带有标题栏，只覆盖工作区，不应按全屏处理。
                int style = GetWindowLong(foregroundWindow, GWL_STYLE);
                if ((style & WS_CAPTION) == WS_CAPTION)
                {
                    return false;
                }

                if (!TryGetWindowBounds(foregroundWindow, out var windowBounds))
                {
                    return false;
                }

                var monitor = MonitorFromWindow(foregroundWindow, MONITOR_DEFAULTTONEAREST);
                if (monitor == IntPtr.Zero)
                {
                    return false;
                }

                var monitorInfo = new MONITORINFO
                {
                    cbSize = Marshal.SizeOf<MONITORINFO>()
                };
                if (!GetMonitorInfo(monitor, ref monitorInfo))
                {
                    return false;
                }

                var monitorBounds = monitorInfo.rcMonitor;
                return windowBounds.Left <= monitorBounds.Left + FullscreenTolerancePixels &&
                       windowBounds.Top <= monitorBounds.Top + FullscreenTolerancePixels &&
                       windowBounds.Right >= monitorBounds.Right - FullscreenTolerancePixels &&
                       windowBounds.Bottom >= monitorBounds.Bottom - FullscreenTolerancePixels;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsShellWindow(IntPtr window)
        {
            var className = new StringBuilder(256);
            if (GetClassName(window, className, className.Capacity) == 0)
            {
                return false;
            }

            string name = className.ToString();
            foreach (var shellClass in ShellWindowClasses)
            {
                if (string.Equals(name, shellClass, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsCloaked(IntPtr window)
        {
            int result = DwmGetWindowAttribute(window, DWMWA_CLOAKED, out int cloaked, sizeof(int));
            return result == 0 && cloaked != 0;
        }

        private static bool IsSystemBusyWithFullscreen()
        {
            // QUNS_BUSY = 2（全屏程序或演示设置）、QUNS_RUNNING_D3D_FULL_SCREEN = 3、QUNS_PRESENTATION_MODE = 4
            if (SHQueryUserNotificationState(out int state) != 0)
            {
                return false;
            }

            return state is 2 or 3 or 4;
        }

        private static bool TryGetWindowBounds(IntPtr window, out RECT bounds)
        {
            // 优先取 DWM 扩展边框，避免无边框全屏窗口被不可见缩放边框撑大。
            int result = DwmGetWindowAttribute(
                window,
                DWMWA_EXTENDED_FRAME_BOUNDS,
                out bounds,
                Marshal.SizeOf<RECT>());
            if (result == 0)
            {
                return true;
            }

            return GetWindowRect(window, out bounds);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder className, int maxCount);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(
            IntPtr hwnd,
            int dwAttribute,
            out RECT pvAttribute,
            int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(
            IntPtr hwnd,
            int dwAttribute,
            out int pvAttribute,
            int cbAttribute);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }
    }
}
