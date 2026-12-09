# AGENTS.md

.NET 8 WPF 桌面护眼软件（仿 EyeFoo / 眼睛护士）：定时提醒 + 多显示器全屏黑屏强制休息，常驻系统托盘。单工程、无测试、无第三方依赖。

## 结构

- `EyeGuard/EyeGuard.csproj` 是唯一工程，`EyeGuard.sln` 只包含它。入口为 `App.xaml`（`StartupUri="MainWindow.xaml"`）。
- `MainWindow.xaml.cs` 是唯一的编排层（无 DI、无 MVVM 框架）：手动 `new TimerManager / ScreenController / TrayIcon`，所有事件在 `InitializeEventHandlers()` 挂接。改行为通常从这里入手。
- `Core/TimerManager.cs` 倒计时（`TimeUpdated` / `TimeWarning` / `TimerElapsed`），`Core/ScreenController.cs` 全屏黑屏，`Core/AppSettings.cs` 集中常量（黑屏 60 秒、间隔 60 分钟、提前警告 1 分钟）。无配置持久化，改参数直接改常量。
- `WarningWindow`：提前 1 分钟提醒，带倒计时与“立即休息 / 推迟 3、5、8 分钟”。`ExitConfirmationWindow`：退出选项（立即退出 / 临时退出 10、15、20 分钟或 1 小时）。
- `EyeGuard/docs/总体设计.md` 是最初方案（写的是 WinUI3 与设置界面），与实际 WPF 代码不一致，以代码为准。

## 命令（在仓库根执行）

- 构建/验证：`dotnet build EyeGuard/EyeGuard.csproj`（当前基线为 0 警告 0 错误）
- 运行：`dotnet run --project EyeGuard/EyeGuard.csproj`。程序启动后立即隐藏、只驻留托盘，看不到窗口是正常现象，从托盘图标打开。
- 无测试 / lint / 格式化脚本，`dotnet test` 无事可做。
- 发布：`dotnet publish EyeGuard/EyeGuard.csproj`，或按 `打包.md` 用 VS 发布（当前用 ClickOnce，MSIX 未验证成功）。仓库中不存在 `Properties/PublishProfiles`。

## 易踩的坑

- `AssemblyName` 是 `眼睛卫士`，产物为 `bin/Debug/net8.0-windows/眼睛卫士.exe` / `.dll`，不是 `EyeGuard.exe`。`EyeGuard/.vscode/launch.json` 仍指向 `EyeGuard.dll`，用 VS Code 调试前需改成 `眼睛卫士.dll` 或直接运行 exe。
- WPF 与 WinForms 同时启用：窗口、`MessageBox` 用 `System.Windows.*`；托盘 `NotifyIcon`、`Screen.AllScreens` 用 `System.Windows.Forms.*`。同一文件混用时必须写全名（见 `ScreenController.cs` 中的 `System.Windows.Media.Brushes`）。
- 线程模型：`TimerManager` 用 `System.Timers.Timer`（后台线程），其回调里更新 UI 必须 `Dispatcher.Invoke(...)`；`ScreenController` 与两个倒计时窗口用 `DispatcherTimer`（UI 线程）。
- 隐含契约：到点触发 `TimerElapsed` 后 `TimerManager` 自行 `Pause()` + `Reset()`，重新计时依赖 `ScreenController.BlackoutEnded → _timerManager.Start()`。改任一侧都要兼顾另一侧。
- 黑屏按 `Screen.AllScreens` 为每个显示器手建无边框 `Topmost` `Window`，用 `screen.Bounds` 定位，未做 DPI 缩放。多显示器是本项目存在的理由（EyeFoo 不支持），不要简化成单屏实现。
- 主窗口 `OnClosing` 取消关闭并 `Hide()`；真正退出只有 `Application.Current.Shutdown()`（`ExitConfirmationWindow` 的“完全退出”）。
- `.github/workflows/dotnet-desktop.yml` 是未修改的 VS 模板（占位 `Solution_Name` / WAP 路径、跑 `dotnet test`），不适用于本仓库，不要把 CI 当构建验证依据。

## 约定

- 代码注释与 UI 文案用中文，标识符保持英文。以 `.editorconfig` 为准：CRLF、4 空格、私有字段 `_camelCase`、常量 PascalCase、仅在类型明显时用 `var`。
- 文件编码一律 **UTF-8 无 BOM**（`.editorconfig` 的 `charset = utf-8`），不要 Windows 默认的「UTF-8 with BOM」，也不要 GBK/ANSI：写 `.editorconfig` 禁用 `utf-8-bom`；VS 模板（`Add > New Item`）与 `dotnet new` / MSBuild 生成的 `*.csproj`、`*.sln` 常自带 BOM，发现即去掉（只删文件头 `EF BB BF` 三字节，其余字节不动），新增/改动文件提交前确认过。
- 依赖走 NuGet；Win32 调用优先 `Vanara.PInvoke`（目前项目无任何第三方包）。
- 无 MVVM 框架，ViewModel 即 code-behind，优先使用双向数据绑定。
