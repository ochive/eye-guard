using System;
using System.Runtime.InteropServices;

namespace EyeGuard.Core
{
    /// <summary>
    /// 通过系统最后输入时间判断用户是否离开电脑。
    /// </summary>
    public class IdleDetector
    {
        public bool IsIdle(int thresholdSeconds)
        {
            try
            {
                var info = new LASTINPUTINFO
                {
                    cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()
                };
                if (!GetLastInputInfo(ref info))
                {
                    return false;
                }

                var elapsedMilliseconds = unchecked((uint)GetTickCount() - info.dwTime);
                return elapsedMilliseconds >= (uint)Math.Max(1, thresholdSeconds) * 1000;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        [DllImport("kernel32.dll")]
        private static extern uint GetTickCount();

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }
    }
}
