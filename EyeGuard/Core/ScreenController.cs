using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Threading;

namespace EyeGuard.Core
{
    public class ScreenController
    {
        private List<Window> _blackoutWindows;
        private List<TextBlock> _countdownTexts;
        private DispatcherTimer _blackoutTimer;
        private int _remainingSeconds;
        private bool _allowClose;
        
        public event EventHandler? BlackoutEnded;
        
        public bool IsBlackoutActive { get; private set; }
        public int RemainingSeconds => _remainingSeconds;
        
        public ScreenController()
        {
            _blackoutWindows = new List<Window>();
            _countdownTexts = new List<TextBlock>();
            _blackoutTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _blackoutTimer.Tick += OnBlackoutTimerTick;

            // 系统关机/注销时放行窗口关闭，不能阻塞用户关机。
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.SessionEnding += OnSessionEnding;
            }
        }
        
        public void StartBlackout()
        {
            if (IsBlackoutActive)
                return;
            
            IsBlackoutActive = true;
            _allowClose = false;
            _remainingSeconds = AppSettings.BlackoutDurationSeconds;
            
            // 为每个显示器创建黑屏窗口
            Window? primaryWindow = null;
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var window = CreateBlackoutWindow(screen);
                _blackoutWindows.Add(window);
                window.Show();
                if (screen.Primary)
                {
                    primaryWindow = window;
                }
            }

            // 让主屏窗口获得焦点，键盘操作（包括 Alt+F4）都落在黑屏窗口上。
            var activeWindow = primaryWindow ?? _blackoutWindows.FirstOrDefault();
            activeWindow?.Activate();
            activeWindow?.Focus();
            
            _blackoutTimer.Start();
        }
        
        public void EndBlackout()
        {
            if (!IsBlackoutActive)
                return;
            
            _blackoutTimer.Stop();
            
            // 关闭所有黑屏窗口（先放行 Closing 中的拦截）
            _allowClose = true;
            var windows = _blackoutWindows.ToArray();
            _blackoutWindows.Clear();
            _countdownTexts.Clear();
            foreach (var window in windows)
            {
                window.Close();
            }
            _allowClose = false;
            
            IsBlackoutActive = false;
            BlackoutEnded?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 应用主动退出前调用：放行黑屏窗口关闭，避免退出被 Closing 拦截。
        /// </summary>
        public void PrepareForShutdown()
        {
            _allowClose = true;
            _blackoutTimer.Stop();
        }
        
        private Window CreateBlackoutWindow(System.Windows.Forms.Screen screen)
        {
            var textBlock = new TextBlock
            {
                Text = $"{_remainingSeconds}",
                FontSize = 100,
                Foreground = System.Windows.Media.Brushes.White,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            };
            
            var window = new Window
            {
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = System.Windows.Media.Brushes.Black,
                Topmost = true,
                Left = screen.Bounds.Left,
                Top = screen.Bounds.Top,
                Width = screen.Bounds.Width,
                Height = screen.Bounds.Height,
                Content = textBlock
            };

            // 黑屏期间拦截关闭（Alt+F4 最终也走 Closing）。
            window.Closing += (sender, e) =>
            {
                if (!_allowClose)
                {
                    e.Cancel = true;
                }
            };

            // 吞掉 Alt+F4，避免按键触发系统关闭动作。
            window.PreviewKeyDown += (sender, e) =>
            {
                var isAltF4 =
                    (e.Key == Key.F4 || (e.Key == Key.System && e.SystemKey == Key.F4)) &&
                    (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt;
                if (isAltF4)
                {
                    e.Handled = true;
                }
            };

            // 窗口被外部关闭（如系统注销）时从列表中移除，避免残留引用。
            window.Closed += (sender, e) =>
            {
                _blackoutWindows.Remove(window);
                _countdownTexts.Remove(textBlock);
            };
            
            _countdownTexts.Add(textBlock);
            return window;
        }
        
        private void OnBlackoutTimerTick(object? sender, EventArgs e)
        {
            _remainingSeconds--;
            
            // 更新所有窗口的倒计时文本
            foreach (var textBlock in _countdownTexts)
            {
                textBlock.Text = $"{_remainingSeconds}";
            }
            
            if (_remainingSeconds <= 0)
            {
                EndBlackout();
            }
        }

        private void OnSessionEnding(object? sender, SessionEndingCancelEventArgs e)
        {
            // 系统关机/注销：放行关闭并停止倒计时。
            _allowClose = true;
            _blackoutTimer.Stop();
        }
        
        public void Dispose()
        {
            if (System.Windows.Application.Current != null)
            {
                System.Windows.Application.Current.SessionEnding -= OnSessionEnding;
            }
            _blackoutTimer?.Stop();
            EndBlackout();
        }
    }
}