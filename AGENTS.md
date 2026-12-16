# AGENTS.md

## 项目目标

.NET 10 WPF 桌面护眼软件（“眼睛小护士”）：定时提醒 + 多显示器全屏黑屏强制休息，常驻系统托盘。单应用工程 + MSIX 打包工程，无测试、无第三方依赖。分发渠道为绿色便携版与 MSIX（微软商店）。

## 长期规则

- 构建/验证：`dotnet build EyeGuard/EyeGuard.csproj`（需要 .NET 10 SDK，`global.json` 会阻止旧 SDK）。运行：`dotnet run --project EyeGuard/EyeGuard.csproj`；启动后只驻留托盘、看不到窗口是正常现象。无测试 / lint / 格式化脚本，`dotnet test` 无事可做。
- 改行为前先读 [ARCHITECTURE.md](ARCHITECTURE.md)。多显示器黑屏实现、`TimerManager` 与 `ScreenController` 的协作契约不可破坏；不要恢复已移除的全屏语音提醒。
- 代码注释与 UI 文案用中文，标识符保持英文。遵循 `.editorconfig`：CRLF、4 空格、私有字段 `_camelCase`、常量 PascalCase、仅在类型明显时用 `var`。
- 文件编码一律 **UTF-8 无 BOM**（`charset = utf-8`），不要 UTF-8 with BOM 或 GBK/ANSI；发现模板或 MSBuild 生成的 `*.csproj` / `*.sln` 带 BOM 时只删除文件头 `EF BB BF` 三字节。
- 依赖走 NuGet；Win32 调用优先 `Vanara.PInvoke`（目前项目无任何第三方包）。无 MVVM 框架，ViewModel 即 code-behind，优先使用双向数据绑定。
- 发布：绿色版 `dotnet publish EyeGuard/EyeGuard.csproj -c Release -p:PublishProfile=PortableSelfContained`；MSIX 用 `powershell -NoProfile -ExecutionPolicy Bypass -File tools\Pack-Msix.ps1`。

## 已有资料位置

- 系统架构、模块职责、线程模型与易踩的坑：[ARCHITECTURE.md](ARCHITECTURE.md)
- 项目简介与下载说明：[README.md](README.md)
- 打包、发布、MSIX 侧载与商店上架：[docs/design-docs/打包.md](docs/design-docs/打包.md)
- 历史设计文档（原文保留，仅供追溯）：
  - [docs/design-docs/archive/打包分发方案.md](docs/design-docs/archive/打包分发方案.md)
  - [docs/design-docs/archive/总体设计.md](docs/design-docs/archive/总体设计.md)
- 待办事项：[docs/exec-plans/待办事项.md](docs/exec-plans/待办事项.md)
- 已完成的代码审查计划：[docs/exec-plans/completed/2026-12-15-代码审查执行计划.md](docs/exec-plans/completed/2026-12-15-代码审查执行计划.md)
- 商店文案与素材：[docs/store/商店信息.md](docs/store/商店信息.md)
- 通用参考资料（图像、语音服务，原文保留）：`docs/references/AIGC/`

## 按任务先读

- 修改核心行为（计时、黑屏、全屏/空闲检测、托盘交互）：先读 [ARCHITECTURE.md](ARCHITECTURE.md)，再看对应 `EyeGuard/Core/`、`EyeGuard/UI/` 与 `MainWindow.xaml.cs`。
- 打包、发布、上架：读 [docs/design-docs/打包.md](docs/design-docs/打包.md) 与 [docs/store/商店信息.md](docs/store/商店信息.md)，待办进度看 [docs/exec-plans/待办事项.md](docs/exec-plans/待办事项.md)。
- 继续历史审查事项：读 [docs/exec-plans/completed/2026-12-15-代码审查执行计划.md](docs/exec-plans/completed/2026-12-15-代码审查执行计划.md)。
- 需要生成图标或语音相关参考：查 `docs/references/AIGC/`，仅作通用资料，不代表当前产品功能。

## 后续文档存放约定

- `docs/product-specs/`：产品需求、用户流程、验收条件（计划位置，按需创建）。
- `docs/design-docs/`：技术设计、方案取舍及其依据；历史或被取代的方案放 `docs/design-docs/archive/`，原文保持原样并注明来源。
- `docs/exec-plans/`：任务清单与执行计划；进行中放 `docs/exec-plans/active/`（计划位置），已完成放 `docs/exec-plans/completed/`，统一待办放 `docs/exec-plans/待办事项.md`。
- `docs/ui-demo/`：UI Demo、原型、界面设计稿（计划位置）；真实商店截图仍放 `docs/store/`，避免重复。
- `docs/handoffs/`：会话交接记录，命名 `YYYY-MM-DD-主题.md`（计划位置），记录本次改动、未决问题与下一步；`.workbuddy/memory/` 保留为工具私有记忆，不作为正式交接位置。
- `docs/references/`：原始参考资料，文件保持原样，整理结果注明来源。
- `docs/generated/`：自动生成的文档或 schema（当前不适用，需要时再建）。
- `docs/store/`：商店文案与素材，与 `tools/Generate-AppxAssets.ps1` 的输出路径保持一致。
- 只链接真实存在的文件；未创建的位置只写代码路径，不写成 Markdown 链接，也不要提前创建大量空文件。
