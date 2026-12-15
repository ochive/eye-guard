using System;
using System.Windows.Threading;

namespace EyeGuard.Core
{
    /// <summary>
    /// 休息倒计时与暂停状态管理，所有操作和事件都在 UI 线程执行。
    /// 支持手动暂停、限时暂停（暂时关闭）和全屏期间自动暂停。
    /// </summary>
    public class TimerManager : IDisposable
    {
        private readonly DispatcherTimer _timer;
        private int _intervalSeconds;
        private int _warningSeconds;
        private int _remainingSeconds;
        private DateTime _deadlineUtc;
        private DateTime? _pausedUntil;
        private bool _pausedByUser = true;
        private bool _pausedByFullscreen;
        private bool _pausedByIdle;
        private bool _isInWarningPeriod;
        private bool _disposed;

        public event EventHandler? TimerElapsed;
        public event EventHandler? TimeUpdated;
        public event EventHandler? TimeWarning;
        public event EventHandler? StateChanged;

        public TimerManager(int intervalSeconds, int warningSeconds)
        {
            _intervalSeconds = Math.Max(1, intervalSeconds);
            _warningSeconds = Math.Max(0, warningSeconds);
            _timer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(200)
            };
            _timer.Tick += OnTimerTick;
            Reset();
        }

        public bool IsRunning => !_disposed && !_pausedByUser && !_pausedByFullscreen && !_pausedByIdle;
        public bool IsPausedByUser => _pausedByUser;
        public bool IsPausedByFullscreen => _pausedByFullscreen;
        public bool IsPausedByIdle => _pausedByIdle;
        public DateTime? PausedUntil => _pausedUntil;
        public bool IsInWarningPeriod => _isInWarningPeriod;
        public int RemainingTotalSeconds => _remainingSeconds;
        public int RemainingMinutes => _remainingSeconds / 60;
        public int RemainingSeconds => _remainingSeconds % 60;

        public void Start()
        {
            if (_disposed || IsRunning)
            {
                return;
            }

            var stateChanged = _pausedByUser || _pausedUntil.HasValue;
            _pausedByUser = false;
            _pausedUntil = null;

            if (!_pausedByFullscreen && !_pausedByIdle)
            {
                BeginCounting();
                stateChanged = true;
            }

            UpdateTicking();
            if (stateChanged)
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
                TimeUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        public void Pause()
        {
            if (_disposed)
            {
                return;
            }

            var stateChanged = !_pausedByUser || _pausedUntil.HasValue;
            if (IsRunning)
            {
                CaptureRemaining();
            }

            _pausedByUser = true;
            _pausedUntil = null;
            UpdateTicking();

            if (stateChanged)
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
                TimeUpdated?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 暂停计时，并在指定时长后自动恢复倒数。
        /// </summary>
        public void PauseFor(TimeSpan duration)
        {
            if (_disposed || duration <= TimeSpan.Zero)
            {
                return;
            }

            if (IsRunning)
            {
                CaptureRemaining();
            }

            _pausedByUser = true;
            _pausedUntil = DateTime.Now.Add(duration);
            UpdateTicking();
            StateChanged?.Invoke(this, EventArgs.Empty);
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void Reset()
        {
            if (_disposed)
            {
                return;
            }

            var stateChanged = IsRunning || _pausedUntil.HasValue;
            _remainingSeconds = _intervalSeconds;
            _isInWarningPeriod = _remainingSeconds <= _warningSeconds;
            _pausedByUser = true;
            _pausedUntil = null;
            UpdateTicking();

            if (stateChanged)
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }

            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 应用新的提醒间隔和提前提醒秒数，并开始新一轮倒数。
        /// </summary>
        public void ApplySettings(int intervalSeconds, int warningSeconds)
        {
            if (_disposed)
            {
                return;
            }

            _intervalSeconds = Math.Max(1, intervalSeconds);
            _warningSeconds = Math.Max(0, Math.Min(warningSeconds, _intervalSeconds - 1));

            var wasRunning = IsRunning;
            _remainingSeconds = _intervalSeconds;
            _isInWarningPeriod = _remainingSeconds <= _warningSeconds;
            if (wasRunning)
            {
                _deadlineUtc = DateTime.UtcNow.AddSeconds(_remainingSeconds);
            }

            UpdateTicking();
            StateChanged?.Invoke(this, EventArgs.Empty);
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 将下一次休息重新安排为从现在起 delay 之后。
        /// </summary>
        public void Postpone(TimeSpan delay)
        {
            if (_disposed || delay <= TimeSpan.Zero)
            {
                return;
            }

            var seconds = Math.Max(1, (int)Math.Round(delay.TotalSeconds));
            _remainingSeconds = seconds;
            _isInWarningPeriod = _remainingSeconds <= _warningSeconds;
            if (IsRunning)
            {
                _deadlineUtc = DateTime.UtcNow.AddSeconds(_remainingSeconds);
            }

            UpdateTicking();
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 全屏监控调用：全屏期间暂停倒数，退出全屏后恢复；不会覆盖用户手动暂停或限时暂停。
        /// </summary>
        public void SetFullscreenPaused(bool paused)
        {
            if (_disposed || _pausedByFullscreen == paused)
            {
                return;
            }

            if (paused)
            {
                if (IsRunning)
                {
                    CaptureRemaining();
                }

                _pausedByFullscreen = true;
            }
            else
            {
                _pausedByFullscreen = false;
                if (!_pausedByUser && !_pausedByIdle)
                {
                    BeginCounting();
                }
            }

            UpdateTicking();
            StateChanged?.Invoke(this, EventArgs.Empty);
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// 空闲/锁屏监控调用：用户离开电脑期间暂停倒数，返回后恢复；不会覆盖其他暂停状态。
        /// </summary>
        public void SetIdlePaused(bool paused)
        {
            if (_disposed || _pausedByIdle == paused)
            {
                return;
            }

            if (paused)
            {
                if (IsRunning)
                {
                    CaptureRemaining();
                }

                _pausedByIdle = true;
            }
            else
            {
                _pausedByIdle = false;
                if (!_pausedByUser && !_pausedByFullscreen)
                {
                    BeginCounting();
                }
            }

            UpdateTicking();
            StateChanged?.Invoke(this, EventArgs.Empty);
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        private void BeginCounting()
        {
            _deadlineUtc = DateTime.UtcNow.AddSeconds(_remainingSeconds);
        }

        private void CaptureRemaining()
        {
            var remaining = (int)Math.Ceiling((_deadlineUtc - DateTime.UtcNow).TotalSeconds);
            _remainingSeconds = Math.Clamp(remaining, 0, _intervalSeconds);
        }

        private void UpdateTicking()
        {
            var shouldTick = !_disposed && (IsRunning || _pausedUntil.HasValue);
            if (shouldTick)
            {
                if (!_timer.IsEnabled)
                {
                    _timer.Start();
                }
            }
            else if (_timer.IsEnabled)
            {
                _timer.Stop();
            }
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            if (_pausedUntil.HasValue && DateTime.Now >= _pausedUntil.Value)
            {
                _pausedUntil = null;
                _pausedByUser = false;
                if (!_pausedByFullscreen && !_pausedByIdle)
                {
                    BeginCounting();
                }

                StateChanged?.Invoke(this, EventArgs.Empty);
                TimeUpdated?.Invoke(this, EventArgs.Empty);
            }

            if (!IsRunning)
            {
                UpdateTicking();
                return;
            }

            var remaining = (int)Math.Ceiling((_deadlineUtc - DateTime.UtcNow).TotalSeconds);
            if (remaining > _intervalSeconds)
            {
                remaining = _intervalSeconds;
                _deadlineUtc = DateTime.UtcNow.AddSeconds(remaining);
            }

            remaining = Math.Max(0, remaining);
            if (remaining == _remainingSeconds)
            {
                return;
            }

            _remainingSeconds = remaining;

            if (_remainingSeconds > 0 &&
                _remainingSeconds <= _warningSeconds &&
                !_isInWarningPeriod)
            {
                _isInWarningPeriod = true;
                TimeWarning?.Invoke(this, EventArgs.Empty);
            }

            if (_remainingSeconds <= 0)
            {
                _remainingSeconds = _intervalSeconds;
                _isInWarningPeriod = _remainingSeconds <= _warningSeconds;
                _pausedByUser = true;
                _pausedUntil = null;
                UpdateTicking();
                TimeUpdated?.Invoke(this, EventArgs.Empty);
                StateChanged?.Invoke(this, EventArgs.Empty);
                TimerElapsed?.Invoke(this, EventArgs.Empty);
                return;
            }

            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
        }
    }
}
