# AGENTS.md

.NET 10 WPF 桌面护眼软件（仿 EyeFoo / 眼睛护士）：定时提醒 + 多显示器全屏黑屏强制休息，常驻系统托盘。单应用工程 + MSIX 打包工程、无测试、无第三方依赖。

## 结构

- `EyeGuard/EyeGuard.csproj` 是应用工程，`EyeGuard.sln` 只包含它。`EyeGuard.Package/` 只放 MSIX 清单与图标，用 `tools/Pack-Msix.ps1`（dotnet publish + MakeAppx）打包，没有 wapproj。入口为 `App.xaml.cs` 的 `OnStartup`（处理命令行参数、单实例后手动创建 `MainWindow`，没有 `StartupUri`）。
- `MainWindow.xaml.cs` 是唯一的编排层（无 DI、无 MVVM 框架）：手动 `new TimerManager / ScreenController / FullscreenDetector / IdleDetector / TrayIcon`，所有事件在 `InitializeEventHandlers()` 挂接。改行为通常从这里入手。
- `Core/AutoStart/`：开机启动抽象。绿色版 `RegistryAutoStartProvider` 写 HKCU Run，MSIX 版 `PackagedStartupTaskProvider` 调 `StartupTask`，由 `AutoStartProviderFactory` 按是否运行在包内选择。
- `Core/TimerManager.cs`：UI 线程 `DispatcherTimer` 倒计时与暂停状态机，按 `UtcNow` 截止时间计算剩余秒数；区分用户暂停、限时暂停（`PauseFor`）、全屏暂停和离开暂停。事件：`TimeUpdated` / `TimeWarning` / `TimerElapsed` / `StateChanged`。
- `Core/ScreenController.cs` 全屏黑屏，`Core/FullscreenDetector.cs` 判断前台全屏程序（窗口几何 + `SHQueryUserNotificationState`），`Core/IdleDetector.cs` 通过 `GetLastInputInfo` 检测空闲。
- `Core/AppSettings.cs`：用户设置持久化到 `%APPDATA%\EyeGuard\settings.json`，字段包括提醒间隔、休息时长、提前提醒、`PauseOnFullscreen`（全屏期间不打扰）、`PauseOnIdle`（离开/锁屏/休眠自动暂停）、`IdleThresholdMinutes`（空闲判定分钟数）。主窗口内有设置面板与 20-20-20 预设。
- `WarningWindow`：提前提醒，带倒计时与“立即休息 / 推迟 3、5、8 分钟”。`ExitConfirmationWindow`：退出选项（立即退出 / 临时退出 10、15、20 分钟或 1 小时，默认选中 1 小时）。
- `EyeGuard/docs/总体设计.md` 是最初方案（写的是 WinUI3 与设置界面），与实际 WPF 代码不一致，以代码为准。

## 命令（在仓库根执行）

- 构建/验证：`dotnet build EyeGuard/EyeGuard.csproj`（需要 .NET 10 SDK；`global.json` 会阻止旧 SDK）
- 运行：`dotnet run --project EyeGuard/EyeGuard.csproj`。程序启动后立即隐藏、只驻留托盘，看不到窗口是正常现象，从托盘图标打开。
- 无测试 / lint / 格式化脚本，`dotnet test` 无事可做。
- 发布：绿色版 `dotnet publish EyeGuard/EyeGuard.csproj -c Release -p:PublishProfile=PortableSelfContained`（自包含、文件夹发布）；MSIX 用 `powershell -NoProfile -ExecutionPolicy Bypass -File tools\Pack-Msix.ps1`。详见 `打包.md` 与 `EyeGuard/docs/打包分发方案.md`。

## 易踩的坑

- `AssemblyName` 是 `EyeGuard`，产物为 `bin/Debug/net10.0-windows10.0.19041.0/EyeGuard.exe` / `.dll`，与 `EyeGuard/.vscode/launch.json` 一致。
- WPF 与 WinForms 同时启用：窗口、`MessageBox` 用 `System.Windows.*`；托盘 `NotifyIcon`、`Screen.AllScreens`、`SystemEvents` 用 `System.Windows.Forms.*` / `Microsoft.Win32.*`。同一文件混用时必须写全名（如 `ScreenController.cs` 中的 `System.Windows.Application`、`System.Windows.Media.Brushes`）。
- 线程模型：`TimerManager`、`ScreenController`、倒计时窗口、全屏/空闲监控都用 `DispatcherTimer`（UI 线程）；`SystemEvents` 回调通过 `Dispatcher.BeginInvoke` 切回 UI 线程。
- 隐含契约：倒计时到点后 `TimerManager` 把剩余时间重置为间隔并置为用户暂停，`ScreenController.StartBlackout` 开始黑屏，重新计时依赖 `ScreenController.BlackoutEnded → _timerManager.Start()`。全屏/空闲/锁屏暂停只记录独立状态位，不覆盖用户暂停；恢复时需所有暂停位都解除。改任一侧都要兼顾另一侧。
- 黑屏按 `Screen.AllScreens` 为每个显示器手建无边框 `Topmost` `Window`，用 `SetWindowPos` 按 `screen.Bounds` 物理像素定位（`app.manifest` 声明 PerMonitorV2），不要改回直接赋 WPF `Left/Top/Width/Height`。多显示器是本项目存在的理由（EyeFoo 不支持），不要简化成单屏实现。
- 主窗口 `OnClosing` 取消关闭并 `Hide()`；真正退出只有 `Application.Current.Shutdown()`（`ExitConfirmationWindow` 的“完全退出”）。`ScreenController.Dispose()` 不会触发 `BlackoutEnded`。
- 全屏语音提醒功能已按负责人决策移除，不要再恢复 `VoiceReminderPlayer` / 内嵌 wav；全屏行为由 `AppSettings.PauseOnFullscreen` 控制。
- `.github/workflows/` 下是 `build.yml` / `release.yml` / `store-msix.yml`，没有测试任务；发布验证以本地 `dotnet build` 为准。

## 约定

- 代码注释与 UI 文案用中文，标识符保持英文。以 `.editorconfig` 为准：CRLF、4 空格、私有字段 `_camelCase`、常量 PascalCase、仅在类型明显时用 `var`。
- 文件编码一律 **UTF-8 无 BOM**（`.editorconfig` 的 `charset = utf-8`），不要 Windows 默认的「UTF-8 with BOM」，也不要 GBK/ANSI：写 `.editorconfig` 禁用 `utf-8-bom`；VS 模板（`Add > New Item`）与 `dotnet new` / MSBuild 生成的 `*.csproj`、`*.sln` 常自带 BOM，发现即去掉（只删文件头 `EF BB BF` 三字节，其余字节不动），新增/改动文件提交前确认过。
- 依赖走 NuGet；Win32 调用优先 `Vanara.PInvoke`（目前项目无任何第三方包）。
- 无 MVVM 框架，ViewModel 即 code-behind，优先使用双向数据绑定。
