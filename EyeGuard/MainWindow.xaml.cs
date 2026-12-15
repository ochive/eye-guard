using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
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
        private readonly AppSettings _settings = AppSettings.Load();
        private TimerManager _timerManager = null!;
        private ScreenController _screenController = null!;
        private FullscreenDetector _fullscreenDetector = null!;
        private IdleDetector _idleDetector = null!;
        private TrayIcon _trayIcon = null!;
        private IAutoStartProvider _autoStartProvider = null!;
        private DispatcherTimer _fullscreenMonitor = null!;
        private DispatcherTimer _idleMonitor = null!;
        private bool _sessionLocked;
        private bool _suspended;
        private WarningWindow? _warningWindow;

        public MainWindow()
        {
            InitializeComponent();
            InitializeComponents();
            InitializeEventHandlers();
            LoadSettingsToUI();
            InitializeFullscreenMonitor();
            InitializeIdleMonitor();
            AutoStartTimer();
            InitializeAutoStart();

            // 默认隐藏主窗口，仅在托盘运行
            this.Visibility = Visibility.Hidden;
            this.ShowInTaskbar = false;

            if (!_settings.HasShownFirstRunHint)
            {
                _settings.HasShownFirstRunHint = true;
                _settings.Save();
                Dispatcher.BeginInvoke(
                    new Action(() => _trayIcon.ShowNotification("已启动并驻留系统托盘，双击托盘图标可打开主窗口")),
                    DispatcherPriority.ApplicationIdle);
            }
        }

        private void InitializeComponents()
        {
            _timerManager = new TimerManager(_settings.IntervalTotalSeconds, _settings.WarningSeconds);
            _screenController = new ScreenController();
            _fullscreenDetector = new FullscreenDetector();
            _idleDetector = new IdleDetector();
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
                }
                else
                {
                    _timerManager.Start();
                }
            };

            SaveSettingsButton.Click += (sender, e) => SaveSettingsFromUI(showNotification: true);
            Preset202020Button.Click += (sender, e) =>
            {
                IntervalTextBox.Text = "20";
                BlackoutDurationTextBox.Text = "20";
                WarningTextBox.Text = "60";
                if (SaveSettingsFromUI(showNotification: false))
                {
                    var message = "已应用 20-20-20 预设：每 20 分钟休息 20 秒";
                    ShowSettingsStatus(message);
                    _trayIcon.ShowNotification(message);
                }
            };

            // 定时器事件（TimerManager 在 UI 线程触发事件）
            _timerManager.TimerElapsed += (sender, e) => HandleTimerElapsed();
            _timerManager.TimeUpdated += (sender, e) =>
            {
                UpdateUI();
                _warningWindow?.UpdateCountdown(_timerManager.RemainingTotalSeconds);
            };
            _timerManager.StateChanged += (sender, e) => UpdateUI();
            _timerManager.TimeWarning += (sender, e) => ShowWarningWindow();

            // 黑屏结束事件
            _screenController.BlackoutEnded += (sender, e) =>
            {
                _timerManager.Start();
            };

            // 托盘图标事件
            _trayIcon.ShowMainWindow += (sender, e) => ShowMainWindow();
            _trayIcon.ExitApplication += (sender, e) => ShowExitConfirmationWindow();
            _trayIcon.AutoStartToggleRequested += async (sender, enabled) => await ToggleAutoStartAsync(enabled);
            _trayIcon.PauseRequested += (sender, minutes) => PauseReminders(minutes);
            _trayIcon.ResumeRequested += (sender, e) => ResumeReminders();
            _trayIcon.PostponeRequested += (sender, minutes) => PostponeRest(minutes);
            _trayIcon.ImmediateRest += (sender, e) => StartImmediateRest();
        }

        private void LoadSettingsToUI()
        {
            IntervalTextBox.Text = _settings.IntervalMinutes.ToString();
            BlackoutDurationTextBox.Text = _settings.BlackoutDurationSeconds.ToString();
            WarningTextBox.Text = _settings.WarningSeconds.ToString();
            FullscreenPauseCheckBox.IsChecked = _settings.PauseOnFullscreen;
            IdlePauseCheckBox.IsChecked = _settings.PauseOnIdle;

            var thresholdTag = _settings.IdleThresholdMinutes.ToString();
            foreach (ComboBoxItem item in IdleThresholdComboBox.Items)
            {
                if (string.Equals(item.Tag?.ToString(), thresholdTag, StringComparison.Ordinal))
                {
                    IdleThresholdComboBox.SelectedItem = item;
                    return;
                }
            }

            // 兼容手动编辑 settings.json 后写入非预设值的情况。
            var customItem = new ComboBoxItem
            {
                Content = $"{_settings.IdleThresholdMinutes} 分钟",
                Tag = thresholdTag
            };
            IdleThresholdComboBox.Items.Add(customItem);
            IdleThresholdComboBox.SelectedItem = customItem;
        }

        private bool SaveSettingsFromUI(bool showNotification)
        {
            SettingsStatusText.Text = string.Empty;

            if (!int.TryParse(IntervalTextBox.Text.Trim(), out var intervalMinutes) ||
                intervalMinutes < AppSettings.MinIntervalMinutes ||
                intervalMinutes > AppSettings.MaxIntervalMinutes)
            {
                ShowSettingsError($"提醒间隔请输入 {AppSettings.MinIntervalMinutes}~{AppSettings.MaxIntervalMinutes} 之间的整数（分钟）。");
                return false;
            }

            if (!int.TryParse(BlackoutDurationTextBox.Text.Trim(), out var blackoutSeconds) ||
                blackoutSeconds < AppSettings.MinBlackoutDurationSeconds ||
                blackoutSeconds > AppSettings.MaxBlackoutDurationSeconds)
            {
                ShowSettingsError($"休息时长请输入 {AppSettings.MinBlackoutDurationSeconds}~{AppSettings.MaxBlackoutDurationSeconds} 之间的整数（秒）。");
                return false;
            }

            var maxWarningSeconds = Math.Min(AppSettings.MaxWarningSeconds, intervalMinutes * 60 - 1);
            if (!int.TryParse(WarningTextBox.Text.Trim(), out var warningSeconds) ||
                warningSeconds < 0 ||
                warningSeconds > maxWarningSeconds)
            {
                ShowSettingsError($"提前提醒请输入 0~{maxWarningSeconds} 之间的整数（秒）。");
                return false;
            }

            if (IdleThresholdComboBox.SelectedItem is not ComboBoxItem { Tag: string thresholdTag } ||
                !int.TryParse(thresholdTag, out var idleThresholdMinutes) ||
                idleThresholdMinutes < AppSettings.MinIdleThresholdMinutes ||
                idleThresholdMinutes > AppSettings.MaxIdleThresholdMinutes)
            {
                ShowSettingsError("离开判定时间无效，请重新选择。");
                return false;
            }

            var newSettings = new AppSettings
            {
                IntervalMinutes = intervalMinutes,
                BlackoutDurationSeconds = blackoutSeconds,
                WarningSeconds = warningSeconds,
                PauseOnFullscreen = FullscreenPauseCheckBox.IsChecked == true,
                PauseOnIdle = IdlePauseCheckBox.IsChecked == true,
                IdleThresholdMinutes = idleThresholdMinutes,
                HasShownFirstRunHint = _settings.HasShownFirstRunHint
            };
            newSettings.Normalize();

            var saved = newSettings.Save();
            if (!saved)
            {
                var message = "设置保存失败，本次修改仅在当前运行期间生效。";
                ShowMessage(message, MessageBoxImage.Warning);
                ShowSettingsError(message);
            }

            var timerSettingsChanged =
                newSettings.IntervalMinutes != _settings.IntervalMinutes ||
                newSettings.WarningSeconds != _settings.WarningSeconds;
            var fullscreenSettingChanged = newSettings.PauseOnFullscreen != _settings.PauseOnFullscreen;
            var idleSettingChanged = newSettings.PauseOnIdle != _settings.PauseOnIdle;
            var idleThresholdChanged = newSettings.IdleThresholdMinutes != _settings.IdleThresholdMinutes;

            _settings.IntervalMinutes = newSettings.IntervalMinutes;
            _settings.BlackoutDurationSeconds = newSettings.BlackoutDurationSeconds;
            _settings.WarningSeconds = newSettings.WarningSeconds;
            _settings.PauseOnFullscreen = newSettings.PauseOnFullscreen;
            _settings.PauseOnIdle = newSettings.PauseOnIdle;
            _settings.IdleThresholdMinutes = newSettings.IdleThresholdMinutes;

            if (timerSettingsChanged)
            {
                _warningWindow?.Close();
                _timerManager.ApplySettings(_settings.IntervalTotalSeconds, _settings.WarningSeconds);
            }

            if (fullscreenSettingChanged)
            {
                UpdateFullscreenMonitorState();
            }

            if (idleSettingChanged)
            {
                UpdateIdleMonitorState();
            }
            else if (idleThresholdChanged)
            {
                UpdateIdleState();
            }

            LoadSettingsToUI();
            UpdateUI();
            if (saved)
            {
                ShowSettingsStatus("设置已保存");
                if (showNotification)
                {
                    _trayIcon.ShowNotification("设置已保存");
                }
            }

            return saved;
        }

        private void ShowSettingsError(string message)
        {
            SettingsStatusText.Foreground = System.Windows.Media.Brushes.Firebrick;
            SettingsStatusText.Text = message;
        }

        private void ShowSettingsStatus(string message)
        {
            SettingsStatusText.Foreground = System.Windows.Media.Brushes.SeaGreen;
            SettingsStatusText.Text = message;
        }

        private void InitializeFullscreenMonitor()
        {
            _fullscreenMonitor = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _fullscreenMonitor.Tick += (sender, e) => UpdateFullscreenState();
            UpdateFullscreenMonitorState();
        }

        private void UpdateFullscreenMonitorState()
        {
            if (_settings.PauseOnFullscreen)
            {
                if (!_fullscreenMonitor.IsEnabled)
                {
                    _fullscreenMonitor.Start();
                }

                UpdateFullscreenState();
            }
            else
            {
                _fullscreenMonitor.Stop();
                if (_timerManager.IsPausedByFullscreen)
                {
                    _timerManager.SetFullscreenPaused(false);
                }
            }
        }

        private void UpdateFullscreenState()
        {
            var isFullscreen = _fullscreenDetector.IsForegroundFullscreen();
            if (isFullscreen)
            {
                _warningWindow?.Close();
                if (!_timerManager.IsPausedByFullscreen)
                {
                    _timerManager.SetFullscreenPaused(true);
                }
            }
            else if (_timerManager.IsPausedByFullscreen)
            {
                _timerManager.SetFullscreenPaused(false);
                ResumeWarningIfNeeded();
            }
        }

        private void InitializeIdleMonitor()
        {
            _idleMonitor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _idleMonitor.Tick += (sender, e) => UpdateIdleState();
            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            UpdateIdleMonitorState();
        }

        private void UpdateIdleMonitorState()
        {
            if (_settings.PauseOnIdle)
            {
                if (!_idleMonitor.IsEnabled)
                {
                    _idleMonitor.Start();
                }

                UpdateIdleState();
            }
            else
            {
                _idleMonitor.Stop();
                _sessionLocked = false;
                _suspended = false;
                if (_timerManager.IsPausedByIdle)
                {
                    _timerManager.SetIdlePaused(false);
                }
            }
        }

        private void UpdateIdleState()
        {
            if (!_settings.PauseOnIdle)
            {
                return;
            }

            var isIdle = _sessionLocked || _suspended || _idleDetector.IsIdle(_settings.IdleThresholdMinutes * 60);
            if (isIdle)
            {
                _warningWindow?.Close();
                if (!_timerManager.IsPausedByIdle)
                {
                    _timerManager.SetIdlePaused(true);
                }
            }
            else if (_timerManager.IsPausedByIdle)
            {
                _timerManager.SetIdlePaused(false);
                ResumeWarningIfNeeded();
            }
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                _sessionLocked = true;
            }
            else if (e.Reason == SessionSwitchReason.SessionUnlock)
            {
                _sessionLocked = false;
            }
            else
            {
                return;
            }

            Dispatcher.BeginInvoke(new Action(UpdateIdleState));
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
            {
                _suspended = true;
            }
            else if (e.Mode == PowerModes.Resume)
            {
                _suspended = false;
            }
            else
            {
                return;
            }

            Dispatcher.BeginInvoke(new Action(UpdateIdleState));
        }

        private void ResumeWarningIfNeeded()
        {
            if (_timerManager.IsRunning &&
                _timerManager.IsInWarningPeriod &&
                _timerManager.RemainingTotalSeconds > 0 &&
                _warningWindow == null)
            {
                ShowWarningWindow();
            }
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
                _trayIcon.ShowNotification(enabled ? "已设置为开机启动" : "已取消开机启动");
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
            }, MessageBoxImage.Warning);
        }

        private void UpdateUI()
        {
            // 更新剩余时间显示
            var totalSeconds = _timerManager.RemainingTotalSeconds;
            TimeRemainingText.Text = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";

            // 更新暂停按钮和托盘状态（托盘提示附带剩余休息时间）
            var remainingText = $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
            string status;
            if (_timerManager.IsRunning)
            {
                PauseButton.Content = "暂停";
                status = $"运行中（剩余 {remainingText}）";
            }
            else if (_timerManager.IsPausedByIdle && !_timerManager.IsPausedByUser)
            {
                PauseButton.Content = "离开中";
                status = $"离开中，已暂停（剩余 {remainingText}）";
            }
            else if (_timerManager.IsPausedByFullscreen && !_timerManager.IsPausedByUser)
            {
                PauseButton.Content = "全屏中";
                status = $"全屏中，已暂停（剩余 {remainingText}）";
            }
            else if (_timerManager.PausedUntil.HasValue)
            {
                PauseButton.Content = "恢复计时";
                status = $"已暂停至 {_timerManager.PausedUntil.Value:HH:mm}（剩余 {remainingText}）";
            }
            else
            {
                PauseButton.Content = "继续";
                status = $"已暂停（剩余 {remainingText}）";
            }

            var pausedBySystem =
                (_timerManager.IsPausedByFullscreen || _timerManager.IsPausedByIdle) &&
                !_timerManager.IsPausedByUser;
            PauseButton.IsEnabled = !pausedBySystem;
            _trayIcon.UpdateStatus(status);
        }

        private void ShowMessage(string message, MessageBoxImage image = MessageBoxImage.Information)
        {
            System.Windows.MessageBox.Show(message, AppSettings.ProductName, MessageBoxButton.OK, image);
        }

        private void HandleTimerElapsed()
        {
            if (_settings.PauseOnFullscreen && _fullscreenDetector.IsForegroundFullscreen())
            {
                // 兜底：刚好在进入全屏的同一个轮询间隙到点，不黑屏，保持全屏暂停状态。
                _timerManager.SetFullscreenPaused(true);
                _timerManager.Start();
                return;
            }

            _warningWindow?.Close();
            _screenController.StartBlackout(_settings.BlackoutDurationSeconds);
        }

        private void ShowWarningWindow()
        {
            if (_warningWindow != null)
            {
                return;
            }

            if (_settings.PauseOnFullscreen && _fullscreenDetector.IsForegroundFullscreen())
            {
                return;
            }

            var warningWindow = new WarningWindow();
            _warningWindow = warningWindow;

            // 处理立即休息事件
            warningWindow.ImmediateRestRequested += (sender, e) =>
            {
                StartImmediateRest();
            };

            // 处理推迟休息事件：从现在起重新计时
            warningWindow.DelayRestRequested += (sender, delayMinutes) =>
            {
                _timerManager.Postpone(TimeSpan.FromMinutes(delayMinutes));
                _trayIcon.ShowNotification($"已将下次休息推迟 {delayMinutes} 分钟");
            };

            warningWindow.Closed += (sender, e) =>
            {
                if (ReferenceEquals(_warningWindow, warningWindow))
                {
                    _warningWindow = null;
                }
            };

            // 初始化倒计时显示，后续由 TimerManager 的 TimeUpdated 驱动刷新
            warningWindow.UpdateCountdown(_timerManager.RemainingTotalSeconds);

            // 显示窗口
            warningWindow.Show();
        }

        private void PostponeRest(int minutes)
        {
            _warningWindow?.Close();
            _timerManager.Postpone(TimeSpan.FromMinutes(minutes));
            _trayIcon.ShowNotification($"已将下次休息推迟 {minutes} 分钟");
        }

        private void PauseReminders(int minutes)
        {
            _warningWindow?.Close();
            if (minutes <= 0)
            {
                _timerManager.Pause();
                _trayIcon.ShowNotification("已暂停提醒，可从托盘菜单或主窗口恢复");
                return;
            }

            PauseTemporarily($"{minutes} 分钟", TimeSpan.FromMinutes(minutes));
        }

        private void ResumeReminders()
        {
            _warningWindow?.Close();
            _timerManager.Start();
            if (_timerManager.IsRunning)
            {
                _trayIcon.ShowNotification("已恢复提醒");
            }
            else
            {
                _trayIcon.ShowNotification("已恢复提醒，但当前处于全屏或离开状态，将在恢复后继续计时");
            }
        }

        private void StartImmediateRest()
        {
            _warningWindow?.Close();
            _timerManager.Reset();
            _screenController.StartBlackout(_settings.BlackoutDurationSeconds);
        }

        public void ShowMainWindow()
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
                    PauseTemporarily("10 分钟", TimeSpan.FromMinutes(10));
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit15Minutes:
                    PauseTemporarily("15 分钟", TimeSpan.FromMinutes(15));
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit20Minutes:
                    PauseTemporarily("20 分钟", TimeSpan.FromMinutes(20));
                    break;
                case ExitConfirmationWindow.ExitOption.TemporaryExit1Hour:
                    PauseTemporarily("1 小时", TimeSpan.FromHours(1));
                    break;
            }
        }

        private void PauseTemporarily(string durationLabel, TimeSpan duration)
        {
            _warningWindow?.Close();
            _timerManager.PauseFor(duration);
            var resumeAt = _timerManager.PausedUntil?.ToString("HH:mm") ?? string.Empty;
            _trayIcon.ShowNotification($"{AppSettings.ProductName}已暂停提醒 {durationLabel}，将于 {resumeAt} 自动恢复");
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
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _fullscreenMonitor.Stop();
            _idleMonitor.Stop();
            _warningWindow?.Close();
            _trayIcon.Dispose();
            _screenController.Dispose();
            _timerManager.Dispose();

            base.OnClosed(e);
        }
    }
}
