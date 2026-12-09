# eye-guard

眼睛小护士：一个提醒长期伏案的电脑使用者保护眼睛的小工具。

## 功能

- 按固定间隔提醒休息，到点后强制全屏黑屏 1 分钟。
- 支持多显示器，每块屏幕独立黑屏。
- 常驻系统托盘，可随时暂停、推迟或立即休息。
- 支持开机启动（绿色版写 HKCU Run，MSIX 版使用 StartupTask）。
- 无广告、无联网、无数据采集。

## 下载与安装

- **绿色版**：下载 `眼睛小护士-v*-win-x64.zip`，解压后双击 `EyeGuard.exe`。
  - 首次运行可能触发 SmartScreen，选择“更多信息 → 仍要运行”。
  - 移动软件时请整体移动文件夹。
  - 开机启动：托盘菜单勾选“开机启动”，或双击 `设置开机启动.cmd`。
  - 取消开机启动：托盘菜单取消勾选，或双击 `取消开机启动.cmd`。
- **微软商店版**：搜索“眼睛小护士”安装（上架准备中）。

## 开发

需要 **.NET 10 SDK**（`global.json` 固定主版本，SDK 9 无法构建）。

```powershell
dotnet build EyeGuard/EyeGuard.csproj
dotnet run --project EyeGuard/EyeGuard.csproj
```

程序启动后不显示主窗口，只驻留托盘，这是正常现象。

打包与分发说明见 [打包.md](打包.md)，发布方案见 [EyeGuard/docs/打包分发方案.md](EyeGuard/docs/打包分发方案.md)。

## 系统要求

Windows 10 1809 或更高版本（x64）。绿色版自带 .NET 10 运行时。
