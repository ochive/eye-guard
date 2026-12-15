using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using EyeGuard.Core;
using EyeGuard.Core.AutoStart;
using EyeGuard.UI;

namespace EyeGuard
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private TimerManager _timerManager = null!;
        private ScreenController _screenController = null!;
        private FullscreenDetector _fullscreenDetector = null!;
        private VoiceReminderPlayer _voiceReminderPlayer = null!;
        private TrayIcon _trayIcon = null!;
        private IAutoStartProvider _autoStartProvider = null!;
        
        public MainWindow()
        {
            InitializeComponent();
            InitializeComponents();
            InitializeEventHandlers();
            AutoStartTimer();
            InitializeAutoStart();
            
            // 默认隐藏主窗口，仅在托盘运行
            this.Visibility = Visibility.Hidden;
            this.ShowInTaskbar = false;
        }
        
        private void InitializeComponents()
        {
            _timerManager = new TimerManager();
            _screenController = new ScreenController();
            _fullscreenDetector = new FullscreenDetector();
            _voiceReminderPlayer = new VoiceReminderPlayer();
            _trayIcon = new TrayIcon();
            _autoStartProvider = AutoStartProviderFactory.Create();
        }
        
        private void InitializeEventHandlers()
        {
            // 按钮点击事件
            PauseButton.Click += (sender, e) =>
            {
                if (_timerManager.IsRunning)
                {
                    _timerManager.Pause();
                    ShowMessage("已暂停计时");
                }
                else
                {
                    _timerManager.Start();
                    ShowMessage("已继续计时");
                }
            };
            
            // 定时器事件
            _timerManager.TimerElapsed += (sender, e) =>
            {
                // 在UI线程中决定黑屏还是全屏语音提醒
                Dispatcher.Invoke(HandleTimerElapsed);
            };
            _timerManager.TimeUpdated += (sender, e) =>
            {
                // 在UI线程中更新UI
                Dispatcher.Invoke(() => UpdateUI());
            };
            _timerManager.StateChanged += (sender, e) =>
            {
                // 暂停/继续后立即刷新按钮和托盘状态，不等下一次计时更新
                Dispatcher.Invoke(() => UpdateUI());
            };
            _timerManager.TimeWarning += (sender, e) =>
            {
                // 在UI线程中显示警告窗口
                Dispatcher.Invoke(() => ShowWarningWindow());
            };
            
            // 黑屏结束事件
            _screenController.BlackoutEnded += (sender, e) =>
            {
                _timerManager.Start();
            };
            
            // 托盘图标事件
            _trayIcon.ShowMainWindow += (sender, e) => ShowWindow();
            _trayIcon.ExitApplication += (sender, e) => ShowExitConfirmationWindow();
            _trayIcon.AutoStartToggleRequested += async (sender, enabled) => await ToggleAutoStartAsync(enabled);
            _trayIcon.PauseTimer += (sender, e) =>
            {
                _timerManager.AddTime(1); // 推迟1分钟
                ShowMessage("已经将休息时间推迟1分钟");
            };
            _trayIcon.ImmediateRest += (sender, e) =>
            {
                // 立即触发黑屏
                _screenController.StartBlackout();
                // 重置计时器
                _timerManager.Reset();
            };
        }
        
        private void AutoStartTimer()
        {
            _timerManager.Start();
        }

        private async void InitializeAutoStart()
        {
            try
            {
                await _autoStartProvider.RefreshAsync();
                _trayIcon.SetAutoStartState(_autoStartProvider.IsEnabled);
            }
            catch
            {
                _trayIcon.SetAutoStartState(false);
            }
        }

        private async Task ToggleAutoStartAsync(bool enabled)
        {
            var result = await _autoStartProvider.SetEnabledAsync(enabled);

            if (result == AutoStartResult.Success)
            {
                _trayIcon.SetAutoStartState(_autoStartProvider.IsEnabled);
                ShowMessage(enabled ? "已设置为开机启动" : "已取消开机启动");
                return;
            }

            // 失败时回滚勾选状态，避免界面与真实状态不一致。
            _trayIcon.SetAutoStartState(!enabled);
            ShowMessage(result switch
            {
                AutoStartResult.DisabledByUser => "系统已禁用本程序的开机启动，请在“任务管理器 → 启动应用”中手动启用。",
                AutoStartResult.DisabledByPolicy => "系统策略禁止修改开机启动。",
                AutoStartResult.NotSupported => "当前运行方式不支持开机启动设置。",
                _ => "设置开机启动失败，请检查系统权限或安全软件拦截。"
            });
        }
        
        private void UpdateUI()
        {
            // 更新剩余时间显示
            TimeRemainingText.Text = $"{_timerManager.RemainingMinutes:00}:{_timerManager.RemainingSeconds:00}";
            
            // 更新暂停按钮文本
            PauseButton.Content = _timerManager.IsRunning ? "暂停" : "继续";
            
            // 更新托盘图标状态
            string status = _timerManager.IsRunning ? "运行中" : "已暂停";
            _trayIcon.UpdateStatus(status);
        }
        
        private void ShowMessage(string message)
        {
            System.Windows.MessageBox.Show(message, AppSettings.ProductName, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        
        private void HandleTimerElapsed()
        {
            if (_fullscreenDetector.IsForegroundFullscreen())
            {
                // 全屏程序期间只播放一次简短语音，不弹窗、不黑屏，然后开始下一轮计时。
                _voiceReminderPlayer.PlayRestReminder();
                _timerManager.Start();
                return;
            }

            _screenController.StartBlackout();
        }

        private void ShowWarningWindow()
        {
            if (_fullscreenDetector.IsForegroundFullscreen())
            {
                return;
            }

            var warningWindow = new WarningWindow();
            
            // 处理立即休息事件
            warningWindow.ImmediateRestRequested += (sender, e) =>
            {
                _screenController.StartBlackout();
                _timerManager.Reset();
            };
            
            // 处理推迟休息事件
            warningWindow.DelayRestRequested += (sender, delayMinutes) =>
            {
                _timerManager.AddTime(delayMinutes);
                ShowMessage($"已经将休息时间推迟{delayMinutes}分钟");
            };
            
            // 开始倒计时
            int remainingWarningSeconds = _timerManager.RemainingWarningSeconds;
            warningWindow.StartCountdown(remainingWarningSeconds);
            
            // 提醒窗口显示期间用户可能进入全屏程序，此时及时关闭窗口，避免遮挡全屏内容。
            var fullscreenWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            fullscreenWatchTimer.Tick += (sender, e) =>
            {
                if (_fullscreenDetector.IsForegroundFullscreen())
                {
                    fullscreenWatchTimer.Stop();
                    warningWindow.Close();
                }
            };
            warningWindow.Closed += (sender, e) => fullscreenWatchTimer.Stop();
            fullscreenWatchTimer.Start();

            // 显示窗口
            warningWindow.Show();
        }
        
        private void ShowWindow()
        {
            this.Show();
            this.WindowState = WindowState.Normal;
            this.Activate();
        }
        
        private void ShowExitConfirmationWindow()
        {
            var exitWindow = new ExitConfirmationWindow();
            exitWindow.ExitConfirmed += (sender, option) => HandleExitOption(option);
            exitWindow.ShowDialog();
        }
        
        private void HandleExitOption(ExitConfirmationWindow.ExitOption option)
        {
            switch (option)
            {
                case ExitConfirmationWindow.ExitOption.ExitCompletely:
                    // 完全关闭退出
                    _screenController.PrepareForShutdown();
                    System.Windows.Application.Current.Shutdown();
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit10Minutes:
                    // 暂时关闭10分钟
                    _timerManager.Pause();
                    ShowMessage($"{AppSettings.ProductName}已暂时关闭，10分钟后将自动恢复");
                    // 10分钟后自动恢复
                    System.Threading.Tasks.Task.Delay(TimeSpan.FromMinutes(10)).ContinueWith(t =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _timerManager.Start();
                            ShowMessage($"{AppSettings.ProductName}已自动恢复运行");
                        });
                    });
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit15Minutes:
                    // 暂时关闭15分钟
                    _timerManager.Pause();
                    ShowMessage($"{AppSettings.ProductName}已暂时关闭，15分钟后将自动恢复");
                    // 15分钟后自动恢复
                    System.Threading.Tasks.Task.Delay(TimeSpan.FromMinutes(15)).ContinueWith(t =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _timerManager.Start();
                            ShowMessage($"{AppSettings.ProductName}已自动恢复运行");
                        });
                    });
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit20Minutes:
                    // 暂时关闭20分钟
                    _timerManager.Pause();
                    ShowMessage($"{AppSettings.ProductName}已暂时关闭，20分钟后将自动恢复");
                    // 20分钟后自动恢复
                    System.Threading.Tasks.Task.Delay(TimeSpan.FromMinutes(20)).ContinueWith(t =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _timerManager.Start();
                            ShowMessage($"{AppSettings.ProductName}已自动恢复运行");
                        });
                    });
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit1Hour:
                    // 暂时关闭1小时
                    _timerManager.Pause();
                    ShowMessage($"{AppSettings.ProductName}已暂时关闭，1小时后将自动恢复");
                    // 1小时后自动恢复
                    System.Threading.Tasks.Task.Delay(TimeSpan.FromHours(1)).ContinueWith(t =>
                    {
                        Dispatcher.Invoke(() =>
                        {
                            _timerManager.Start();
                            ShowMessage($"{AppSettings.ProductName}已自动恢复运行");
                        });
                    });
                    break;
            }
        }
        
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // 最小化到托盘，不真正关闭
            e.Cancel = true;
            this.Hide();
        }
        
        protected override void OnClosed(EventArgs e)
        {
            // 清理资源
            _timerManager.Dispose();
            _screenController.Dispose();
            _voiceReminderPlayer.Dispose();
            _trayIcon.Dispose();
            
            base.OnClosed(e);
        }
    }
}