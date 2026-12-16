# ARCHITECTURE.md

本文记录 EyeGuard 的系统架构、模块职责与改动时必须遵守的约束。项目目标与文档索引见 [AGENTS.md](AGENTS.md)。

## 工程结构

- `EyeGuard/EyeGuard.csproj` 是应用工程，`EyeGuard.sln` 只包含它。
- `EyeGuard.Package/` 只放 MSIX 清单与图标，用 `tools/Pack-Msix.ps1`（`dotnet publish + MakeAppx`）打包，没有 `.wapproj`。
- 入口为 `App.xaml.cs` 的 `OnStartup`：处理命令行参数、单实例检查后手动创建 `MainWindow`，没有 `StartupUri`。
- `EyeGuard/deploy/` 存放随绿色版发布的 `设置开机启动.cmd`、`取消开机启动.cmd`、`使用说明.txt`。
- `EyeGuard/assets/branding/` 是品牌素材源，`EyeGuard.Package/Images/` 由脚本从素材派生。

## 模块职责

- `MainWindow.xaml.cs` 是唯一的编排层（无 DI、无 MVVM 框架）：手动 `new TimerManager / ScreenController / FullscreenDetector / IdleDetector / TrayIcon`，所有事件在 `InitializeEventHandlers()` 挂接。改行为通常从这里入手。
- `Core/AutoStart/`：开机启动抽象。绿色版 `RegistryAutoStartProvider` 写 HKCU Run，MSIX 版 `PackagedStartupTaskProvider` 调 `StartupTask`，由 `AutoStartProviderFactory` 按是否运行在包内选择。
- `Core/TimerManager.cs`：UI 线程 `DispatcherTimer` 倒计时与暂停状态机，按 `UtcNow` 截止时间计算剩余秒数；区分用户暂停、限时暂停（`PauseFor`）、全屏暂停和离开暂停。事件：`TimeUpdated` / `TimeWarning` / `TimerElapsed` / `StateChanged`。
- `Core/ScreenController.cs`：多显示器全屏黑屏窗口管理。
- `Core/FullscreenDetector.cs`：判断前台全屏程序（窗口几何 + `SHQueryUserNotificationState`）。
- `Core/IdleDetector.cs`：通过 `GetLastInputInfo` 检测空闲。
- `Core/AppSettings.cs`：用户设置持久化到 `%APPDATA%\EyeGuard\settings.json`，字段包括提醒间隔、休息时长、提前提醒、`PauseOnFullscreen`（全屏期间不打扰）、`PauseOnIdle`（离开/锁屏/休眠自动暂停）、`IdleThresholdMinutes`（空闲判定分钟数）。主窗口内有设置面板与 20-20-20 预设。
- `WarningWindow`：提前提醒，带倒计时与“立即休息 / 推迟 3、5、8 分钟”。
- `ExitConfirmationWindow`：退出选项（立即退出 / 临时退出 10、15、20 分钟或 1 小时，默认选中 1 小时）。
- `UI/TrayIcon.cs`：系统托盘图标、菜单、气泡提示。

## 线程模型与关键契约

- `TimerManager`、`ScreenController`、倒计时窗口、全屏/空闲监控都用 `DispatcherTimer`（UI 线程）；`SystemEvents` 回调通过 `Dispatcher.BeginInvoke` 切回 UI 线程。
- 倒计时到点后，`TimerManager` 把剩余时间重置为间隔并置为用户暂停；`ScreenController.StartBlackout` 开始黑屏；重新计时依赖 `ScreenController.BlackoutEnded → _timerManager.Start()`。
- 全屏/空闲/锁屏暂停只记录独立状态位，不覆盖用户暂停；恢复时需所有暂停位都解除。改任一侧都要兼顾另一侧。
- 黑屏按 `Screen.AllScreens` 为每个显示器手建无边框 `Topmost` `Window`，用 `SetWindowPos` 按 `screen.Bounds` 物理像素定位（`app.manifest` 声明 PerMonitorV2），不要改回直接赋 WPF `Left/Top/Width/Height`。多显示器是本项目存在的理由（EyeFoo 不支持），不要简化成单屏实现。
- 主窗口 `OnClosing` 取消关闭并 `Hide()`；真正退出只有 `Application.Current.Shutdown()`（`ExitConfirmationWindow` 的“完全退出”）。`ScreenController.Dispose()` 不会触发 `BlackoutEnded`。
- 黑屏窗口拦截 `Alt+F4`，系统关机/主动退出时放行关闭；不安装低级键盘钩子，`Win` 键、`Alt+Tab` 等系统级快捷键不拦截。
- 全屏语音提醒功能已按负责人决策移除，不要再恢复 `VoiceReminderPlayer` / 内嵌 wav；全屏行为由 `AppSettings.PauseOnFullscreen` 控制。

## 易踩的坑

- `AssemblyName` 是 `EyeGuard`，产物为 `bin/Debug/net10.0-windows10.0.19041.0/EyeGuard.exe` / `.dll`，与 `EyeGuard/.vscode/launch.json` 一致。
- WPF 与 WinForms 同时启用：窗口、`MessageBox` 用 `System.Windows.*`；托盘 `NotifyIcon`、`Screen.AllScreens`、`SystemEvents` 用 `System.Windows.Forms.*` / `Microsoft.Win32.*`。同一文件混用时必须写全名（如 `ScreenController.cs` 中的 `System.Windows.Application`、`System.Windows.Media.Brushes`）。
- `.github/workflows/` 下是 `build.yml` / `release.yml` / `store-msix.yml`，没有测试任务；发布验证以本地 `dotnet build` 为准。
- 绿色版与 MSIX 版同机运行会各自计时，单实例 Mutex 无法跨打包隔离。

## 历史方案

`docs/design-docs/archive/总体设计.md` 是最初方案（WinUI3、.NET 8、旧目录结构），与实际 WPF 代码不一致，仅作历史记录保留，以代码和本文为准。
