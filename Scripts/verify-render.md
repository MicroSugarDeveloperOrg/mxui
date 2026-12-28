# Render 自动验证入口

在仓库根目录的 PowerShell 中运行：

```powershell
./Scripts/verify-render.ps1
```

支持 PowerShell 5.1 或更高版本；跨平台使用 `pwsh`。需要项目要求的 .NET SDK、Node.js，以及已经还原的包。
默认不联网还原、不安装工作负载、不启动原生示例或浏览器。

本轮已在 PowerShell 7 实跑。当前主机的 Windows PowerShell 5.1 执行策略禁止启动脚本，未修改该策略，
因此 5.1 的实际运行兼容性尚未验证。

默认依次执行：

1. `Core.ContractTests` 全量契约测试。
2. `WinForms.Render.Tests` 全量离屏与宿主测试，仅 Windows 执行。
3. 自动发现 `Source/Tests/Wasm.Render.Tests/*.test.mjs` 中所有普通 Node 契约。
4. `browser-*.test.mjs` 逐项记录为跳过，需要独立真实浏览器门禁；字形像素矩阵由 `wasm-text-pixels` 严格执行。

Node 文件各用独立 Node 进程运行，通过 `node:test` 执行，并生成 TAP 结果；不依赖额外 npm 包。
.NET 测试正常构建后运行，输出 TRX。脚本会检查测试数与结果，命令退出码为零但没有有效测试结果也不会标为通过。

## 可选操作

```powershell
# 允许 dotnet 对选中项目执行正常还原（需要可用的包源）
./Scripts/verify-render.ps1 -Restore

# 测试后编译 Wasm Bridge；不启动浏览器
./Scripts/verify-render.ps1 -BuildBridges Wasm

# 在 PowerShell 中传入多个 Bridge
./Scripts/verify-render.ps1 -BuildBridges @('WinForms', 'GTK', 'GTK4')

# 全部八个 Bridge，需要相应 SDK/工作负载和依赖
./Scripts/verify-render.ps1 -BuildBridges All

# 明确跳过 WinForms，或选择 Release
./Scripts/verify-render.ps1 -SkipWinForms -Configuration Release

# CI 使用此选项禁用 SourceLink；该设置会记录到 JSON 汇总
./Scripts/verify-render.ps1 -Restore -DisableSourceLink
```

可选 Bridge：WinForms、Android、iOS、macOS、WinUI、GTK、GTK4、Wasm。编译包含项目依赖，不通过跳过
依赖构建来掩盖过期程序集。全部操作串行执行（MSBuild `-m:1`），不会构建整个解决方案。
非 Windows 自动跳过 WinForms 测试；显式选择的平台编译不会因平台或工具缺失被静默跳过，而会报告失败。
不要同时在 Visual Studio 或另一个终端构建同一仓库，共享输出目录仍可能发生文件锁冲突。

## 结果与退出码

每次运行生成独立的 `TestResults/render-validation/<时间戳>-<唯一后缀>/`，该目录已被 Git 忽略。
使用 `-ResultsRoot <目录>` 可更改父目录；相对路径以仓库根目录为基准，脚本可从任意当前目录启动。

- 每个步骤的完整 `.log`。
- 两组 .NET 测试的 `.trx`（执行成功并生成结果时）。
- `summary.json`：步骤 Passed/Failed/Skipped、命令参数、退出码、耗时、测试计数、日志路径和待实机验收项。

一个步骤失败后仍执行后续步骤，最后统一报告。缺少 dotnet/Node、包未还原、构建/测试失败或无有效测试结果
都会使脚本退出 `1`；选中的自动检查全部通过时退出 `0`。退出 `0` 可能包含明确的跳过项，必须结合汇总查看。
参数错误或无法创建报告目录会直接报错，可能无法生成报告。

`automaticChecksPassed` 只描述本次选中的自动检查。原生窗口、设备、真实浏览器的视觉、DPI、隐藏恢复、
原生故障注入及长期资源行为不会由此入口标记为通过，仍列于 `runtimeVerificationPending`。
详细边界见[资源生命周期规则](../Source/Core/Render/IMAGE_RESOURCE_LIFETIME.md)。

## CI 接入

`.github/workflows/ci.yml` 的 Linux core 与 Windows windows 任务调用同一个入口。
Linux 使用 Release，Windows 使用默认 Debug；两者都允许还原并禁用 SourceLink。
Windows 安装 Node 后也会执行 Core 与全部普通 Wasm Node 契约，WinForms 仍只在 Windows 执行。

无论验证步骤成功或失败，后续上传步骤都会尝试上传整个结果目录，artifact 名称分别为
`render-validation-linux` 和 `render-validation-windows`，包含日志、TRX、summary.json。
如果在工具准备阶段失败、尚未产生报告，上传步骤会提示缺少文件，不会生成虚假的验证结果。

GTK 原生 Cairo 测试继续使用独立 Linux 任务。`verify-bridge-builds.mjs` 自动发现桥接工程，按 Linux/Wasm、Windows/Android、Apple 宿主分组编译；未知平台族会失败，不能静默漏验。
`verify-singleproject-delivery.mjs` 在 Windows/macOS 从新打包的 SDK 和模板创建独立工程，构建 Debug/Release 非 AOT，并等待主视图在原生宿主中实际绘制；启动后还必须继续存活。框架库使用源码引用；这不代表已发布 NuGet 库的交付验收。
这次接入不代表 GitHub 托管运行已经通过，仍需提交后以实际 Actions 运行结果为准。
