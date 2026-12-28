# 参与 Mxui

## 报告问题

先搜一下有没有相同的问题。新问题请写明：

- Mxui 的版本、平台、系统版本，用的是软件绘制还是 GPU。
- 能重现的最小代码，或者从模板开始的步骤。
- 期望什么，实际怎样。画面问题附截图，崩溃附完整的异常和调用栈。

安全问题不要公开发，见 [SECURITY.md](SECURITY.md)。

## 编译

需要 .NET SDK 11，要编译的平台再装对应的 workload。

```powershell
git clone https://github.com/MicroSugarDeveloperOrg/mxui.git
cd mxui
./Scripts/build-platform-solution.ps1 -HostName Windows
```

`-HostName` 可以是 `Windows`、`Linux` 或 `Apple`，只编译这台电脑能编译的工程。

## 测试

```powershell
dotnet test Source/Tests/Core.ContractTests -c Release
```

改了某个平台，再跑对应的 `Source/Tests/<平台>.ContractTests` 和 `<平台>.Render.Tests`。没有显示器或 GPU 时，部分测试会报告条件不足，不算失败。

## 提交改动

- 新的公开接口、行为变化和较大的改动，先开 issue 讨论再写。
- 语义有疑问时，与 WPF 一致；WPF 和 Avalonia 不同时，说明选了哪个和原因。
- 每个修正带一个修改前会失败的测试。画面和动画的问题，附真实窗口的截图或录像。
- 从 1.0 起公开接口不能破坏兼容，构建时会检查。
- 一次提交只做一件事，不要顺手改格式。

提交即表示同意以 [MIT 许可](LICENSE)发布你的改动。
