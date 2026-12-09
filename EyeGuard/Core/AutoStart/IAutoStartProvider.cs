namespace EyeGuard.Core.AutoStart
{
    /// <summary>
    /// 开机启动的设置结果。
    /// </summary>
    public enum AutoStartResult
    {
        Success,
        NotSupported,
        DisabledByUser,
        DisabledByPolicy,
        Failed
    }

    /// <summary>
    /// 开机启动的统一抽象：绿色版写注册表，MSIX 版使用 StartupTask。
    /// </summary>
    public interface IAutoStartProvider
    {
        /// <summary>当前运行环境是否支持修改开机启动。</summary>
        bool IsSupported { get; }

        /// <summary>当前是否已启用开机启动。</summary>
        bool IsEnabled { get; }

        /// <summary>绿色版记录的可执行文件路径；MSIX 版为 null。</summary>
        string? CommandPath { get; }

        /// <summary>刷新当前状态；绿色版会顺带修正移动目录后的旧路径。</summary>
        Task RefreshAsync();

        /// <summary>启用或禁用开机启动。</summary>
        Task<AutoStartResult> SetEnabledAsync(bool enabled);
    }
}
