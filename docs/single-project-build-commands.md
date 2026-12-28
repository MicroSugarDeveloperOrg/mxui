# 单工程示例的编译、运行与发布命令

本文列出 `Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj` 在各平台的编译、运行、发布和 AOT 命令，启动内容是完整 Gallery。使用 `Mxui.Sdk` 的单工程应用可以套用同样的参数。以下命令在仓库根目录执行，路径均相对于仓库；PowerShell、bash、zsh 均可执行单行 `dotnet` 命令。

命令清单不等于平台支持矩阵。某个平台、架构或 AOT 组合能否使用，以实际的发布结果和目标设备上的运行为准。

## 1. 目标、模式及环境

| 参数 | 取值／作用 |
| --- | --- |
| `MxuiPlatform` | `WinForms`、`WinUI`、`GTK3`、`GTK4`、`Android`、`iOS`、`macOS`、`Wasm`、`HarmonyOS` |
| `MxuiRenderMode` | `Software`、`NativeGpu`、`SkiaSoftware`、`SkiaGpu`；Wasm 另有 `Dom` |
| `MxuiArchitecture` | Windows 桌面目标使用 `x64`、`x86`、`arm64`；需与 RID 一致 |
| `RuntimeIdentifier`／`-r` | 发布目标操作系统与架构，如 `win-x64`、`linux-x64`、`android-arm64`、`ios-arm64`、`osx-arm64` |
| `MxuiEnableVulkan=true` | 额外接入 Vulkan；不是 `MxuiRenderMode` 的取值，不替换 2D 模式 |
| `MxuiWasmCompilation` | Wasm 编译策略：默认 `Interpreter`、`MonoAot`、实验性的 `NativeAotLlvm`；须在 SDK 导入前选择，见第 8 节 |
| `Configuration`／`-c` | 开发 `Debug`、发布 `Release` |

Wasm 中 `Software` 对应 Canvas2D，`NativeGpu` 对应 WebGL2，`SkiaSoftware` 用 CPU Skia 绘制并以 Canvas2D 呈现，`SkiaGpu` 对应 CanvasKit。选择 `SkiaSoftware` 时需要 `wasm-tools`，解释器发布也会链接 SkiaSharp 和 HarfBuzzSharp 的 Wasm 原生库。GPU 模式不会因为设置 AOT 自动改成软件模式。

SingleProjectSample 默认使用 .NET 10 TFM。`global.json` 允许较新的 SDK，可用 `dotnet --info` 和 `dotnet workload list` 确认实际 SDK 与已安装的 workload。Apple 平台还需要核对 `xcodebuild -version`，并选择与 Xcode 匹配的 workload。使用 Xcode 27.2 和对应的 .NET 11 Apple workload 时，给下文的 iOS 与 macOS 命令加上 `-p:MxuiTargetFramework=net11.0`。使用默认 .NET 10 目标时，按已安装的 Apple workload 选择其要求的 Xcode 版本。

| 构建／运行目标 | 环境 |
| --- | --- |
| WinForms／WinUI | Windows；相应 Windows SDK、WinUI 构建工具；桌面 NativeAOT 另需 C++ 编译工具 |
| GTK3／GTK4 | Windows、Linux 或 macOS；运行时需匹配 GTK 原生库；NativeAOT 在目标 OS 上构建并准备原生工具链 |
| Android | Android workload、JDK、Android SDK；安装／运行另需设备或模拟器 |
| iOS | macOS、Xcode、iOS workload；真机发布需签名和 provisioning profile |
| macOS | macOS、Xcode、macOS workload；分发签名与公证另行配置 |
| HarmonyOS | 托管编译无额外要求；NativeAOT 需 `OHOS_NDK_HOME`，HAP 打包需 `OHOS_CLT_HOME`，安装另需设备或模拟器 |
| Wasm | `wasm-tools` workload；运行需 HTTP 服务和浏览器，AOT 使用对应 WebAssembly 工具链 |

按需要安装 workload，不必全部安装：

```sh
dotnet workload install wasm-tools
dotnet workload install android
# 以下两项在 Mac 上执行：
dotnet workload install ios
dotnet workload install macos
```

不要向整个 `Microsugar.Mxui.slnx` 传单一平台的 RID／AOT 参数。以下命令均面向单工程，由 SDK 选择对应平台引用。

## 2. 开发编译

`dotnet build` 默认会还原。单独还原时，请保持平台、模式、配置和架构参数与后续 `build --no-restore` 一致。

```sh
# WinForms：x64 软件，x86 原生 GPU
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x86 -p:MxuiRenderMode=NativeGpu

# WinUI：x64；x86 时将 MxuiArchitecture 改为 x86
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=WinUI -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software

# GTK3／GTK4：按当前 OS 构建，运行需要对应原生库
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=GTK3 -p:MxuiRenderMode=Software
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=GTK4 -p:MxuiRenderMode=Software

# Android：真机 arm64，常见 x64 模拟器使用 android-x64
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=Android -p:MxuiRenderMode=Software -r android-arm64

# iOS：Apple Silicon 模拟器；Intel Mac 改为 iossimulator-x64
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=iOS -p:MxuiRenderMode=Software -r iossimulator-arm64

# macOS：Apple Silicon；Intel Mac 改为 osx-x64
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=macOS -p:MxuiRenderMode=Software -r osx-arm64

# HarmonyOS：托管编译，只支持 Software 与 NativeGpu
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=HarmonyOS -p:MxuiRenderMode=NativeGpu

# Wasm 三种模式
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=Wasm -p:MxuiRenderMode=Software
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=Wasm -p:MxuiRenderMode=NativeGpu
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Debug -p:MxuiPlatform=Wasm -p:MxuiRenderMode=SkiaGpu
```

非 Wasm 目标需要切换 Skia 软件／GPU 时，把同一命令中的 `MxuiRenderMode` 替换为 `SkiaSoftware`／`SkiaGpu`。硬件、驱动及平台支持仍须满足对应后端要求。

Skia 与 Vulkan 的平台桥在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库。本示例引用框架源码，选择 `SkiaSoftware`、`SkiaGpu` 或 Vulkan 时，还要用 `-p:MxuiExtensionsSourceRoot=<路径>` 指定该仓库的检出目录，否则报告 `MXUISDK041`。Wasm 的 `SkiaGpu` 不需要。

VS 也可使用组合目标，例如：

```sh
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -p:Platform=WinUI-x86-SkiaGpu
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -p:Platform=Wasm-NativeGpu
```

**不要同时传入相互矛盾的 `Platform` 与 `MxuiPlatform`／`MxuiRenderMode`。** 在命令行中按上面的独立属性方式选择即可；未指定 `Platform` 时，命令行默认值不覆盖目标选择。

额外接入 Vulkan 的例子：

```sh
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=NativeGpu -p:MxuiEnableVulkan=true
```

这是 Vulkan 模块接入，不代表每个 Gallery 页面都会使用 Vulkan，也不取消该模块的平台能力检查。

## 3. 运行

桌面与 Wasm 开发运行使用项目的 SDK `Run` 目标：

```sh
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -t:Run -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -t:Run -p:MxuiPlatform=GTK3 -p:MxuiRenderMode=Software
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -t:Run -p:MxuiPlatform=Wasm -p:MxuiRenderMode=SkiaGpu
```

Android 安装并启动交给 Android SDK；先启动设备或模拟器，再执行：

```sh
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -t:Run -p:MxuiPlatform=Android -p:MxuiRenderMode=Software -r android-x64
```

多设备时按当前 Android SDK 的设备选择参数指定目标。iOS 设备部署需按 Xcode／iOS SDK 配置签名、目标设备及安装流程，普通 `build` 不等于部署成功。浏览器命令行运行不等于 VS 的托管断点调试；按 F5 调试时使用 SDK 与 IDE 插件提供的调试桥。

## 4. 普通 Release 发布

例如 WinForms 自包含发布（保留 JIT，不是 NativeAOT）：

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -r win-x64 --self-contained true -o Binary/publish/SingleProject/WinForms/x64/Software
```

Linux GTK4 自包含发布：

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=GTK4 -p:MxuiRenderMode=SkiaGpu -r linux-x64 --self-contained true -o Binary/publish/SingleProject/GTK4/linux-x64/SkiaGpu
```

Wasm 非 AOT 发布：

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiRenderMode=Software -p:RunAOTCompilation=false -o Binary/publish/SingleProject/Wasm/Software
```

部署实际生成的浏览器应用目录／静态资源，并通过 HTTP 服务访问；不要双击 HTML 或只拷贝托管 DLL。按生成的目录结构保留 `.wasm`、启动脚本与框架资源。

### 安装或更新 Linux 启动器图标

发布目录带有 `.desktop` 和产品 PNG。在目标 Linux 用户的会话中运行脚本即可安装到应用菜单。

```sh
publish_dir=Binary/publish/SingleProject/GTK4/linux-x64/SkiaGpu
app_id=com.microsugar.singleproject
python3 Scripts/install-linux-desktop-icon.py \
  --app-id "$app_id" \
  --desktop "$publish_dir/share/applications/$app_id.desktop" \
  --exec "$publish_dir/SingleProjectSample" \
  --icon "$publish_dir/share/icons/hicolor/256x256/apps/mxui-app.png"
```

给已有应用换图标时，只传 `--app-id` 和 `--icon`。脚本会优先读取用户入口，再查找系统入口，将变更写入当前用户的 XDG 数据目录，并保留原启动参数、翻译及右键菜单动作。没有现成入口时，使用 `--name` 和 `--exec` 创建。图标支持 PNG、SVG 和 XPM。

Wayland 下，`--app-id` 要和程序上报的运行时 ID 一致。Mxui 应用可以在平台入口调用 `UseGTK("com.example.MyApp")` 或 `UseGTK4("com.example.MyApp")` 设置。分发包可将同一套桌面入口和图标安装到系统目录。 [Desktop Entry 规范](https://specifications.freedesktop.org/desktop-entry/latest-single/)

## 5. AOT 发布：区分编译方式

| 目标 | 参数与限制 |
| --- | --- |
| WinUI | 桌面 NativeAOT：`MxuiPublishNativeAot=true`；还需 Windows 原生工具链及依赖的裁剪／WinRT 投影支持 |
| GTK3／GTK4 | 完整 Gallery 单工程使用 `MxuiPublishNativeAot=true`。GtkSharp／GObject 绑定及引用包须满足裁剪和 AOT 要求 |
| macOS／iOS | Apple SDK NativeAOT：`PublishAot=true`；在 Mac 上执行 `publish`，真机需签名；此处 macOS 是 AppKit `net10.0-macos`，不是 Mac Catalyst |
| Android | 本项目 `net10.0-android` 的 Mono AOT：`RunAOTCompilation=true`，不要套用 .NET 11 Android NativeAOT 的说明 |
| Wasm | WebAssembly AOT：`RunAOTCompilation=true`，不是桌面 `PublishAot` |
| WinForms | .NET SDK 目前对 WinForms 裁剪有明确限制，不能把 `PublishAot=true` 视为受支持的一键发布；下方给出 R2R 替代命令 |

以下为各平台的 AOT 发布命令。AOT 编译方式与 Software／GPU 绘制模式是两个独立维度。

### WinUI NativeAOT（Windows，x64）

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=WinUI -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -p:MxuiTargetFramework=net10.0 -r win-x64 -p:MxuiPublishNativeAot=true -o Binary/publish/SingleProject/WinUI/win-x64/Software-AOT-net10
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=WinUI -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -p:MxuiTargetFramework=net11.0 -r win-x64 -p:MxuiPublishNativeAot=true -o Binary/publish/SingleProject/WinUI/win-x64/Software-AOT-net11
```

该参数只在 WinUI Gallery 应用内设置 `PublishAot`，使 .NET Standard 源码依赖按常规托管库还原。构建 .NET 11 目标需使用 .NET 11 SDK。

可将模式替换为 `NativeGpu`／`SkiaSoftware`／`SkiaGpu`；架构切换时同时修改 `MxuiArchitecture` 和 RID，依所用 .NET NativeAOT 工具链的架构支持范围发布，不把开发模式 x86 构建通过当作 x86 NativeAOT 已支持。

### GTK3／GTK4 NativeAOT（在对应 OS 执行）

```sh
# Linux ARM64，GTK4，.NET 11
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=GTK4 -p:MxuiRenderMode=Software -p:MxuiTargetFramework=net11.0 -r linux-arm64 -p:MxuiPublishNativeAot=true -o Binary/publish/SingleProject/GTK4/linux-arm64/Software-AOT-net11

# Linux ARM64，GTK3，.NET 10
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=GTK3 -p:MxuiRenderMode=Software -p:MxuiTargetFramework=net10.0 -r linux-arm64 -p:MxuiPublishNativeAot=true -o Binary/publish/SingleProject/GTK3/linux-arm64/Software-AOT-net10
```

GTK3／GTK4 和 `net10.0`／`net11.0` 可以分别切换，SDK、RID、主机原生工具链和 GTK 原生库须相互匹配。完整 Gallery 使用 `MxuiPublishNativeAot` 将 `PublishAot` 限定在可执行项目，全局传入 `-p:PublishAot=true` 会向 .NET Standard 项目引用传播并触发 `NETSDK1207`。在对应操作系统执行发布。macOS 上的 GTK 使用 `osx-arm64` 或 `osx-x64`，AppKit 使用 `MxuiPlatform=macOS`。

### Android Mono AOT（.NET 10，真机 arm64）

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=Android -p:MxuiRenderMode=Software -r android-arm64 -p:RunAOTCompilation=true -p:AndroidEnableProfiledAot=false -o Binary/publish/SingleProject/Android/android-arm64/Software-AOT
```

`AndroidEnableProfiledAot=false` 请求非仅启动 profile 的 AOT；这仍是 Mono AOT，不是桌面 NativeAOT，也不承诺生成包完全不含 IL／运行时。保留 Android SDK 的 Release 裁剪默认值，不能同时设置 `PublishTrimmed=false` 来绕过 AOT 所需裁剪。生成签名 APK／AAB 的 keystore 参数应由本地安全配置或 CI 注入，不写入仓库。不要把 SDK 11 的 Android 运行时选择照搬到 .NET 10 TFM。

### iOS NativeAOT（Mac，真机）

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=iOS -p:MxuiRenderMode=Software -r ios-arm64 -p:PublishAot=true -p:ArchiveOnBuild=true -o Binary/publish/SingleProject/iOS/ios-arm64/Software-AOT
```

执行前在工程／本地配置中设置有效的 `CodesignKey`、`CodesignProvision` 与应用 ID；上面的命令没有代填签名身份。模拟器普通编译见第 2 节；模拟器能启动不代表真机 AOT 签名发布可用。

### macOS NativeAOT（Mac）

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=macOS -p:MxuiRenderMode=Software -r osx-arm64 -p:PublishAot=true -o Binary/publish/SingleProject/macOS/osx-arm64/Software-AOT
```

Intel 使用 `osx-x64`。AppKit 及第三方原生绑定的 AOT 可用性以所装 Apple SDK 和实际发布诊断为准；分发所需签名、公证另行执行。

### HarmonyOS NativeAOT 与 HAP

```sh
# 真机使用 arm64-v8a，x64 模拟器使用 x86_64
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -t:MxuiHarmonyOSHap -c Release -p:MxuiPlatform=HarmonyOS -p:MxuiRenderMode=NativeGpu -p:OhosAbi=arm64-v8a
```

HAP 位于 `Platforms/HarmonyOS/hap/entry/build`，默认未签名。说明见 [Mxui.Sdk 的 HarmonyOS 一节](../Source/Tools/Mxui.Sdk/README.md#harmonyos)。

### Wasm 三模式 Mono AOT

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiRenderMode=Software -p:RunAOTCompilation=true -o Binary/publish/SingleProject/Wasm/Software-AOT
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiRenderMode=NativeGpu -p:RunAOTCompilation=true -o Binary/publish/SingleProject/Wasm/WebGL2-AOT
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiRenderMode=SkiaGpu -p:RunAOTCompilation=true -o Binary/publish/SingleProject/Wasm/CanvasKit-AOT
```

AOT 通常增加首次编译时间与下载体积。发布后仍需按第 4 节使用 HTTP 服务；`Mxui.HotReload`、VS 开发启动器和跨项目编辑监听不进入 Release／AOT 发布。

### WinForms：ReadyToRun 替代

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:PublishTrimmed=false -o Binary/publish/SingleProject/WinForms/win-x64/Software-R2R
```

ReadyToRun 是预编译优化，仍保留 .NET 运行时，**不是 NativeAOT**。不推荐用 `_SuppressWinFormsTrimError` 强行绕过 SDK 检查。Mxui 的公共模块可用于 AOT，也不等于 WinForms GUI 宿主受支持。

## 6. 中间产物位置与排错

`BaseIntermediateOutputPath` 请在 `Directory.Build.props` 中设置（SDK 导入前），例如本仓库的设置：

```xml
<BaseIntermediateOutputPath>$(RepositoryDirectory).vs/Intermediate/$(MSBuildProjectName)/</BaseIntermediateOutputPath>
```

Mxui.Sdk 保留这个根目录，追加平台、模式、Vulkan（启用时）、配置和 Windows 架构。还原产物 `project.assets.json`／NuGet 导入文件使用该隔离目录，编译产物再追加 TFM／RID。不要将 `MSBuildProjectExtensionsPath` 人工指向所有目标共用的一个目录。

```sh
# 查看最终路径，不编译
dotnet msbuild Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -nologo -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -getProperty:BaseIntermediateOutputPath,MSBuildProjectExtensionsPath,IntermediateOutputPath,ProjectAssetsFile,OutputPath,PublishDir

# 查询临时中间根目录（相对于工程目录，亦可传绝对路径）
dotnet msbuild Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -nologo -p:MxuiPlatform=WinForms -p:MxuiArchitecture=x64 -p:MxuiRenderMode=Software -p:BaseIntermediateOutputPath=custom-obj/ -getProperty:MSBuildProjectExtensionsPath,IntermediateOutputPath
```

更改路径后，先对所选目标重新 `restore`／普通 `build`，不要立即使用 `--no-restore`。旧 `obj` 或 `.vs` 文件不会自动移动，也不需要删除整个仓库缓存。修改 SDK 本身时，使用 `Mxui.Sdk` NuGet 包的应用要重新打包并更新 SDK 版本；SingleProjectSample 直接导入源码 SDK，会立即使用当前修改。

没有设置 `MxuiOutputRoot` 时，示例的普通 build 输出到 `Binary/samples/SingleProjectSample/<配置>/<平台>/<绘制模式>/`。发布命令使用独立 `-o` 目录避免互相覆盖。修改 `OutputPath` 不等于修改中间目录，也不等于修改 `PublishDir`。

多工程引用构建优先在 `Directory.Build.props` 中使用带 `$(MSBuildProjectName)` 的目录表达式。命令行 `-p:BaseIntermediateOutputPath=...` 是 MSBuild 全局属性，会传给引用项目；所有工程共用同一个绝对根目录可能使引用项目的还原／生成文件发生冲突，不能代替逐工程目录配置。

## 7. 参考

- [SDK 设计与选择规则](../Source/Tools/Mxui.Sdk/README.md)。
- [.NET NativeAOT 部署与平台限制](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)。
- [Windows Forms 裁剪兼容性限制](https://learn.microsoft.com/dotnet/core/deploying/trimming/incompatibilities#windows-forms)。
- [.NET Android 构建属性](https://learn.microsoft.com/dotnet/android/building-apps/build-properties)：按实际目标版本查看 `RunAOTCompilation`／`AndroidEnableProfiledAot`。
- [WebAssembly AOT 构建开关（dotnet/runtime）](https://github.com/dotnet/runtime/blob/main/src/mono/wasm/features.md)。
- [Apple NativeAOT 发布说明](https://learn.microsoft.com/dotnet/maui/deployment/nativeaot?view=net-maui-10.0)：其中 MAUI／Mac Catalyst 宿主声明不直接等同于 Mxui AppKit，后者同时核对已安装的 `Microsoft.macOS.Sdk`。

## 8. 实验性的 NativeAOT-LLVM（Wasm）

`Mxui.Sdk` 从 0.1.12 起提供 Wasm 的 NativeAOT-LLVM 编译入口，包括独立的编译选择、实验包源配置、发布启动任务和可选的 CoreLib 参数。它不替换第 5 节的 Mono AOT。

`MxuiWasmCompilation` 通过命令行 `-p:` 或 `Mxui.Platform.props` 在 SDK 导入前选择：

| 编译策略 | 参数 | 说明 |
| --- | --- | --- |
| 非 AOT 开发 | `Interpreter`（默认） | 支持 VS F5、C# 调试、跨项目 MXAML／MXCSS 和脚本热更新 |
| Mono AOT | `MonoAot` 或 `RunAOTCompilation=true` | 使用标准 WebAssembly SDK 及第 5 节的发布命令 |
| 实验 NativeAOT-LLVM | `NativeAotLlvm` | 独立运行时、工具链、还原／输出目录及引导文件；限 Release 发布 |

先激活匹配的 **Emscripten 3.1.56**，再执行：

```sh
dotnet publish Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -c Release -p:Platform=Wasm-Software -p:MxuiWasmCompilation=NativeAotLlvm
```

**这是实验功能，不保证完整 Gallery 能以这种方式发布和运行。** .NET 10 目标固定使用编译包 `10.0.0-rc.1.26357.1`，构建宿主限定 Windows x64／Linux x64。.NET 11 目标需要用 `MxuiNativeAotLlvmVersion` 指定匹配的编译包版本。需要私有包源时显式提供 `RestoreConfigFile`，默认实验配置不会合并应用已有的私有源。不要额外传 `PublishAot=true` 或 `RunAOTCompilation=true`。

发布后用静态 HTTP 服务器提供实际的 `publish/wwwroot`。不能用本节产物执行 `dotnet run`、Mono WasmAppHost 或 VS F5；SDK 对 Run 报 `MXUISDK030`。开发调试与热更新继续使用 Interpreter。

编译策略与 Software／WebGL2／CanvasKit／DOM 呈现方式独立选择。

固定的官方编译包在全球化 API（例如 `CultureInfo.DisplayName`）上有已知故障。需要时可以传入自己用同一提交的源码构建并修补的 CoreLib。它不是官方修复版，也不会替换全局包：

```sh
dotnet publish MyApp.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiWasmCompilation=NativeAotLlvm -p:MxuiNativeAotLlvmCoreLibPath="<受控构建目录>/System.Private.CoreLib.dll"
```

该选项仅 LLVM 可用。SDK 检查 PE 身份与唯一官方引用匹配，并将选中文件的 SHA256 写入发布元数据。不匹配时明确失败，不使用 invariant 模式，也不自动降级。源码版本和编译定义由使用者自己核对。
