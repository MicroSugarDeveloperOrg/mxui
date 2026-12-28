# Apple 原生渲染测试

两个测试工程通过原生应用宿主初始化 AppKit 或 UIKit，然后运行共用的 CoreText、Quartz 和像素断言。新增断言时，在 `../Shared/AppleRenderTestProgram.cs` 中注册测试方法。

使用 Xcode 27.2 时，先确认 `dotnet --version` 为 `10.0.404`，再运行 `dotnet workload install ios macos --version 10.0.404`。该工作负载集提供 Xcode 27.2 对应的 .NET 10 Apple SDK `27.2.10000`。切换 Apple 工作负载版本后，在干净检出中构建或清理旧构建产物。 [官方发布说明](https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode27.2.10000)

在仓库根目录构建并运行 macOS ARM64 测试。

```sh
dotnet build Source/Tests/macOS.Render.Tests -c Release -r osx-arm64
Binary/test/macOS.Render.Tests/Release/net10.0-macos/osx-arm64/macOS.Render.Tests.app/Contents/MacOS/macOS.Render.Tests
```

在已启动的 iOS ARM64 模拟器上运行测试。若同时启动多个模拟器，将 `booted` 换成目标设备的 UDID。

```sh
dotnet build Source/Tests/iOS.Render.Tests -c Release -r iossimulator-arm64
xcrun simctl install booted Binary/test/iOS.Render.Tests/Release/net10.0-ios/iossimulator-arm64/iOS.Render.Tests.app
xcrun simctl launch --console-pty booted com.microsugar.mxui.iosrendertests
```

两个宿主均逐条打印结果并在汇总后退出。macOS 与 iOS 的汇总均应显示 `0 failed`。自动化应检查汇总及失败行，因为 `simctl launch` 的退出状态只确认启动结果。
