using System.IO;
using Microsoft.Win32;

namespace EyeGuard.Core.AutoStart
{
    /// <summary>
    /// 绿色版的开机启动实现：写入 HKCU 的 Run 项，不需要管理员权限。
    /// </summary>
    public sealed class RegistryAutoStartProvider : IAutoStartProvider
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "EyeGuard";
        private const string StartupArgument = "--startup";

        public bool IsSupported => true;

        public bool IsEnabled => !string.IsNullOrWhiteSpace(ReadCommand());

        public string? CommandPath => ParseExecutablePath(ReadCommand());

        public Task RefreshAsync()
        {
            SelfHealIfMoved();
            return Task.CompletedTask;
        }

        public Task<AutoStartResult> SetEnabledAsync(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    Enable();
                }
                else
                {
                    Disable();
                }

                return Task.FromResult(AutoStartResult.Success);
            }
            catch
            {
                return Task.FromResult(AutoStartResult.Failed);
            }
        }

        private static string ExecutablePath =>
            Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "EyeGuard.exe");

        private static string Command => $"\"{ExecutablePath}\" {StartupArgument}";

        private static void Enable()
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            key.SetValue(ValueName, Command, RegistryValueKind.String);
        }

        private static void Disable()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }

        private static string? ReadCommand()
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            return key?.GetValue(ValueName) as string;
        }

        /// <summary>
        /// 目录被移动后，注册表里仍是旧路径。只要用户没有主动删除该值，就自动更新为当前路径。
        /// </summary>
        private static void SelfHealIfMoved()
        {
            var command = ReadCommand();
            if (string.IsNullOrWhiteSpace(command))
            {
                return;
            }

            var recordedPath = ParseExecutablePath(command);
            if (!string.Equals(recordedPath, ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                Enable();
            }
        }

        private static string? ParseExecutablePath(string? command)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                return null;
            }

            var trimmed = command.TrimStart();
            if (trimmed[0] == '"')
            {
                var end = trimmed.IndexOf('"', 1);
                return end > 1 ? trimmed.Substring(1, end - 1) : null;
            }

            var argumentIndex = trimmed.IndexOf(" --", StringComparison.Ordinal);
            return argumentIndex > 0 ? trimmed.Substring(0, argumentIndex) : trimmed;
        }
    }
}
