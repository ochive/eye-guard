using System.Threading;
using System.Windows;
using EyeGuard.Core;
using EyeGuard.Core.AutoStart;
using MessageBox = System.Windows.MessageBox;

namespace EyeGuard
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : System.Windows.Application
    {
        private const string SingleInstanceMutexName = @"Local\EyeGuard.SingleInstance";

        private Mutex? _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            // 脚本调用：只处理开机启动，不创建托盘和主窗口。
            if (e.Args.Length > 0 &&
                e.Args[0].StartsWith("--autostart-", StringComparison.OrdinalIgnoreCase))
            {
                RunAutoStartCommand(e.Args[0]);
                return;
            }

            var isStartupLaunch = e.Args.Contains("--startup", StringComparer.OrdinalIgnoreCase);

            _mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
            if (!createdNew)
            {
                // 开机自启触发的第二个实例静默退出，避免每次登录都弹窗。
                if (!isStartupLaunch)
                {
                    MessageBox.Show(
                        $"{AppSettings.ProductName}已在运行，请查看系统托盘。",
                        AppSettings.ProductName,
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }

                Shutdown();
                return;
            }

            // 主窗口默认隐藏、只驻留托盘，所以这里不调用 Show()。
            MainWindow = new MainWindow();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _mutex?.Dispose();
            base.OnExit(e);
        }

        private void RunAutoStartCommand(string command)
        {
            var enable = command.Equals("--autostart-enable", StringComparison.OrdinalIgnoreCase);
            var disable = command.Equals("--autostart-disable", StringComparison.OrdinalIgnoreCase);

            if (!enable && !disable)
            {
                Shutdown(1);
                return;
            }

            var provider = AutoStartProviderFactory.Create();
            var success = false;
            var message = "当前运行方式不支持设置开机启动。";

            if (provider.IsSupported)
            {
                provider.RefreshAsync().GetAwaiter().GetResult();
                var result = provider.SetEnabledAsync(enable).GetAwaiter().GetResult();
                success = result == AutoStartResult.Success;
                message = success
                    ? enable ? "已设置为开机启动。" : "已取消开机启动。"
                    : result switch
                    {
                        AutoStartResult.DisabledByUser => "系统已禁用本程序的开机启动，请在“任务管理器 → 启动应用”中手动启用。",
                        AutoStartResult.DisabledByPolicy => "系统策略禁止修改开机启动。",
                        _ => "设置开机启动失败，请检查系统权限或安全软件拦截。"
                    };
            }

            MessageBox.Show(
                message,
                AppSettings.ProductName,
                MessageBoxButton.OK,
                success ? MessageBoxImage.Information : MessageBoxImage.Warning);

            Shutdown(success ? 0 : 1);
        }
    }
}
