using Windows.ApplicationModel;

namespace EyeGuard.Core.AutoStart
{
    /// <summary>
    /// MSIX 版的开机启动实现：调用清单中声明的 StartupTask。
    /// </summary>
    public sealed class PackagedStartupTaskProvider : IAutoStartProvider
    {
        private const string TaskId = "EyeGuardStartup";

        private StartupTask? _task;

        public bool IsSupported => true;

        public bool IsEnabled =>
            _task?.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;

        public string? CommandPath => null;

        public async Task RefreshAsync()
        {
            _task = await StartupTask.GetAsync(TaskId);
        }

        public async Task<AutoStartResult> SetEnabledAsync(bool enabled)
        {
            try
            {
                _task ??= await StartupTask.GetAsync(TaskId);

                if (!enabled)
                {
                    _task.Disable();
                    return AutoStartResult.Success;
                }

                var state = await _task.RequestEnableAsync();
                return state switch
                {
                    StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy => AutoStartResult.Success,
                    StartupTaskState.DisabledByUser => AutoStartResult.DisabledByUser,
                    StartupTaskState.DisabledByPolicy => AutoStartResult.DisabledByPolicy,
                    _ => AutoStartResult.Failed
                };
            }
            catch
            {
                return AutoStartResult.Failed;
            }
        }
    }
}
