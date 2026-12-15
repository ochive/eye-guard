using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;

namespace EyeGuard
{
    public partial class WarningWindow : Window
    {
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        public event EventHandler? ImmediateRestRequested;
        public event EventHandler<int>? DelayRestRequested;

        public WarningWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 由 TimerManager 的剩余时间驱动刷新，窗口自身不再维护独立倒计时。
        /// </summary>
        public void UpdateCountdown(int remainingSeconds)
        {
            CountdownText.Text = $"离休息还剩余时间: {remainingSeconds} 秒";
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            // 只关闭本次提醒窗口，倒计时继续，到点仍会正常进入休息。
            Close();
        }

        private void ImmediateRestButton_Click(object sender, RoutedEventArgs e)
        {
            ImmediateRestRequested?.Invoke(this, EventArgs.Empty);
        }

        private void DelayButton_Click(object sender, RoutedEventArgs e)
        {
            if (DelayButton.ContextMenu == null)
            {
                return;
            }

            DelayButton.ContextMenu.PlacementTarget = DelayButton;
            DelayButton.ContextMenu.Placement = PlacementMode.Bottom;
            DelayButton.ContextMenu.IsOpen = true;
        }

        private void Delay3MinutesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            DelayRestRequested?.Invoke(this, 3);
            Close();
        }

        private void Delay5MinutesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            DelayRestRequested?.Invoke(this, 5);
            Close();
        }

        private void Delay8MinutesMenuItem_Click(object sender, RoutedEventArgs e)
        {
            DelayRestRequested?.Invoke(this, 8);
            Close();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            CenterOnActiveScreen();
        }

        private void Window_DpiChanged(object sender, System.Windows.DpiChangedEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(CenterOnActiveScreen));
        }

        /// <summary>
        /// 在鼠标所在显示器的可用区域内居中显示。
        /// </summary>
        private void CenterOnActiveScreen()
        {
            try
            {
                var screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                var workingArea = screen.WorkingArea;
                var handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero || !GetWindowRect(handle, out var rect))
                {
                    return;
                }

                var width = rect.Right - rect.Left;
                var height = rect.Bottom - rect.Top;
                var left = workingArea.Left + (workingArea.Width - width) / 2;
                var top = workingArea.Top + (workingArea.Height - height) / 2;
                SetWindowPos(handle, IntPtr.Zero, left, top, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
            }
            catch
            {
                // 定位失败时保持 WPF 默认位置，不影响提醒功能。
            }
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}
