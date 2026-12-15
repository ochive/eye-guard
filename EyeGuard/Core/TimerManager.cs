using System;
using System.Timers;

namespace EyeGuard.Core
{
    public class TimerManager
    {
        private System.Timers.Timer _timer;
        private int _remainingMinutes;
        private int _remainingSeconds;
        private const int INTERVAL_SECONDS = AppSettings.IntervalMinutes * 60;
        private const int WARNING_SECONDS = AppSettings.WarningMinutes * 60;
        
        public event EventHandler? TimerElapsed;
        public event EventHandler? TimeUpdated;
        public event EventHandler? TimeWarning;
        public event EventHandler? StateChanged;
        
        public bool IsRunning { get; private set; }
        public bool IsInWarningPeriod { get; private set; }
        public int RemainingMinutes => _remainingMinutes;
        public int RemainingSeconds => _remainingSeconds;
        public int RemainingWarningSeconds => (_remainingMinutes * 60) + _remainingSeconds;
        
        public TimerManager()
        {
            _timer = new System.Timers.Timer(1000); // 1秒间隔
            _timer.Elapsed += OnTimerElapsed;
            Reset();
        }
        
        public void Start()
        {
            if (!IsRunning)
            {
                _timer.Start();
                IsRunning = true;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        
        public void Pause()
        {
            if (IsRunning)
            {
                _timer.Stop();
                IsRunning = false;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        
        public void Reset()
        {
            Pause();
            _remainingMinutes = AppSettings.IntervalMinutes;
            _remainingSeconds = 0;
            IsInWarningPeriod = false;
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }
        
        public void AddTime(int minutes)
        {
            _remainingMinutes += minutes;
            IsInWarningPeriod = false; // Reset warning state when adding time
            TimeUpdated?.Invoke(this, EventArgs.Empty);
        }
        
        private void OnTimerElapsed(object? sender, ElapsedEventArgs e)
        {
            if (_remainingSeconds > 0)
            {
                _remainingSeconds--;
            }
            else if (_remainingMinutes > 0)
            {
                _remainingMinutes--;
                _remainingSeconds = 59;
            }
            
            // Calculate total remaining seconds
            int totalRemainingSeconds = (_remainingMinutes * 60) + _remainingSeconds;
            
            // Check if we've entered the warning period
            if (totalRemainingSeconds <= WARNING_SECONDS && !IsInWarningPeriod)
            {
                IsInWarningPeriod = true;
                TimeWarning?.Invoke(this, EventArgs.Empty);
            }
            
            // 触发时间更新事件
            TimeUpdated?.Invoke(this, EventArgs.Empty);
            
            // 当时间结束时先停止并重置，再通知外部决定黑屏还是语音提醒，
            // 这样外部可以在事件处理中直接开始下一轮计时。
            if (_remainingMinutes <= 0 && _remainingSeconds <= 0)
            {
                _timer.Stop();
                IsRunning = false;
                _remainingMinutes = AppSettings.IntervalMinutes;
                _remainingSeconds = 0;
                IsInWarningPeriod = false;
                StateChanged?.Invoke(this, EventArgs.Empty);
                TimerElapsed?.Invoke(this, EventArgs.Empty);
            }
        }
        
        public void Dispose()
        {
            _timer?.Dispose();
        }
    }
}