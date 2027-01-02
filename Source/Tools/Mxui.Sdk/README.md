# Mxui 单工程 SDK

`Mxui.Sdk` 让一个应用工程管理 WinForms、WinUI、GTK3、GTK4、Android、iOS、macOS、Wasm 和 HarmonyOS。每次构建选择一个宿主，公共 App、ViewModel、MXAML 和 MXCSS 参与该目标的静态编译。原有共享类库加平台入口工程继续支持。

SDK 提供构建文件和独立的 Wasm 开发启动工具，不向应用加入 `Mxui.Sdk.dll` 或启动工具依赖，不加载应用程序集，也不修改平台桥的生命周期。平台入口继续使用 `UseWinForms`、`UseAndroid` 等注册；公共能力在 `MxuiApplication.OnConfigureApplication` 中注册。

WinForms 的 `NativeGpu` 现在选择 `Mxui.WinForms.Render.Direct2D`，直接使用 Direct2D／DirectWrite 和既有 D3D11 呈现链路；默认 TFM 为 `net10.0-windows`，无需为绘图指定 Windows SDK 版本。业务需要 WinRT 时仍可显式指定版本化 Windows TFM。WinUI 继续使用原 Win2D 与版本化 Windows 目标。下方历史 F5 记录中的 WinForms Win2D 结论仅描述当时产物，不代表本次 Direct2D 已在所有架构重新验收。

各平台完整示例的编译、运行、Release／AOT 发布命令及中间目录配置见 [SingleProjectSample 命令备忘](../../../docs/single-project-build-commands.md)。

Wasm 增加显式的 `Wasm-Dom`／`MxuiRenderMode=Dom` 原型，由平台入口 `UseDomRender()` 接入。

当前 DOM 与软件模式的切页／滚动耗时接近，尚未通过整体流畅度验收，不改变默认后端。

### 产物占用的空间

一次只编译选中的平台。每个“平台、配置、绘制方式”各有自己的 `bin` 和 `obj` 子目录，换了目标以后，之前的不会自动删除。只保留当前目标：

```powershell
dotnet build App.csproj -t:MxuiCleanOtherTargets -p:MxuiPlatform=WinForms
```

只删除 SDK 自己命名的目录，并逐条列出；其他文件不动。

Windows 和 Linux 的 Debug 输出里，依赖库用硬链接指向 NuGet 缓存，不再复制；应用自己的内容文件始终复制。不需要时设置 `MxuiUseHardLinks=false`。iOS 和 macOS 始终复制，因为签名会原地修改文件。

### HarmonyOS

SDK 包在 `Sdk/HarmonyOS` 下携带 AOT 规则、运行时 shim、共享宿主和构建脚本，目录结构与仓库一致，源码方式和 NuGet 方式使用同一套文件。
OpenSSL 静态库在单独的 `Mxui.Runtime.OpenSSL.HarmonyOS` 包中，只有鸿蒙 NativeAOT 构建会自动引用，其他平台不下载。它采用 Apache 2.0 许可，发布应用时附上包内的 `licenses/OpenSSL/LICENSE.txt`。源码方式直接使用仓库中的库。`MxuiHarmonyOSOpenSslDirectory` 可指定自行编译的版本。
应用只需提供 `Platforms/HarmonyOS`，单项目模板会生成它：

- `PlatformStartup.cs` 注册 `UseHarmonyOS()` 和绘制后端。`HarmonyOSApp.cs` 为共享入口 `HarmonyOSEntryPoint` 提供 `LogTag` 与 `CreateApplication()`。
- `hap/` 是 HAP 工程。包名、版本、签名和权限在 `AppScope/app.json5`、`build-profile.json5` 与 `module.json5` 中设置，不从 `ApplicationId` 生成。
- 每次构建把共享宿主同步到 `hap/mxui`，并在 `App.cmake` 写入要加载的库名。该目录由 SDK 生成，不提交。首次用 DevEco Studio 打开前先构建一次 .NET 工程。

普通 `dotnet build` 只做托管编译，不需要鸿蒙工具链。设置 `OHOS_NDK_HOME` 和 `OHOS_CLT_HOME` 后，用以下命令生成 NativeAOT 库和 HAP：

```powershell
dotnet build MyApp.csproj -t:MxuiHarmonyOSHap -c Release -p:MxuiPlatform=HarmonyOS -p:MxuiRenderMode=NativeGpu -p:OhosAbi=arm64-v8a
```

`OhosAbi` 可选 `arm64-v8a`（默认）和 `x86_64`。绘制模式支持 `Software` 与 `NativeGpu`，选择 Skia 时报 MXUISDK013；找不到 HAP 工程时报 MXUISDK014。
`OhosHapProjectDir` 可指定其他 HAP 目录，`MxuiEnableHarmonyOSHost=false` 停用共享宿主。使用 ArkWeb 时另引用 `Mxui.HarmonyOS.WebView` 并设置 `MxuiHarmonyOSWebView=true`。
`dotnet new mxui.single` 已包含这些文件；多项目模板用 `dotnet new mxui.multi --platform harmonyos` 单独生成，`all` 不包含此平台。

### Wasm 编译选择与 NativeAOT-LLVM 实验

构建入口已包含在 `Mxui.Sdk` 0.1.12；本次不需要更新 `dotnet new` 模板包。
本仓库单工程直接导入源码 SDK，NuGet SDK 应用需更新所引用的 SDK 版本。

`MxuiWasmCompilation` 提供 `Interpreter`（默认）、`MonoAot` 和 `NativeAotLlvm`。
必须通过命令行 `-p:` 或 `Mxui.Platform.props` 在 SDK 导入前选择；编译策略与
Software／WebGL2／CanvasKit／DOM 绘制模式独立。原有 `RunAOTCompilation=true`
继续选择 Mono AOT，默认非 AOT 的 F5、C# 调试和跨项目 MXAML／MXCSS 热更新不改变。

```powershell
dotnet build MyApp.csproj -c Debug -p:MxuiPlatform=Wasm -p:MxuiWasmCompilation=Interpreter
dotnet publish MyApp.csproj -c Release -p:MxuiPlatform=Wasm -p:RunAOTCompilation=true
# 实验入口：先激活匹配的 Emscripten 3.1.56。
dotnet publish MyApp.csproj -c Release -p:MxuiPlatform=Wasm -p:MxuiWasmCompilation=NativeAotLlvm
```

LLVM 模式早期选择 StaticWebAssets SDK、`DotNetJsApi` 及固定实验工具链
`10.0.0-rc.1.26357.1`；与 Mono 分开还原、中间目录、输出及启动资源。
只允许 Windows x64／Linux x64 编译宿主和 Release 发布；Linux 宿主本轮未实测。
发布后用静态 HTTP 服务器提供 `publish/wwwroot`，不走 Mono WasmAppHost、F5 或运行时
Hot Reload；`dotnet run` 明确报告此边界。现有脚本监听开发继续使用 Interpreter。
默认独立 NuGet 配置不会自动合并应用私有源，需要时显式提供 `RestoreConfigFile`。

最小程序已通过真实 IL→LLVM→emcc 发布及核心 JS 互操作、普通 browser 类库 `JSImport`。
官方固定包的 `CultureInfo.DisplayName` 故障已定位；同 commit 的受控 CoreLib 源码补丁
已通过真实浏览器的文化名称、数字／日期格式、比较和大小写检查。它是本地补丁实验，
不是官方已修复运行时；完整 Gallery 的 LLVM 发布与四模式实际运行尚未验收。

高级用户可显式传入 `-p:MxuiNativeAotLlvmCoreLibPath="<受控目录>/System.Private.CoreLib.dll"`；
相对路径以应用工程目录为基准。默认空时仍消费官方包，不自动构建／分发私有 CoreLib。
仅 NativeAotLlvm 分支允许此选项；SDK 校验候选文件名、PE 程序集名称／版本／文化／完整公钥
与唯一的官方 CoreLib 引用匹配，错误报 MXUISDK033～036，不降级。
它只替换托管引用，不改 native／JS、IlcSdkPath 或全局 NuGet 缓存；发布元数据记录 SHA256，
不包含宿主绝对路径。身份检查不保证 native 布局／运行时 ABI 兼容，不代替同 commit
源码、offsets 和编译定义审计。
没有用 invariant 或软件／编译降级隐藏故障，完整 AOT 验收仍暂缓。

定向检查：`pwsh -File Source/Tests/Wasm.NativeAotLlvm/Test-Compilation.ps1`。
它只做 SDK 求值与已有 native 输出的启动任务校验，不执行 AOT 发布；
`Test-Interop.ps1` 才会真实发布最小互操作程序。

Linux／macOS 可用 VS Code 或命令行构建同一个工程。未显式选择目标时，Linux 默认 GTK3，
macOS 默认 macOS；Windows 默认 WinForms。选择目标后只纳入公共代码与对应 `Platforms/<目标>`，
并定义 `MXUI_<目标大写>` 等现有宏。VS Code 命令面板的 `Mxui: Select Single-Project Target`、
`Mxui: Build Selected Target` 和 `Mxui: Run Selected Target` 共用此选择逻辑，不依赖 Windows 命令行。
例如在 Linux 上运行 `dotnet build MyApp.csproj -p:MxuiPlatform=GTK4 -p:MxuiRenderMode=Software`，
在 Mac 上运行 `dotnet build MyApp.csproj -p:MxuiPlatform=macOS -p:MxuiRenderMode=Software`。
构建前需要可解析的 SDK／框架包源、匹配项目目标的 .NET SDK／workload；GTK 运行还需要相应原生库，
macOS／iOS 需要匹配的 Apple 工具链，iOS 部署另需签名与设备／模拟器设置。
WinForms／WinUI 不因此成为 Linux／macOS 可运行目标；构建／Run 命令也不代表所有目标的断点、部署和 F5 调试已经验收。
当前这两台宿主的单工程实机编译／调试仍待验证，支持声明与已执行测试分开记录。

Windows 桌面目标默认使用 `OutputType=WinExe`，启动时不附带控制台窗口，包括 WinForms、WinUI，以及在 Windows 上构建的 GTK3／GTK4。需要控制台时，可在应用工程的 `PropertyGroup` 中显式设置 `<OutputType>Exe</OutputType>`。其他平台保留各自的 SDK 输出约定；此设置与绘制模式无关。

Wasm 的启动配色由框架构建层处理：SDK 0.1.8 在中间目录生成带有早期
`<meta name="color-scheme" content="light dark">` 的启动 HTML，静态资源清单、开发宿主和输出目录均使用该文件。
该声明在下载／运行 .NET 前使浏览器默认画布跟随系统明暗，避免默认白底等待 C# 主题初始化；
不改写 `Platforms/Wasm/wwwroot/index.html`，也不覆盖应用已有的 `color-scheme` 声明、CSS 背景或透明度。
固定明暗的应用可设置 `<MxuiWasmStartupColorScheme>dark</MxuiWasmStartupColorScheme>`（或 `light`）；
默认的 `light dark` 跟随浏览器偏好。仅在 C# 中设置、或异步恢复的应用主题在 .NET 启动前不可知，需用此构建属性／显式 HTML 声明匹配其启动策略。
需要完全自行管理时设置 `<MxuiEnableStartupColorScheme>false</MxuiEnableStartupColorScheme>`。

Wasm 默认在构建生成的 HTML 中加入加载状态，不修改应用的源 `index.html`。
自绘承载在首个成功提交的可见帧之后移除加载层；纯原生 DOM 承载在应用启动和浏览器绘制之后移除。
加载失败时保留错误提示，不使用固定计时器或虚假百分比。Software、WebGL2、CanvasKit 共用就绪通知，
不会为此创建另一种绘图上下文、回读 GPU 或切换后端。

可设置 `<MxuiWasmLoadingText>正在加载…</MxuiWasmLoadingText>`、
`<MxuiEnableWasmLoadingScreen>false</MxuiEnableWasmLoadingScreen>`；颜色由系统 `Canvas`／`CanvasText`
及现有 color-scheme 决定，也可用 `--mxui-loading-background`／`--mxui-loading-foreground` 覆盖。
已有 `id="mxui-startup-screen"` 的自定义加载层保持原外观，并由相同通知移除。
关闭整个 `MxuiEnableStartupColorScheme` 预处理时加载层也不注入；严格 CSP 禁止内联脚本／样式的应用可关闭自动注入，
在自己的外部脚本中监听 `mxui:application-ready`／`mxui:first-frame`。加载 UI 不等于启动性能已经达标。

使用 .NET 11 SDK 的 VS Debug 构建会排除额外的 dotnet-watch 浏览器客户端，避免它请求没有提供的
`/_framework/dotnet-browser-tools/hot-reload-settings.json`。运行时 MetadataUpdater、VS 调试桥和 Mxui
跨项目 MXAML／MXCSS 桥保留；`DOTNET_WATCH=1` 的脚本监听仍使用原传输。这是客户端选择修复，
不是用空 JSON 伪装一个可用的 watch 服务。修改 SDK 后需重新构建并重启原开发宿主，以重新读取资源指纹清单。

Wasm 性能记录统一采用非 AOT，注明配置、后端、视口／DPI及是否附加调试器；AOT 数据不作为该性能门禁。
多工程包用户由 `Mxui.Wasm` 的 `buildTransitive` 自动接入同一实现；仓库源码模式自动导入 `Build/Mxui.Wasm.Startup.targets`。
该步骤覆盖 Debug／Release 的 HTML，不增加应用程序集、反射或后端依赖；不控制浏览器导航到达 HTML 之前的空白画面。
定向检查：`pwsh -File Scripts/Test-WasmStartup.ps1`。

### 非 AOT Gallery 卡顿排查（2026-10-29）

本轮直接编译当前源码的完整 SingleProjectSample Gallery，Debug、Software／Canvas2D、
浏览器未附加 VS 调试器；正常视口为 1280×720 CSS、175% DPI，画布为 2240×1260 像素。
没有调整 DrawingContentView 尺寸、预热页面、修改示例业务或关闭主题。计量探针用后已从仓库删除。

共享样式层修复了祖先状态导致无关控件级联、卸载时复制大规模事件委托、属性观察重复订阅，
以及未使用规则／CSS 动效分配空关键帧矩阵的问题。第三方控件的 IStyleable 事件实现、选择器、
继承变量、主题和资源更新保持生效。该代码位于 DrawControls，共用于各平台及软件／GPU 后端，
没有平台特判、后端替换或 GPU 回读。下面仅是本机浏览器 Software 的定向采样，不是全平台性能结论。

| 同一交互中的框架计量 | 修改前 | 修改后 |
| --- | ---: | ---: |
| 按钮点击触发的样式级联次数 | 1534 | 17 |
| 按钮点击的样式批处理累计 | 约 517 ms | 27.799 ms |
| 总览首次切到按钮页的样式批处理累计 | 约 2066.6 ms | 1024.1 ms |
| 旧总览子树退出样式的累计耗时 | 1362.0 ms | 352.6 ms |
| 旧总览子树退出样式的计量分配 | 64,232,784 字节 | 7,787,736 字节 |

首次切页仍有约一秒的样式处理，尚未达到流畅切页目标，不能据此关闭全部卡顿问题。
这些是诊断区间的 CPU 累计和分配，不是工具点击耗时、端到端延迟或净内存；嵌套区间不可相加。
初次浏览器启动到首帧约 21 秒，仍包含下载、运行时、应用初始化与首次绘制，不能替代用户的
VS 附加场景。本轮按钮、复杂文本、分裂菜单页面及明暗切换实际操作正常，菜单打开／Escape
关闭正常，控制台无新增错误，表单缺少 id／name 的数量为零，首帧后加载层移除。

相关编译及 224 项样式／CSS／属性观察／焦点／启动文档测试、136 项 Wasm JS 测试通过；
SDK 启动求值检查通过，包括保留 DOTNET_WATCH 脚本客户端和 VS 独立传输。
这不等于跨项目 Hot Reload 本轮再次实测通过。真实 VS F5 在构建后仍遇到 Chrome 调试连接
`Socket closed before the connection was established`，调试适配器等待约 60.6 秒后失败，
因此不能确认用户报告的三分钟启动全部来自框架，也不将本轮 F5 标记通过。
保留问题为：VS 浏览器调试连接，以及首次切页中新子树模板／样式／资源初始化的剩余开销。
WebGL2／CanvasKit 性能、其他设备和完整 AOT 本轮未执行；不使用 AOT 数据替代此记录。

| 适用范围 | 实现同步 | 本轮验证 |
| --- | --- | --- |
| Wasm Software | 共享样式修复、启动加载层、表单标识 | 源码编译及完整 Gallery computer-use、非 AOT 计量 |
| Wasm WebGL2／CanvasKit | 相同共享样式修复及首帧就绪通知 | 相关 JS 回归；未复测实际 GPU 性能 |
| WinForms、WinUI、GTK3、GTK4、macOS、Android、iOS | 使用同一 DrawControls 样式实现，无需复制平台代码 | 公共模块编译及定向契约测试；未执行各桥的完整编译与平台运行 |

采样及完整窗口截图保存在 `Binary/wasm-gallery-nonaot-results.json`、
`Binary/wasm-gallery-nonaot-final.jpg`；TRX 为
`Source/Tests/Core.ContractTests/TestResults/wasm-style-property-final.trx`。

### 模板资源链与属性观察器跟进（2026-10-30）

模板借用资源的祖先变化现在一次发布完整合并链，保留共同字典的订阅，并在提交前验证循环；
普通应用直接修改 MergedDictionaries 的即时通知语义不变。属性观察器沿用原弱引用注册表，
在条目内部维护有序链接，退订不再扫描、搬移祖先的整个订阅列表，通知时仍使用不可变快照。
实现位于 Core／DrawControls，同步覆盖 WinForms、WinUI、GTK3／GTK4、macOS、Android、iOS
及 Wasm 的软件／GPU 消费端，没有新增平台分支或改变渲染模式。

366 项资源、模板、样式、焦点和绑定生命周期定向测试通过；100 个模板资源作用域、8 层祖先的
移动约 3.509 ms／1,174,760 字节，观察者未看到临时缺失资源。5000 个混合属性订阅乱序退订
2500 个约 0.154 ms／40 字节，保留调用顺序及单一源监听。上述属于桌面微基准。

完整 Gallery 再次采用非 AOT Debug、Software、未附加调试器、1280×720 CSS／175% DPI。
浏览器应用加载的 Core／DrawControls 与本轮源码编译输出哈希一致，未缩小 DrawingContentView，
未修改示例的界面、创建方式或业务初始化。实际操作确认明暗更新及菜单打开／Escape 关闭正常，
控制台无错误。计量探针改为在宿主首帧完成后发布，避免把尚未发布的首帧计入下一次操作；
鼠标点击与无障碍语义激活分别记录，不将工具操作时间视作 CPU 时间。

| 本轮框架计量 | 结果 |
| --- | ---: |
| 首次总览→按钮，样式批处理累计 | 966.299 ms（上轮 1024.1 ms） |
| 同次模板资源链重建累计 | 50.796 ms／568,880 字节（上轮 173 ms／1,360,528 字节） |
| 真实鼠标点击主按钮，样式批处理 | 23.6 ms |
| 真实鼠标从按钮返回总览，PointerReleased | 4761.7 ms／78,454,320 字节 |
| 返回总览时 Items.Prepare 累计 | 2297.4 ms，Template.Apply 共 95 次 |
| 总览明暗切换，PointerReleased | 1723.6 ms |

最后两类重操作仍卡顿，computer-use 的两次原始鼠标切页出现 CDP 输入超时，随后快照确认
均已完成导航；不能标记整体性能验收通过。条目创建已有框架更新批次，未继续叠加批处理或
通过预热／隐藏内容掩盖开销。下一处应处理新模板及绑定的大批量创建、资源依赖的重复初始化。
本机 VS 重绑定后仍无法激活窗口，本轮未再次执行 F5，原 Chrome 调试连接失败保持待处理。
其他平台桥完整编译、运行及完整 AOT 均未执行，不由公共模块测试推定通过。

记录：`Binary/wasm-gallery-resource-round.json`、`Binary/wasm-gallery-resource-round.jpg`；
测试：`Source/Tests/Core.ContractTests/TestResults/wasm-resource-property-final.trx`。

### 总览 95 个模板的构建顺序（2026-10-30）

MXAML 对象树和 DataTemplate 工厂现在先设置节点自身的普通属性、资源及附加属性，再接入
最终父级，随后填充其后代；与 ControlTemplate 的父级优先构建原则一致。此前从叶子往上组装，
每次挂载完整子树都会重复传播继承值和祖先通知。绑定仍在结构构建完成后安装，名称作用域、
借用对象的所有权以及失败清理规则保持原契约。自定义 CLR Content 属性也使用相同顺序。

修改仅在公共构建期编译器，不增加应用运行时反射、平台分支、模板类型白名单或新的初始化
入口；各平台重新生成 MXAML 即可使用，软件／GPU 后端继续独立。没有修改 Gallery 的页面、
业务初始化、DrawingContentView 尺寸，亦没有预热、缓存页面或减少总览条目。

完整 SingleProjectSample Gallery 使用 Debug、非 AOT、Software／Canvas2D、未附加调试器，
正常 1280×720 CSS／175% DPI，画布 2240×1260。两次真实鼠标从按钮页返回总览均创建
95 个 DrawingItemContainer 模板和刷新 465 个绑定。与上一轮同配置记录对比如下：

| 返回总览的框架阶段 | 修改前 | 本轮两次 |
| --- | ---: | ---: |
| 95 个模板创建累计 | 1837.8 ms／27,089,728 B | 1325.1／1234.9 ms，22,721,144／22,450,744 B |
| 95 个模板应用累计（含创建、初始化） | 2289.0 ms | 1820.1／1690.4 ms |
| Items.Prepare 累计 | 2297.4 ms | 1829.2／1697.0 ms |
| Binding.Path.Refresh 累计（含嵌套条目创建） | 2787.2 ms | 2389.2／2195.7 ms |
| 整次 PointerReleased | 4761.7 ms | 4880.2／4589.1 ms |
| Styles.Batch.Flush 累计 | 1674.5 ms | 1808.2／1774.0 ms |

这些阶段存在嵌套，不能相加。模板创建约减少 28～33% 时间和 16～17% 分配，但整次操作仍
约 4.6～4.9 秒，原始鼠标输入仍触发工具超时，随后截图和快照确认切页完成；不能据此宣称
整体性能已达标。下一项应处理模板安装后的样式结算及其触发的重复布局，继续按完整窗口测量。

尝试覆盖整个构建批次的继承读取缓存反而增加分配；源码位置缓存未见完整 Gallery 收益。
两者均已撤回，不保留仅微基准有效的复杂度。保留的实现只改变生成代码的组装顺序。

351 项编译器、第三方控件、绑定、动态资源、模板生命周期及混排定向测试通过；新增测试执行
实际生成代码，并覆盖父级回调前普通属性已设置、后代尚未反复挂载、VM 更新、祖先绑定、
动态资源更新及附件回调失败清理。已存在的 ListBoxScrollIntoViewUsesPanelBoundsAndDoesNotWithdrawSelection
在修改前正式库上同样得到 1447（断言期望 1455），独立复现记录，未改断言或无关布局代码；
最终 351 项定向集不包含此既有失败。完整 Gallery 明暗切换、鼠标后接空格激活按钮（计数 2）
及滚动正常，控制台无警告／错误。本轮未执行 VS F5、其他平台实机或完整 AOT 验收。

记录：`Binary/wasm-gallery-parent-first.json`、`Binary/wasm-gallery-parent-first.jpg`、
`Binary/wasm-template-construction-experiments.json`；测试：
`Source/Tests/Core.ContractTests/TestResults/wasm-parent-first-final.trx`（307 项）、
`Source/Tests/Core.ContractTests/TestResults/wasm-parent-first-extension-regression.trx`（44 项）；
既有失败对照：`Binary/test/GalleryTemplateBaseline/Results/baseline-listbox.trx`。

### 模板后的样式结算与布局收敛（2026-10-30）

本轮保留四处公共 DrawControls 修改：

- 一个目标在样式事务内注册多张资源样式表、改变父级时，合并为最终查找链的一次观察器更新。
  观察器在首个 Setter 前安装，普通非事务写值仍同步，资源重入修改仍按原收敛规则处理。
- 隐藏模板部件没有被布局容器排列时，保留其自身待处理状态，但不再永久阻止祖先布局稳定。
  恢复显示会重新失效测量，隐藏期间的尺寸修改仍被应用；外部容器／自定义布局不需要配合。
- 空效果链不再解析继承的效果开关。配置了效果时仍读取实时策略，不缓存应用／场景策略值。
- 已确定全帧重绘时，损伤记录略过只影响局部边界的可见性查询，仍更新版本并推进所有外层效果
  的缓存纪元，不跳过有效效果、不降低重绘正确性。

候选的“布局阶段继承读取缓存”使一次返回总览的布局分配由约 0.92 MB 增到 5.73 MB，已撤回。
没有保留新的布局缓存、额外公共初始化 API，未改示例、模板数量、DrawingContentView 尺寸或预热。

完整 SingleProjectSample Gallery：Debug、非 AOT、Software／Canvas2D、未附加调试器，
1280×720 CSS／175% DPI，实际画布 2240×1260。修改前后各以真实鼠标完成两次“按钮→总览”，
均应用 95 个条目模板、刷新 465 个绑定。阶段存在嵌套，不能相加；以下是同机框架计量而非工具耗时。

| 框架阶段 | 本轮新基线（两次） | 修改后（两次） |
| --- | ---: | ---: |
| 整次 PointerReleased | 4635.8／4655.8 ms | 4289.9／4277.8 ms |
| PointerReleased 分配 | 76,279,336／75,684,480 B | 71,378,760／70,756,256 B |
| Styles.Batch.Flush | 1765.7／1773.6 ms | 1632.3／1647.8 ms |
| Styles.Cascade.Refresh | 665.0／643.3 ms | 531.1／537.5 ms |
| 资源观察链检查次数 | 1834／1834 | 1442／1442 |
| Scene.Damage.Record | 904.3／876.0 ms | 217.3／223.2 ms |
| Scene.Damage.Record 分配 | 13,430,272／13,430,496 B | 0／0 B |
| Scene.Layout 累计 | 503.7／504.0 ms | 468.8／459.7 ms |
| Scene.PaintAndSubmit 累计（各 8 帧） | 2409.7／2354.4 ms | 2029.2／2087.3 ms |

整次返回改善约 7～8%，仍超过 4 秒，原始鼠标切页仍出现 CDP 工具输入超时，随后快照确认导航
已完成；不能将整体非 AOT 交互标记为性能达标。资源检查次数减少不等于其单阶段耗时稳定下降。
主题切换、按钮真实鼠标后接空格计数为 2、滚动和再次切页通过，控制台没有警告／错误。

样式／布局／模板／效果损伤定向集 488 项通过，弹层／资源／生成绑定补充集 70 项通过。
隐藏布局工作量测试确认稳定后的 50 次 UpdateLayout 不再访问可见兄弟节点，显示后应用待处理尺寸；
空效果链 1000 次读取不访问继承父级，配置效果后策略开关仍生效，多层效果在全帧重绘下均推进纪元。
另有 MenuSessionRestoresFocusOnAnIndependentSceneInterface 既有失败：用 HEAD 修改前两份源码和
当前依赖隔离编译仍相同失败（预期 outside，实际 DrawingMenuItem），未改菜单焦点逻辑或断言；
最终 488 项集合显式排除此项，单独记录在 `Binary/test/StyleLayoutBaseline/Results/baseline-menu.trx`。

这些修改由 WinForms、WinUI、GTK3／GTK4、macOS、Android、iOS 和 Wasm 的软件／GPU 场景共用。
DrawControls、Wasm Software 与 NativeGpu 正式输出编译通过；本轮真实运行仅验证 Wasm Software，
其他平台／GPU 的实机及完整 AOT 验收未执行。没有 GPU 回读、后端切换或软件降级。

记录：`Binary/wasm-gallery-style-layout.json`、`Binary/wasm-gallery-style-layout.jpg`、
`Binary/wasm-style-layout-button.jpg`、`Binary/wasm-style-layout-experiments.json`；
测试：`Source/Tests/Core.ContractTests/TestResults/wasm-style-layout-final.trx`、
`Source/Tests/Core.ContractTests/TestResults/wasm-style-layout-popup-resources.trx`。
下一项建议处理首轮文本资源准备与重复文本测量：本次返回总览的 Scene.Prepare.Resources
仍累计约 1.33 秒／118.7 MB 分配，Wasm.Text.CacheMiss 仍有 623 次；不能与上述嵌套阶段相加。

### 首轮文本资源准备与 Wasm 缓存键（2026-10-30）

Wasm 文本缓存原来使用 14 字段 ValueTuple。其默认哈希只取最后八个字段，文本、字体族、
字号、字重、斜体和宽度未参与哈希分布，大量常规标签因而落入同一桶；嵌套值元组的比较／哈希
还产生大量临时分配。本轮换成全部 14 字段参与相等比较和哈希的不可变扁平值键。

修改位于 ProjectWasmRenderShared，Canvas2D、WebGL2 和 CanvasKit 分别编译到自己的命名空间，
仍由独立宿主缓存和原生布局租约管理。没有增加缓存容量（仍为 512）、共享跨后端状态或改变
LRU、引用计数、代际清理规则；字体、方向、语言、换行、省略、宽高及行数等仍完整区分。
没有把自然尺寸与受约束布局强行合并，也没有减少排版工作、改示例、预热或缩小 DrawingContentView。

完整 SingleProjectSample Gallery 使用 Debug、非 AOT、Software／Canvas2D、未附加调试器，
正常 1280×720 CSS／175% DPI，画布 2240×1260。修改前后分别以真实鼠标完成两次按钮→总览：

| 返回总览的框架阶段 | 本轮新基线（两次） | 修改后（两次） |
| --- | ---: | ---: |
| Scene.Prepare.Resources | 1399.9／1434.5 ms | 1144.3／1150.8 ms |
| Scene.Prepare.Resources 分配 | 118,709,576／132,335,168 B | 17,279,768／17,306,480 B |
| Text.Layout.Natural | 252.1／264.1 ms | 160.8／154.5 ms |
| Text.Layout.Bounded | 339.9／364.1 ms | 206.9／201.1 ms |
| Wasm.Text.CachePublish | 158.1／182.2 ms | 19.7／18.9 ms |
| Wasm.Text.CachePublish 分配 | 74,480,328／86,056,336 B | 974,696／978,208 B |
| Wasm.Text.MetricsParse | 188.0／181.6 ms | 177.5／171.1 ms |
| 整次 PointerReleased | 4229.1／4253.7 ms | 4240.5／4268.2 ms |

每次自然／约束布局创建分别仍为 368／442 次；缓存未命中仍为 623／622 次，命中为 187／188 次。
收益来自等价请求查找和发布的实现，不是错误合并或丢弃请求。阶段存在嵌套，不能相加；分配量
不代表常驻内存。文本资源准备耗时约减少 18～20%，分配约减少 85～87%；整次点击处理未见改善。
鼠标切页依然触发过工具输入超时，后续快照确认已完成导航，不能标记整体非 AOT 性能达标。

冷宿主首帧分配由 131,223,240 B 降到 59,628,720 B，首帧框架耗时仍约 2.94／2.92 秒；
这不是包含下载、运行时启动与应用构建的完整启动耗时。主题明暗、鼠标后接空格按钮计数 2、
滚动和再次返回总览通过，控制台没有警告／错误。

60 项文本自然尺寸、方向、换行、富文本、选区及键契约测试通过，其中新增键测试 3 项。
512 项字典的 20,000 次暖查找约 11.8 ms／40 B，属于桌面微基准，不替代浏览器结果。
Canvas2D、WebGL2、CanvasKit 三个桥及三种模式的完整 Gallery 正式输出编译通过；真实窗口运行
本轮只测 Software，GPU 运行、其他平台实机及完整 AOT 验收未执行。
SkiaGpu 正式构建曾因现有进程占用编译器 DLL 出现 8 次拷贝重试警告，最终成功；未终止该进程。

同步审核其他平台：GDI+ 使用包含完整请求的记录键，Win2D／DirectWrite 格式池使用五字段短键，
Skia、Android、Apple、GTK3／GTK4 的文本路径未发现同类 14 字段值元组缓存。
本轮问题限定于 Wasm 三种共享实现，未为形式上的平台同步添加无关代码，也不推定原生后端已提速。

记录：`Binary/wasm-gallery-text-preparation.json`、`Binary/wasm-gallery-text-preparation.jpg`、
`Binary/wasm-text-preparation-button.jpg`；测试：
`Source/Tests/Core.ContractTests/TestResults/wasm-text-key.trx`、
`Source/Tests/Core.ContractTests/TestResults/wasm-text-preparation-regression.trx`。
当时建议的文本度量跨桥调用与 JSON 解析优化已由下一节完成；自然与约束布局仍分别保留
换行、省略号和 RTL 位置语义，没有以强行合并请求代替优化。

### 文本度量跨桥与数值传输（2026-10-30）

本轮已完成上一项建议的文本度量跨桥优化。原先每个缓存未命中先创建 JS 布局，再跨桥读取
`metricsJson`，随后用 JsonDocument 逐字段解析。现在创建调用同时通过同步 MemoryView 回填
Float64 数值包：版本、宽高、溢出、实际行数，以及每行的索引、边界、基线与截断标记。
四行以内使用栈上缓冲；更多行按实际行数一次补取完整数据，复用已有 JS 布局，不重新排版，
不截断行数。校验版本、长度、整数、标记及原有几何约束；旧模块或损坏数据明确报错。
.NET 10 MemoryView 的 `set` 与提供 `copyFrom` 的实现均已覆盖，Wasm 内存视图不跨调用保留。

ProjectWasmRenderShared 同步覆盖 Canvas2D、WebGL2、CanvasKit；两个 GPU JS 模块转发同一
数值协议，仍各自管理布局、缓存、字形和资源计数。未改变字体选择、主题／模板、换行、RTL、
裁剪、省略号、原生布局租约及释放规则；复杂文本命中几何和双向元数据仍使用各自现有协议。
保留 JS 直接调用时的旧 JSON 结果，托管度量路径不再创建或读取该 JSON。无新依赖、运行期
反射、GPU 回读、模式自动切换或软件降级。

使用当前源码编译的完整 SingleProjectSample Gallery，Debug、非 AOT、未附加调试器，
正常 1280×720 CSS／175% DPI、画布 2240×1260。未改示例、预热或缩小 DrawingContentView。
computer-use 真实鼠标执行两轮按钮→总览，均保留 368 次自然尺寸、442 次受约束布局请求，
缓存未命中 623／622 次、命中 187／188 次：

| 返回总览的框架阶段 | 本轮基线（两次） | 数值协议（两次） |
| --- | ---: | ---: |
| Wasm.Text.MetricsRead | 623／622 次，11.699／7.499 ms | 0 次 |
| Wasm.Text.MetricsParse | 342.783／331.785 ms | 7.498／4.800 ms |
| Wasm.Text.InteropCreate（含 JS 排版与回填） | 70.690／62.990 ms | 65.588／51.990 ms |
| Wasm.Text.CacheMiss | 576.086／545.886 ms | 208.675／156.375 ms |
| Wasm.Text.CacheMiss 分配 | 3,341,000／3,343,272 B | 2,936,424／2,939,272 B |
| Scene.Prepare.Resources | 2052.8／2016.4 ms | 1616.7／1021.4 ms |
| Scene.Prepare.Resources 分配 | 17,282,584／17,286,320 B | 16,873,784／16,887,184 B |
| Scene.Input.PointerReleased | 7275.3／7285.7 ms | 7233.3／4397.3 ms |

度量解析减少约 98%，常见布局每次省去一次跨桥属性读取；分配量是托管累计分配，非常驻
内存，也不包含 JS 堆。阶段存在嵌套，不能相加。该轮整页计量波动明显，仍有约 4.4～7.2 秒
同步点击处理；工具输入仍可能超时，后续快照确认导航完成，不能据局部收益宣称整页流畅达标。
后一次返回的 Template.Resources.Factory 仍约 1493 ms、Binding.Path.Refresh 约 2609 ms，
二者也有嵌套。该项模板资源工厂与绑定初始化的跟进结果见下一节。

Software 实际按钮点击后按空格计数为 2、双区域滚动、明暗切换通过。Typography 页的 24 行
混合文字实际触发两次完整度量补取，累计约 0.4 ms；RTL、省略和长布局正常显示。
WebGL2、CanvasKit 正式输出分别完成总览→Typography→滚动→主题→总览的 computer-use
检查，三个模式控制台均无警告／错误。GPU 模式此轮是协议与功能检查，未据此宣称 GPU 性能
达标；CanvasKit 的彩色 emoji 显示为单色蒙版现象另行保留，本轮未修改字形栅格路径。

三个 Wasm 桥、三种模式的完整 Gallery 正式构建均通过，0 警告／0 错误。64 项 C# 定向测试、
76 项 JS 测试通过，覆盖精确小数、空文本、RTL 负偏移、截断、多行补取、损坏／旧包及失败
释放计数。20,000 次单行数值解析桌面微基准约 25.1 ms／4,640,040 B，不代替非 AOT 浏览器结果。
核对 WinForms/GDI+、WinUI/Win2D/DirectWrite、Android、GTK3／GTK4、Apple/iOS/macOS
与桌面 Skia：均直接构造原生数值度量，不经过本轮 JS JSON 桥，保持现有实现；其他平台实机
与完整 AOT 验收未执行。

证据：`Binary/wasm-gallery-text-metrics-baseline.json`、`Binary/wasm-gallery-text-metrics.json`、
`Binary/wasm-gallery-text-metrics.jpg`、`Binary/wasm-text-metrics-text.jpg`、
`Binary/wasm-text-metrics-functional.json`、`Binary/wasm-text-metrics-gpu-smoke.json`、
`Binary/wasm-text-metrics-webgl2.jpg`、`Binary/wasm-text-metrics-canvaskit.jpg`；测试：
`Source/Tests/Core.ContractTests/TestResults/wasm-text-metrics.trx`、
`Binary/wasm-text-metrics-js-tests.log`。计量宿主未写入正式发布资源，默认 Software 正式输出已恢复。

### 95 个模板的源码声明与绑定初始化（2026-10-30）

已跟进上述模板／绑定阶段。`Binding.Path.Refresh` 包括 ItemsSource 值发布及随后整棵条目
子树生成，不能把其累计时间全部归因于路径读取。本轮每次返回总览只有 3 次源属性订阅，
没有发现几百次重复订阅；因此保留即时求值、转换器调用和源通知，不缓存业务值或视觉树。

Debug 的重复实例会对相同源文件、摘要、行列和声明种类重复校验并分配 DrawingSourceLocation。
Core 现在以最多 1024 项的有界索引复用不可变声明。整数分桶后逐字段核对，哈希冲突不会混淆
声明；摘要参与核对，Hot Reload 仍区分新旧版本。索引仅持有路径／摘要／位置数据，目标对象
继续保存在 ConditionalWeakTable；资源被覆盖时仍撤销原源码位置，清理缓存不改变已发布位置。
最初的复合值键方案在非 AOT 解释执行下增加了分配，未保留；最终整数分桶消除了该回退。
现有 MXUI_SOURCE_MAPS 条件不变，Release 默认关闭源码映射时不新增注册或字典分配。

DrawingDataContextBinding 已对传入路径做防御性复制，其内部观察器现在复用这一份私有数组，
避免第二次复制。其他观察器入口继续复制；目标、订阅、校验、回写和释放仍各自独立。
调用者之后修改原数组、DataContext 替换、TwoWay 回写和解绑均有定向测试覆盖。没有修改
编译器、业务示例、主题规则或控件模板，没有增加预热、手动批次或实例池。

完整 SingleProjectSample Gallery，Debug、Software／Canvas2D、非 AOT、未附加调试器，
1280×720 CSS、175% DPI、2240×1260 画布。使用 computer-use 真实鼠标完成两轮按钮→总览，
DrawingContentView 和窗口尺寸未改。95 次模板应用之外还有 ItemsPanel 资源工厂，工厂阶段
实际累计 102 次；两版同为 95 次模板初始化、465 次绑定刷新和 3 次路径源订阅。

| 返回总览的框架阶段 | 本轮基线（两次） | 最终实现（两次） |
| --- | ---: | ---: |
| Template.Resources.Factory | 1246.598／1236.698 ms | 1141.598／1132.498 ms |
| Template.Resources.Factory 分配 | 22,198,616／21,928,216 B | 22,158,184／21,887,784 B |
| Template.Initialize | 393.898／404.798 ms | 373.998／373.098 ms |
| Template.Apply | 1718.798／1722.899 ms | 1584.398／1573.598 ms |
| Binding.Path.Refresh（含子树创建） | 2239.297／2228.098 ms | 2062.998／2054.798 ms |
| Binding.Path.Refresh 分配 | 30,946,112／30,667,456 B | 30,905,736／30,627,080 B |
| Scene.Input.PointerReleased | 4249.8／4192.9 ms | 3954.0／3957.8 ms |

工厂阶段约减少 8.4%，绑定刷新阶段约减少 7.8%，整次同步点击处理约减少 5.6～7.0%。
分配量仅小幅下降，不能称为内存大幅优化；累计分配不是常驻内存。上述阶段有嵌套，不能相加。
整页仍约 3.95 秒，不标记完整 Gallery 非 AOT 流畅度达标。该轮建议的未挂载模板子树继承
快照和祖先通知优化已继续实施，结果与波动边界见下一节。

60 项 C# 定向测试通过，新增 3 项；其中 95×13 次声明注册桌面微基准约 0.24 ms、205,792 B，
包含弱目标表条目，不替代浏览器结果。IDE 桥 32 项检查通过，覆盖实际 XAML／CSS 编译、
模板替换、摘要定位、资源覆盖和弱对象回收。完整 Gallery 明暗切换、鼠标按钮点击后空格
计数为 2、左右区域滚动通过，控制台无警告／错误。

Core、DrawControls 及 Software／WebGL2／CanvasKit 三种模式正式完整 Gallery 编译通过，
无警告／错误。共享托管实现覆盖 WinForms、WinUI、Wasm、GTK3、GTK4、Android、iOS、macOS，
各平台无另行分支遗漏；源码位置属于开发元数据，不存放软件／GPU 的图像、布局或原生资源。
本轮真实窗口性能测试仅运行 Wasm Software，GPU 运行、其他平台实机与完整 AOT 验收未重做。
正式 Software 默认输出已恢复，计量模块未混入正式静态资源清单。

记录：`Binary/wasm-template-factories-baseline.json`、`Binary/wasm-template-factories.json`、
`Binary/wasm-template-factories.jpg`、`Binary/wasm-template-factories-functional.json`；测试：
`Source/Tests/Core.ContractTests/TestResults/wasm-template-declarations.trx`、
`Binary/wasm-template-ide-checks.log`。

### 未挂载模板子树的继承快照与祖先通知（2026-10-30）

Core 对适用的继承属性声明按运行时所有者类型发布不可变快照；同一对象已完整捕获该版本
时，后续 PrepareInheritanceChange 不再扫描全局注册表或逐项查字典。新增继承属性和
AddOwner 会使类型快照失效，下次准备仍捕获新声明。这里只缓存声明与完成状态，不缓存
业务值、不跳过实际父级切换：RefreshInheritanceParent 继续遍历完整继承属性集合，保证
不支持某属性的中间节点仍向支持该属性的后代转发通知。失败不会发布半完成快照。

继承通知复用当前订阅集合的 invocation list；每次增减订阅立即失效并释放旧缓存。单次
发布保持开始时的订阅快照，重入订阅／换父级、异常后的兄弟与后代通知继续遵守原顺序。
DrawingElement 对同时作为逻辑与视觉子项的单子项装饰容器，复用既有不可变集合快照，
不再为每次祖先遍历重建 List／HashSet。祖先通知复用小型线程局部身份集合，重入期间独占，
退出时清空所有元素引用；超过 64 个节点的容量不保留，避免每次叶子事件清理整页大表。
同时去除通知中的逐项闭包／委托分配。没有删除第三方回调、合并不同通知波次或假定主题
固定；第三方 LogicalChildren 的混合／重复边仍走原来的去重路径。

完整 SingleProjectSample Gallery，Debug、Software／Canvas2D、非 AOT、未附加调试器，
正常 1280×720 CSS、175% DPI、2240×1260 画布。computer-use 真实鼠标按钮→总览，
未改窗口、DrawingContentView、示例、数据规模或预热策略。两版均保持 95 次模板初始化、
102 次资源工厂、465 次绑定刷新；后者包含子树创建，下面的嵌套阶段不能相加。

| 单次返回总览的累计托管分配 | 本轮基线（两次） | 优化后（两次） |
| --- | ---: | ---: |
| Template.Resources.Factory | 22,158,184／21,887,784 B | 18,769,928／18,497,592 B |
| Template.Initialize | 3,280,440／3,272,184 B | 1,190,576／1,182,320 B |
| Template.Apply | 26,976,072／26,697,416 B | 20,842,744／20,562,152 B |
| Binding.Path.Refresh（含子树创建） | 30,905,736／30,627,080 B | 22,664,160／22,382,600 B |
| Scene.Input.PointerReleased | 71,354,416／70,743,816 B | 64,487,104／63,858,152 B |

完整点击累计分配减少约 6.9 MB（9.6～9.7%），模板初始化减少约 64%；这不是常驻内存或
JS 堆占用。计时波动较大：本轮基线点击 4319.1／6003.8 ms，优化后 5216.8／4906.3 ms，
不能据此认定稳定的整页耗时改善。追加原实现对照得到 5532.9 ms、71,354,024 B，工厂
1575.1 ms、22,187,552 B，仍确认分配差异；仍不以单次耗时宣称完整 Gallery 流畅达标。
对照仅通过测试输出目录的 Compile 替换恢复这三个源文件的 HEAD 版本，其他优化与示例
相同；未覆盖真实源码，最后已重编优化版框架与正式 Gallery。

布局与绘制没有按本轮缓存跳过：第二轮基线／优化后均为 9 次 Scene.Layout（531.8／586.8 ms）、
1976 次 Scene.Draw.Content（97.899／89.785 ms），Styles.Batch.Callback 同为 6637 次。
这些数字同样受主机波动影响，不能与输入阶段直接相加；computer-use 的输入工具超时也
不是框架耗时，后续可访问性树与截图确认了页面切换完成。仍有约 4.9～5.2 秒的同步点击
处理开销，后续建议检查新子树产生的样式回调／级联重复结算（本轮单次 6637 个样式回调、
1475 次级联刷新），保留第三方选择器、绑定及属性优先级。

105 项继承／逻辑树／模板／绑定定向测试通过，新增 4 项；覆盖后注册与 AddOwner、不同
默认值、不支持属性的中间节点、重入换父级、抛出异常后的通知、重复第三方边及弱引用回收。
桌面微基准 1000 次 13 节点祖先通知约 11.7 ms、832,040 B；10000 次已准备完成的继承
快照约 0.224 ms、0 B，不替代浏览器性能。优化版完整 Gallery 明暗切换、鼠标点击后空格
计数为 2、左右独立滚动通过，控制台无警告／错误。

Core、DrawControls 和 Software／WebGL2／CanvasKit 的正式完整 Gallery 编译通过。
共享托管实现直接覆盖 WinForms、WinUI、Wasm、GTK3、GTK4、Android、iOS、macOS，
无新增平台分支、反射扫描或原生资源缓存，不改变各模式的图像、字形和布局资源归属。
本轮真实窗口性能验证仅为 Wasm Software；GPU 运行、其他平台实机及完整 AOT 未重做。
默认 Software 输出已恢复，计量模块未进入正式静态资源清单。

证据：`Binary/wasm-inheritance-baseline.json`、`Binary/wasm-inheritance-after.json`、
`Binary/wasm-inheritance-aba.json`、`Binary/wasm-inheritance-functional.json`、
`Binary/wasm-inheritance-functional.png`；测试：
`Source/Tests/Core.ContractTests/TestResults/wasm-inheritance.trx`。

### 新子树级联与图片解码适配（2026-10-30）

本轮只收敛框架内部的重复工作，未改变 Gallery 的页面数量、模板、正常窗口尺寸或
`DrawingContentView` 的 Width／Height。同步模板校验成功后，只有刷新版本未变化、且输入与资源
均无待处理变化时，才撤回已经覆盖的级联排队请求。内部祖先输入订阅复用稳定快照；只跳过内部
级联原本就忽略的祖先标记，公共／第三方回调继续收到通知。挂载后的隐式主题查找只有在主题键、
变体、逻辑资源链及订阅均未改变时复用结果；重入、外部资源宿主、资源替换和失败仍重新结算。

183 项相关样式／挂载测试通过，包含同步校验的单次级联、重入资源与类名变化、公共祖先通知、
后代选择器及挂载后资源替换。变更位于公共 DrawControls，所有平台和软件／GPU 共用；没有让
样式读取依赖某个平台后端，也没有把更新批处理、预热或手动释放转移到示例。

新增可选 [`Mxui.Imaging.SimdCodecs`](https://github.com/MicroSugarDeveloperOrg/mxui-extensions)（2026-12-25 起在扩展仓库，基座默认用系统解码），通过
`UseSimdCodecsImaging()` 接入既有图片管线，当前样例改为使用它。旧的 ImageSharp 模块和它的专用测试
已于 2026-12-24 移除。SimdCodecs 为纯托管 .NET 10 实现，静态注册，
不绑定 Skia，也没有软件／GPU 上传缓存互相借用。7 项图片定向测试覆盖透明 PNG、JPEG 导出、
方向与缩放、GIF／WebP 动画、预算、取消及缓存。完整 Gallery 图片页的蓝色气泡由 PNG 编码数据
实际解码，原程序化山形图片不能单独作为解码器验证证据。

#### 完整 Gallery 的非 AOT 与 AOT 对照

按用户补充要求进行一次 AOT 对照，不以 AOT 替代非 AOT 性能验收。两组均从仓库源代码构建，
使用 SDK 10.0.201、匹配的 10.0.5 Wasm 工具链、Release、Software、无调试器，先等待构建完成
再计量。浏览器视口固定为正常桌面 1280×720 CSS 像素，DPR 1.75，实际画布 2240×1260；
这是浏览器测试视口，不修改 `DrawingContentView`。两组完整 Gallery 均逐页操作 Button、Input、
DataGrid（20,000 行）、Effect、Popup，验证文字输入、表格滚动及 Scene 下拉展开／Escape 关闭。

| 实际鼠标操作 | Release 非 AOT | Release AOT |
| --- | ---: | ---: |
| 总览 → Button | 922.0 ms | 260.1 ms |
| Button → 总览 | 1892.5 ms | 514.4 ms |
| 总览 → Input | 1176.1 ms | 365.5 ms |
| Input → DataGrid | 1071.7 ms | 444.4 ms |
| DataGrid → Effect | 890.4 ms | 444.5 ms |
| Effect → Popup | 552.6 ms | 496.4 ms |
| 主按钮点击 | 7.9 ms | 2.6 ms |
| Scene 下拉框点击 | 1.5 ms | 1.2 ms |

表中为框架 `Scene.Input.PointerReleased` 的同步处理区间，包含切页业务调用和同步结算，
不等于工具往返时间或输入到屏幕最终呈现延迟。绘制发生在后续帧，计量快照有 500 ms 节流，
不能把最后一帧的缺失记录当作零开销。各阶段可嵌套，不能将绑定、模板、级联、布局耗时相加。
本轮为一次确定操作序列的观测值，不是多次采样的 P95 或全平台性能承诺。

返回总览的累计托管分配分别约 58.75／58.74 MB，AOT 没有消除对象创建规模。非 AOT 仍有近
两秒的总览切换，AOT 也有约半秒停顿，因此本轮不将完整 Gallery 性能标记为“流畅验收完成”。
继续优化应聚焦新页面绑定触发的模板／样式事务与资源订阅规模，而不是仅用 AOT 掩盖开销。

AOT 实际编译 62 个程序集，原生 Wasm 约 33.66 MB；同配置非 AOT 约 2.93 MB（均未压缩）。
构建保留工具链已有的 LLVM 环境变量提示；未执行全平台或完整 AOT 验收。Release 非 AOT 图片页
验证最终的显式 SimdCodecs 加载器；AOT 性能构建的图片辅助示例早于最后的标签／加载器调整，
上述对照页面未受该示例差异影响，不将其表述为最终 PNG 示例的 AOT 运行验收。

浏览器构建同时暴露本地文件监听能力的目标平台分析错误：共享 PickedFileStorage 在浏览器明确
不创建 FileSystemWatcher，也不声明 CanWatch，桌面行为不变。16 项本地文件监听／保存测试通过。
本轮定向计量只通过测试 targets 显式加入完整应用，正式输出不附带探针。

原始计量保存在 `Binary/test/Wasm.AotBuild/wasm-cascade-*.json`，图片证据为
`simdcodecs-gallery-png.png`。早期 Debug 记录使用部分增量重建的桥 DLL，不用于计算本轮优化
百分比。随后用当前 SDK 11.0.100-rc.3.26522.148／10.0.14 运行时重新编译全部依赖，完整 Gallery
的 Debug 非 AOT、Software、无调试器结果为：总览 → Button 2109.7 ms，Button → 总览
4387.0 ms（65,085,952 B 累计分配），普通按钮点击 11.8 ms。之后切换并检查 Input、DataGrid
滚动、Effect、Popup 和最终 PNG 图片页；测试中浏览器未报告警告或错误。Effect → Popup 另一次
切换为 2035.0 ms，Scene 下拉点击为 7.3 ms。工具在一段连续操作中超时重置，该段中间页的
逐次快照丢失，因此只保留功能观察，不补写其耗时。`wasm-cascade-debug-current.json` 的前
三条从已经返回的计量输出保存，其余含原始快照。

另保留 SDK 10.0.201／10.0.5、原生 `-O0` 重链接的 Debug 诊断记录：Button → 总览约 8.16 秒。
它不是当前 VS 运行时的直接复现条件，不与上面的 10.0.14 Debug 数据混算。上述结果均说明
新子树创建还有大量真实开销；本轮局部优化和定向测试通过不等于完整交互性能达标。
正式样例的输出需在测试后重新构建，不带 `CustomAfterMicrosoftCommonTargets` 的探针导入。
平台运行仅验证浏览器，其他平台共用实现、运行待验；
WebGL2／CanvasKit 保持独立后端，不用 Software 的运行结果冒充 GPU 实测。收尾时正式 Software、
NativeGpu（WebGL2）、SkiaGpu（CanvasKit）均重新编译成功，0 警告／0 错误；正式输出的资源
清单不含 Gallery 探针，依赖清单含 SimdCodecs、不含 ImageSharp，DrawControls DLL 哈希与当前
框架输出一致。本轮未附加 VS 调试器，未执行全平台运行或完整 AOT 验收。

## 项目与选择

配置包含 `Mxui.Sdk` 和所需框架包的 NuGet 源后，项目可以写成：

```xml
<Project Sdk="Mxui.Sdk/0.1.12">
  <PropertyGroup>
    <ApplicationId>com.example.myapp</ApplicationId>
    <MxuiPlatforms>WinForms;WinUI;GTK3;GTK4;Android;iOS;macOS;Wasm;HarmonyOS</MxuiPlatforms>
  </PropertyGroup>
</Project>
```

本仓库生成 SDK 包：

```powershell
dotnet pack Source/Tools/Mxui.Sdk -o Binary/packages
dotnet pack Source/Tools/Mxui.Templates -o Binary/packages
dotnet new install ./Binary/packages/MicroSugar.Mxui.Templates.0.1.10.nupkg
dotnet new mxui.single -n MyApp --backend software
```

SDK 包由 MSBuild 的 NuGet SDK 解析器解析，需将 `Binary/packages` 加入该应用的 NuGet 源。框架运行时包仍需可用的包源。开发源码方式可设置 `MXUI_SOURCE_ROOT` 或传入 `-p:MxuiSourceRoot=/path/to/mxui`，继续使用源码项目引用；SDK 本身仍由上述包源解析。

无需包源即可直接编译仓库示例，它通过相对路径导入同一套 SDK 文件：

源码导入示例在项目正文中同时声明由 SDK 选定的 `TargetFramework`，让 VS 在求值导入文件之前即可识别现代 C# 项目系统。不能仅保留普通路径 Import 而省略这一声明，否则双击 `.csproj` 可能被旧项目系统加载，出现空文件树。NuGet 方式的 `<Project Sdk="Mxui.Sdk/0.1.6">` 自身已有 SDK 标识，无需补充该声明。

```powershell
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -p:MxuiPlatform=WinForms
dotnet build Source/Samples/SingleProject/SingleProjectSample/SingleProjectSample.csproj -p:MxuiPlatform=Android
```

目标和绘制模式必须在 SDK 导入前确定。可使用命令行全局属性、VS 的 Platform，或项目目录中的 `Mxui.Platform.props`：

```xml
<Project>
  <PropertyGroup>
    <MxuiPlatform>WinForms</MxuiPlatform>
    <MxuiRenderMode>Software</MxuiRenderMode>
    <MxuiArchitecture>x64</MxuiArchitecture>
  </PropertyGroup>
</Project>
```

优先级是显式 `-p:MxuiPlatform`、有效的 VS Platform、选择文件、开发主机的默认宿主。默认宿主为 Windows 上的 WinForms、macOS 上的 macOS、Linux 上的 GTK3；这是未选择目标时的默认值，不是编译宏的依据。

SDK 根据宿主选择基础 SDK 和 TFM。Wasm 导入 `Microsoft.NET.Sdk.WebAssembly`；其他宿主导入 `Microsoft.NET.Sdk`，并启用相应平台属性。一个目标只还原其条件引用，不要求一次安装全部平台工作负载。当前版本使用 .NET 10 TFM，不接受应用另设 `TargetFrameworks`。

## 目录与宏

### 当前开发主机诊断

SDK 0.1.9 提供 `dotnet msbuild MyApp.csproj -target:MxuiDescribeTarget`；VS Code
0.1.14 可使用 `Mxui: Diagnose Selected Target`。诊断列出所选平台、绘制模式、
CPU、当前开发主机、能否本地运行及所需工具链。`MxuiCanRunOnCurrentHost`
只表示操作系统兼容，不探测工作负载、驱动、签名或设备是否已准备好，也不代表 F5 验收通过。

| 开发主机 | 可本地运行的目标（仍需相应依赖） |
| --- | --- |
| Windows | WinForms、WinUI、GTK3、GTK4、Android、Wasm、HarmonyOS |
| Linux | GTK3、GTK4、Android、Wasm、HarmonyOS |
| macOS | GTK3、GTK4、Android、iOS、macOS、Wasm、HarmonyOS |

不兼容的本地 `Run` 在进入启动阶段前报告 `MXUISDK011`，普通 `Build` 保留平台 SDK
原有的交叉编译／远程构建规则。Android 的 `Run` 委托 .NET Android SDK 执行安装与
Activity 启动；不会尝试用桌面 `dotnet exec` 运行 APK。IDE 断点和部署仍需相应调试组件。
VS Code 的 Build／Run／Diagnose 共用已选择的目标属性，路径含空格时仍以独立参数传递。

`Test-HostEnvironment.ps1` 覆盖 24 个模拟主机／平台组合和 Android 原生 Run 依赖；
这是构建契约检查，没有代替 Linux／macOS 上的实际编译和运行验证。

```text
MyApp.csproj
App.cs
MxuiStartup.cs
MainWindow.cs
Views/
ViewModels/
Resources/Styles/
Resources/Images/
Resources/Fonts/
Resources/Raw/
Platforms/WinForms/
Platforms/WinUI/
Platforms/GTK3/
Platforms/GTK4/
Platforms/Android/
Platforms/iOS/
Platforms/macOS/
Platforms/Wasm/
```

只有 `Platforms/当前宿主` 下的源码、MXAML、MXCSS 和原生资源进入当前构建。其他平台文件作为不可复制、不可发布的 None 项保留，方便在 IDE 中查看和编辑。

| 宿主 | 默认 TFM | .NET 11 TFM | 宏 |
| --- | --- | --- | --- |
| WinForms | net10.0-windows | net11.0-windows | MXUI_WINFORMS |
| WinUI | net10.0-windows10.0.19041.0 | net11.0-windows10.0.19041.0 | MXUI_WINUI |
| GTK3 | net10.0 | net11.0 | MXUI_GTK3 |
| GTK4 | net10.0 | net11.0 | MXUI_GTK4 |
| Android | net10.0-android | net11.0-android | MXUI_ANDROID |
| iOS | net10.0-ios | net11.0-ios | MXUI_IOS |
| macOS | net10.0-macos | net11.0-macos | MXUI_MACOS |
| Wasm | net10.0-browser | net11.0-browser | MXUI_WASM |

使用 .NET 11 SDK 和所选宿主对应的工作负载后，可通过 `-p:MxuiTargetFramework=net11.0` 构建 .NET 11 应用。

```powershell
dotnet build MyApp.csproj -p:MxuiPlatform=WinForms -p:MxuiTargetFramework=net11.0
dotnet build MyApp.csproj -p:MxuiPlatform=Wasm -p:MxuiRenderMode=Dom -p:MxuiTargetFramework=net11.0
```

也可在 `Mxui.Platform.props` 或 `Directory.Build.props` 中设置 `<MxuiTargetFramework>net11.0</MxuiTargetFramework>`。SDK 每次为一个宿主选择一个目标，自动追加平台后缀，并按框架隔离还原缓存和应用输出。切回默认目标时可省略该属性，或显式传入 `-p:MxuiTargetFramework=net10.0`。CSS 编译器、Wasm 开发启动器等构建工具继续使用 .NET 10 运行时。

实验性的 Wasm `NativeAotLlvm` 默认编译器适用于 .NET 10。以此模式构建 .NET 11 时，需要通过 `MxuiNativeAotLlvmVersion` 提供匹配的 .NET 11 编译器和运行时包版本。

公共宏为 `MXUI_SINGLE_PROJECT`。GTK 宏表示宿主，不表示 Linux；GTK 可以在 Windows 上使用。需要区分 GTK 所在操作系统时，沿用运行时操作系统判断或应用自己的 RID 条件。不要用仓库旧的构建主机宏替代这些宿主宏。

## 绘制与引用

`MxuiRenderMode` 支持 Software（默认）、NativeGpu、SkiaSoftware、SkiaGpu，以及仅用于 Wasm 的 Dom 原型。SDK 按平台及模式加入对应桥的引用；示例入口通过 `UseRender`、`UseNativeGPURender`、`UseSkiaRender`、`UseDomRender` 显式注册。`MXUI_RENDER_GPU` 与 `MXUI_RENDER_SKIA` 分别标记 GPU 和 Skia 选择，DOM 单独定义 `MXUI_RENDER_DOM`，不能与 GPU／Skia 混为同一默认表面。

```powershell
dotnet build MyApp.csproj -p:MxuiPlatform=WinForms -p:MxuiRenderMode=NativeGpu
dotnet build MyApp.csproj -p:MxuiPlatform=Android -p:MxuiRenderMode=SkiaGpu
```

Skia 和 Vulkan 的桥在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库，包名不变，使用包的应用不需要任何设置。只有用 `MxuiSourceRoot` 从源码构建、又选了 SkiaSoftware、SkiaGpu 或 Vulkan 时，要再用 `MxuiExtensionsSourceRoot` 指定该仓库的检出，否则报告 MXUISDK041。Wasm 的 SkiaGpu（CanvasKit）仍在 mxui 仓库，不需要它。

SDK 在软件模式中不注册或初始化可选 GPU 后端，不自动选择 Skia；GPU 失败不自动切换软件。平台原有的软件绘制承载语义保持不变。Wasm 的 SkiaSoftware 使用 CPU Skia 并通过 Canvas2D 提交像素，SkiaGpu 使用 CanvasKit。CPU Skia 需要对应 .NET 目标的 wasm-tools 来链接 SkiaSharp 和 HarfBuzzSharp 的原生库。底层平台的硬件及驱动能力限制继续适用。

默认引用可通过 `MxuiEnableDefaultReferences=false` 关闭，应用自行提供包及 `Use` 注册。SDK 默认不隐式增加 3D、Vulkan、媒体等可选功能。

### 可选 3D 开关（`MxuiEnableRender3D`）

在项目文件中设置 `<MxuiEnableRender3D>true</MxuiEnableRender3D>`（默认 `false`）后，SDK 会：

- 定义 `MXUI_RENDER_3D` 编译宏；
- 按当前 `MxuiPlatform` 自动引入对应的基座平台 3D 桥包（`WinForms` → `Mxui.WinForms.Render3D`、`WinUI` → `Mxui.WinUI.Render3D`、`GTK3` → `Mxui.GTK.Render3D`、`GTK4` → `Mxui.GTK4.Render3D`、`macOS` → `Mxui.macOS.Render3D`、`iOS` → `Mxui.iOS.Render3D`、`Android` → `Mxui.Android.Render3D`、`Wasm` 非 Dom 模式 → `Mxui.Wasm.Render3D`），不再需要按平台手写条件 `<PackageReference>`；
- 不隐式引入 `mxui-extensions` 中的扩展包（例如使用 `DrawingViewport3D` 时只需在 `.csproj` 中写一次无平台条件的 `<PackageReference Include="Mxui.DrawControls.3D" ... />`）；
- 与 `MxuiEnableVulkan=true` 同时开启时，**Vulkan 优先**（仅引用 `.Render3D.Vulkan`，不再重复引入非 Vulkan 的 `.Render3D`）；
- `LinuxDrm`、未开启 `MxuiEnableVulkan` 的 `HarmonyOS`、以及 `Wasm` 的 `Dom` 模式没有对应的基座 3D 桥包，直接报 `MXUISDK043`。

**应用入口注册**：每个平台 3D 桥包均已提供一行即可完成注册的 `builder.UseRender3D()`（Wasm 还支持 `builder.UseRender3D(worker: true)`），无需手写 `Render3DBackendRegistration`。显卡初始化或渲染出错时不会静默降级，应用可在 `RenderFailed` 中显式切换为软件渲染会话（如 `TriangleSurfaceSession`）。

只开 `MxuiEnableRender3D` 时写 `builder.UseRender3D()`。同时开了 `MxuiEnableVulkan` 时引用的是 Vulkan 桥包，注册方法是 `builder.UseVulkanRender()`；两个宏都会定义，所以先判断 Vulkan：

```csharp
#if MXUI_RENDER_VULKAN
builder.UseVulkanRender();
#elif MXUI_RENDER_3D
builder.UseRender3D();
#endif
```

**透明绘制顺序提示**：普通透明网格与实例化网格（`InstancedMesh`）分属不同渲染通道，不能交错排序；同心透明物体（例如外层玻璃与内层液体）可通过将两层同为普通网格或同为 `InstancedMesh` 并设置不同的 `Scene3DNode.RenderOrder` 固定先后顺序。

## 资源与生成代码

- 公共 Images、Fonts、Raw 作为 EmbeddedResource，逻辑名统一为 `RootNamespace.Resources.目录.文件名`，路径分隔符统一成点；例如 `MyApp.Resources.Raw.readme.txt`。图片解码及字体注册继续使用现有应用服务。
- 公共 Styles 中的 MXAML／MXCSS 沿用自动发现、静态生成和现有资源字典／Style API。应用显式加载主题或样式，不强制第三方主题。
- Android 的原生资源与 Assets 位于 `Platforms/Android/Resources`、`Platforms/Android/Assets`，清单位于相同平台目录。
- Apple 的 `Platforms/宿主/Resources` 映射 BundleResource，Info.plist 使用对应平台文件。
- WinUI 使用 `Platforms/WinUI/App.xaml` 和 `app.manifest`。共享 MXAML 在 WinUI 临时程序集编译之前生成。
- Wasm 沿用根 `wwwroot`，平台专用 `Platforms/Wasm/wwwroot` 通过 Link 映射。图标尺寸生成、原生资产目录转换等图像加工仍使用平台工具，SDK 不进行隐式解码或 GPU 回读。

中间目录根位置遵循 `Directory.Build.props` 中的 `BaseIntermediateOutputPath`（未设置时为项目目录下的 `obj/`），还原缓存在该根目录下追加 `宿主/绘制模式/配置/`，Windows 桌面目标再按 CPU 架构分目录；托管编译继续追加 TFM／RID。仓库 SingleProjectSample 因此使用 `.vs/Intermediate/SingleProjectSample/`，不再强制写入项目内的 `obj/`。请在 `Directory.Build.props` 或命令行配置该属性，项目正文在 SDK 导入后设置会晚于 NuGet 路径初始化。输出位于 `输出根/宿主/配置/绘制模式/TFM/RID/`。输出根依次取：`MxuiOutputRoot`；项目正文中设置的 `OutputPath` 或 `BaseOutputPath`；`Directory.Build.props` 或命令行设置的 `OutputPath` 或 `BaseOutputPath`；都没有时为项目目录下的 `bin/`。SDK 在输出根下按宿主、配置和绘制模式分目录，与 .NET SDK 在 `OutputPath` 后追加 TFM 的方式相同。多个应用共用同一个输出根时，同宿主、同配置、同模式的输出会落在同一目录，请为每个应用设不同的根。需要完全自行决定输出目录时设 `MxuiUseSdkOutputPaths=false`，SDK 不再改写 `OutputPath`。Mxui.Sdk 项目是应用，默认 `IsPackable=false`，项目可显式改为 `true`。Debug 与 Release、不同绘制模式、宿主及 Windows 架构的还原及生成代码相互隔离。

## IDE

VS 打开仓库根目录的 `SingleProjectSample.slnx`（与 `Microsugar.Mxui.slnx` 同级），示例直接运行现有 GallerySampleApp 与 GalleryWindow，共享其 MXAML／MXCSS、MVVM 页面和主题资源，不复制一份 Gallery 界面。

标准“解决方案平台”选择器支持宿主、CPU 和绘制模式组合，例如 `WinForms-x64-Software`、`WinForms-x86-NativeGpu`、`WinForms-x64-SkiaSoftware`、`WinForms-x64-SkiaGpu`，以及 `WinUI-x64-SkiaGpu`、`Android-SkiaGpu`、`GTK4-NativeGpu` 等。选择后按 F5；原有单独的 `WinForms`、`Android` 等目标仍保留。Debug／Release 继续使用标准配置，不用自造配置名破坏发布和热更新条件。

渲染选择决定编译引用，必须在构建前生效，不能只在 launchSettings 中增加命令行参数。启动下拉框使用当前已选构建目标；无需另外启动脚本或修改 csproj。NuGet SDK 工程的平台列表同样包含这些组合；创建的新模板解决方案也提供相同映射。SDK 对直接和 NuGet 动态加入的传递工程引用均移除宿主用途的 Platform，避免把组合名当作依赖库的 CPU 架构。

Windows CPU 支持 x64／x86／ARM64，可使用 `MxuiArchitecture` 或原有 PlatformTarget／RID 指定；冲突会报告 MXUISDK008。命令行也可以使用 `dotnet build MyApp.csproj -p:Platform=WinForms-x86-SkiaGpu`。选择文件里的目标仍按原有优先级工作；显式命令行属性具有最高优先级。真实运行要求机器具备相应架构运行时和平台原生库；选择列表不表示当前机器必定可以运行所有目标。

VS Code 安装 Mxui 0.1.12+ 后，使用 **Mxui: Select Single-Project Target** 选择宿主和绘制模式；选择写入 `Mxui.Platform.props`，保留其中其他属性。**Build Selected Target** 和 **Run Selected Target** 使用同一选择。调试期间不改目标；调试适配器及设备选择仍由对应 C#／Android／Apple／浏览器工具提供，命令本身不冒充跨平台调试适配器。

选择文件没有加入通用忽略规则：团队可以提交默认选择，也可以自行忽略它。源码导入与 NuGet SDK 引用复用同一套构建文件。

## 创建模板与可选 Vulkan

0.1.4 提供 `mxui.single`／`mxui.multi` 两种创建方式，原有 `mxui.singleproject`／`mxui.app`
保留为别名。两者的 `--backend` 接受 `software`、`nativegpu`、`skia`、`skiagpu`、`vulkan`。
single 保留八个平台目录；multi 默认创建共享库和八个平台宿主，也可用 `--platform` 只创建一个宿主。

Vulkan 是独立的原生 3D 扩展：`--backend vulkan` 设置 `MxuiRenderMode=NativeGpu` 和
`MxuiEnableVulkan=true`；`--backend skiagpu --vulkan` 则组合 Skia GPU 2D 与 Vulkan 3D。
生成的原生入口通过 `UseVulkanRender()` 接入，SDK 按当前宿主选择 `.Render3D.Vulkan` 桥和
`MXUI_RENDER_VULKAN` 宏。只有选择该扩展时才增加引用、恢复缓存和输出的 `Vulkan/` 子目录。
普通 2D 应用不会因此加载 Vulkan；显示 3D 内容仍需应用声明对应视口。Wasm 的 Vulkan 请求报告
MXUISDK009，不执行软件或其他 GPU 后端降级。Apple 使用已有 MoltenVK 原生部署规则。

默认选择写入 `Mxui.Platform.props`，仍兼容 VS Code 的目标选择器；显式命令行全局属性继续优先。
完整模板用法及原生依赖说明见 [创建模板文档](../Mxui.Templates/README.md)。

## Hot Reload 与发布

`MxuiEnableHotReload=true` 可沿用现有 Debug 热更新构建支持，应用仍通过 `UseHotReload` 及页面注册方式接入。Release、PublishAot、RunAOTCompilation 不引用 Hot Reload。SDK 不修改 AOT 发布策略，不增加运行期反射或平台扫描；发布按原平台工具及明确选中的渲染模式执行。

## 定向验证

```powershell
./Source/Tools/Mxui.Sdk/Test-Sdk.ps1
node --test Source/Tools/Mxui.Ide/tests/single-project.test.cjs
```

矩阵检查平台目录、宏、条件引用、资源逻辑名、SDK 选择、输出隔离、VS Platform、ARM64、Debug／Release／AOT 的 Hot Reload 约束及错误诊断。`-BuildSamples` 追加 WinForms 和 Android 的完整示例编译。使用 .NET 11 SDK 时，`-VerifyNet11` 核对八个宿主的双版本目标、缓存与输出隔离。其余宿主按可用工具执行编译或托管 Compile；真实 IDE 交互、实机运行和完整 AOT 验收继续暂缓。

2026-10-24 开发结果：31 个有效宿主／绘制模式组合求值通过；项目与解决方案的平台映射、NuGet 编译器提前导入时的 MXAML 筛选、资源隔离、ARM64 与发布条件引用检查通过。WinForms／Android 软件和 NativeGpu 配置、GTK3、GTK4、WinUI、Wasm 示例完整编译通过；macOS／iOS 仅托管 Compile 通过。6 项 VS Code 选择器测试、独立 SDK 包解析、生成应用编译及原有多工程模板创建检查通过。SDK 包核对了全部构建文件哈希，未包含运行时 DLL。记录位于 `Binary/SingleProject/checks`；这些结果不代表设备运行、IDE F5 或 AOT 验收。

2026-10-25 Gallery 接入与启动目标收尾：31 组宿主／模式和 24 组 VS CPU／模式求值通过，
组合解决方案映射、NuGet 动态传递引用的 Platform 隔离及 CPU 冲突诊断通过。WinForms x64 的
Software、NativeGpu、SkiaSoftware、SkiaGpu，以及 x86 的 Software、SkiaGpu 编译通过；
WinUI x64 SkiaGpu 编译通过。正常尺寸完整单项目 Gallery 的 WinForms 软件与 Skia GPU 页面
切换已运行检查，未缩小 DrawingContentView。SDK 与模板包更新为 0.1.2，隔离缓存中的新项目
创建、命名空间和 SDK 包解析检查通过。当时尚未执行真实 VS F5 的目标切换矩阵；后续进度见下。其他设备运行与完整 AOT 验收继续暂缓。

### VS F5 实测结果（2026-10-25）

使用 Visual Studio Enterprise 2026 Insiders 打开根目录的 `SingleProjectSample.slnx`，
通过标准“解决方案平台”切换目标并按 F5，保留完整 Gallery 正常窗口尺寸；没有从命令行启动应用。
运行检查包括页面切换、实际 apphost／CLR 位数及加载的后端模块。

| 模式 | WinForms x64 | WinForms x86 |
| --- | --- | --- |
| Software | F5 通过；GPU 回切后再次通过，未加载 Skia／Win2D | F5 通过，确认 32 位 CLR，未加载 Skia／Win2D |
| NativeGpu | 修复后 F5 回归通过，实际 Win2D／D3D11 | 修复后 F5 通过，实际 32 位 Win2D／D3D11 |
| SkiaSoftware | F5 通过 | F5 通过，实际 32 位 Skia |
| SkiaGpu | F5 通过，实际 Skia／GL | F5 通过，实际 32 位 Skia／GL |

发现并修复的开发问题：

- DXGI 的 LUID 是按 4 字节对齐的两个 DWORD；原描述结构使用 `long`，在 x86 的三个 SIZE_T
  字段后引入填充，错误读取全零身份。改为独立的低／高 32 位字段，保留原生身份校验。原生结构
  偏移、大小及枚举／指定硬件适配器往返在 x64、x86 测试进程中各 2 项通过，不读取 GPU 像素。
- VS 默认认为解决方案已构建全部引用；独立解决方案只有一个应用时，解决方案外的源码库只查询
  GetTargetPath，导致 F5 加载旧 DLL。SDK 现在为这些外部引用补充构建，并对源码模式禁用 CPS
  快速跳过，让 MSBuild 执行正常增量检查；不重复构建已有解决方案映射的库，不在设计时构建。
  外部引用调度定向测试及 55 组目标求值通过。软件与 GPU 的引用及初始化仍保持独立。

八组 WinForms 配置均通过 VS F5 构建、调试启动、完整 Gallery 呈现及页面导航检查。另做了
NativeGpu 两种架构的修复后回归，以及从 GPU 回切 x64 Software 的隔离检查。通过只更新
D3D11 源文件时间戳、保持文件哈希不变的方式，确认 F5 自动生成并加载新依赖 DLL；没有预先
使用命令行替代这次依赖重建。运行路径、PE／CLR 架构及后端模块记录位于
`Binary/SingleProject/checks/vs-f5-matrix.json`。

SDK 与模板包已生成 0.1.3，隔离缓存中的模板创建／SDK 解析检查通过，包内构建 targets 与
验证源码一致。SDK 包只包含构建层；D3D11 修复位于框架运行时源码，发布 NuGet 运行时包时也须
包含该修复。该次 WinForms 验证未覆盖 WinUI、其他设备与完整 AOT；WinUI 后续结果见下。

### WinUI VS F5 实测与 0.1.4（2026-10-25）

在同一个 `SingleProjectSample.slnx` 中，使用标准解决方案平台选择器并直接按 F5，
WinUI 的八种组合均完成构建、调试启动、完整 Gallery 正常窗口呈现和按钮页面导航。
没有缩小 DrawingContentView，没有使用命令行启动替代 F5。

| 模式 | WinUI x64 | WinUI x86 |
| --- | --- | --- |
| Software | 通过，未加载 Skia／NativeGpu 扩展桥 | 通过，实际 32 位 CLR；由 Skia 配置回切后仍隔离 |
| NativeGpu | 通过，实际 Win2D 扩展桥 | 通过，实际 32 位 Win2D／CLR；补做复测 |
| SkiaSoftware | 通过，实际 Skia 软件入口 | 通过，实际 32 位 Skia／CLR |
| SkiaGpu | 通过，实际 Skia／ANGLE | 通过，实际 32 位 Skia／ANGLE／CLR |

修复首次切换 WinUI 目标后的构建导入时序：CPS 求值时若目标缓存尚无 NuGet 构建导入，
在同一次 Build 中还原不能给已有求值补上 WinUI XAML targets，导致缺少生成的 Main 和
InitializeComponent。SDK 仅在 VS 非设计时构建且缺少该导入时，先还原，再以新项目实例
重新求值并构建一次。设计时、普通 CLI 和导入完整的增量构建不进入此路径。VS 初始自动还原
仍可能记录一条失败提示；本轮各目标均通过 SDK 的构建链路完成，不需再次按 F5 或运行旧程序。
最早发现问题时的软件目标在修复前曾重试；最终软件和其他模式结果以实际成功的 F5 会话为准。

实际进程路径、PE／CLR 架构和后端模块证据在 `Binary/SingleProject/checks/vs-f5-winui-matrix.json`。
软件模式仍使用 WinUI 基础呈现能力；隔离检查指没有加载 Skia 或 NativeGpu 扩展桥，
并不表示绕开 Windows／XAML 自身的 GPU 合成。

SDK／模板 0.1.4 已打包；五个 SDK 构建文件与 104 个模板文件的包内内容均与源码一致。
55 组原有宿主／CPU／模式求值，以及七个原生平台的 Vulkan 宏、桥与缓存隔离检查通过；
Wasm 不支持组合诊断、VS 外部引用调度和 Debug／Release／AOT 条件引用检查通过。
最终模板的 80 组 single／multi 宿主／后端检查、兼容别名及附加 Vulkan 选择通过；
生成的五种 WinForms 后端入口使用当前已构建框架编译，均为零警告／零错误。
NuGet SDK 隔离解析、新建 single 应用编译及 7 项 VS Code 选择器检查通过。
这些不是 Vulkan 硬件运行或完整 AOT 验收；其他设备与完整 AOT 继续暂缓。

### GTK、Android 与 WinUI x86 启动跟进（2026-10-25）

GTK3／GTK4 在 Windows 上的 Software、NativeGpu、SkiaSoftware、SkiaGpu 八组均完成
VS F5、完整 Gallery 正常窗口显示和按钮页面导航。进程路径与实际后端模块记录位于
`Binary/SingleProject/checks/vs-f5-gtk-matrix.json`。GTK3 SkiaSoftware 首次遇到生成代码
文件占用，重试后通过；本记录不表示该偶发并发写入问题已经根治，也不代表 Linux 运行验收。

Android 使用 Android SDK 自身的设备／调试器能力；不强制保留桌面 LaunchProfiles。
单项目与新建模板的解决方案为 Android 各绘制模式声明 Deploy，避免只生成程序集却不安装 APK。
首次目标切换时，SDK 同时检查缓存文件和实际导入的 AndroidX／WinUI 规则，缺失时还原并
重新求值一次。只存在 NuGet 缓存文件并不能证明当前 VS 项目实例已经导入规则。

WinUI x86 首帧慢的主要热点是重复创建 CanvasTextFormat，触发 Win2D 对自定义字体文件 URI
反复进行同步解析。Win2D 软件基础桥和 NativeGpu 共用绘制会话内有界格式池；明确行距的
格式保持独立，方向、对齐、语言与字体进入缓存键，会话结束统一释放。单行标签也避免重复
创建基线、宽度和最终显示探针；多行、裁剪及省略路径保留原有处理。

同一个完整 Gallery 的非 AOT Debug 采样中，原首帧在 20 秒采样结束时仍未完成，文本布局
累计已超过 14 秒；修复后文本布局约 0.50 秒，首帧绘制约 1.03 秒。采样进程从启动到首帧
结束约 9.2 秒，仍包含 Debug JIT、应用构建及 XAML 初始化，不能把 1 秒绘制时间当作完整
启动时间。记录为 `winui-x86-startup`、`winui-x86-format-pool` 的 nettrace／speedscope 文件。
22 项多行几何、方向／对齐及自定义字体相关定向测试通过；完整 AOT 验收继续暂缓。

Android API 35 x86_64 本地模拟器上，Software、NativeGpu、SkiaSoftware、SkiaGpu 均完成
实际 VS F5 部署、完整 Gallery 显示及按钮页面导航。早期 NativeGpu／SkiaSoftware 曾因
Android SDK 的 `Android.App.Fragment` 默认值掩盖缺少 AndroidX 导入而重试；修正检测后，
全新的 SkiaGpu 目标首次 F5 完成还原、构建、部署和启动。记录在
`Binary/SingleProject/checks/vs-f5-android-matrix.json`。窄屏下现有 Gallery 侧栏仍挤压正文，
本轮未调整视口或界面尺寸，不把启动／导航检查作为移动布局验收或模拟器性能结论。

Wasm 单项目与模板补齐浏览器 HTML／JS 入口，平台 wwwroot 的 ContentRoot 保留实际物理
目录。SDK 为没有自定义 runtimeconfig 的应用生成 `wasmHostProperties.mainAssembly`，
避免宿主选中输出目录中引用库的静态资源清单；用户提供的 runtimeconfig 保持原样。
输出路径在 NuGet 首次导入前就与 WebAssembly SDK 的无 RID 子目录规则一致，缺少浏览器
宿主规则的 IDE 构建也先重新求值。改名后的程序集配置和自定义配置保留有定向测试。

本机独立 WebAssembly SDK 的 VS Project 调试配置启动服务但不自动启动浏览器，
`launchBrowser`／`applicationUrl` 在该路径未生效；没有添加无效配置或用脚本掩盖。
浏览器检查使用 F5 服务输出的 HTTP 地址手动打开，分别记录服务启动与浏览器显示结果。
这与官方记录的独立 wasmbrowser 调试限制一致，后续 IDE 启动集成仍需单独收尾：
https://github.com/dotnet/runtime/issues/108585 。不涉及证书信任修改或安全警告绕过。

本轮 Wasm 检查结果须区分运行与调试入口：Software、NativeGpu 由 VS F5 启动服务后，
手动打开 HTTP 地址完成完整 Gallery 与按钮切页；SkiaGpu／CanvasKit 使用同一份已构建
应用经 `dotnet run --no-build` 启动，浏览器显示和切页正常，控制台无错误。三组均保持
1280×720 CSS 的正常浏览器视口，没有缩小 DrawingContentView，也没有自动切换后端。
记录在 `vs-f5-Wasm-Software.json`、`vs-f5-Wasm-NativeGpu.json` 与
`wasm-SkiaGpu-runtime.json`，不能将第三组标记为 VS F5 通过。

0.1.5 当时尚未完成的 IDE 启动事项（已由下述 0.1.6 开发启动器处理）：本机 VS 的 SkiaGpu Project 调试入口仍把浏览器程序集交给
桌面 dotnet 执行，出现 0x80008083／hostpolicy.dll 缺失；卸载并重新加载项目后仍复现。
CLI 正常求值的 RunArguments 指向 WasmAppHost，但模拟 VS 的
`ExcludeRestorePackageImports=true` 求值会失去 WebAssembly 宿主规则。
需要继续修复目标切换后的调试属性解析，并补齐自动打开浏览器；本轮没有更改 NuGet
还原排除规则或保留无效的 ComputeRunArguments 试验钩子。解决方案仍显示未知项目配置
映射提示，需与该 IDE 集成一起收尾。

SDK 与模板更新为 0.1.5，最终 55 组目标求值及 Wasm 主程序集改名／用户配置保留、
Android 调试能力与外部引用调度定向检查通过。隔离缓存中新建模板及 SDK 解析通过，
包内 5 个 SDK 文件与 107 个模板文件逐一匹配源码；本机 dotnet new 已更新为 0.1.5。
WinUI x86 Software／NativeGpu 修复后再次通过实际 VS F5、正常窗口与按钮切页，加载的
基础绘制桥／Win2D 与最新编译输出哈希一致；记录在
`vs-f5-winui-x86-software-format-pool.json` 和 `vs-f5-winui-x86-nativegpu-format-pool.json`。

### Wasm VS F5 与自动打开浏览器（0.1.6，2026-10-25）

Debug Wasm 使用 SDK 自带的 `Mxui.Wasm.Launcher`。SDK 直接提供稳定的 RunCommand／
RunArguments，CPS 排除 NuGet 导入时也不会退回执行浏览器程序集。正常构建将 WebAssembly
SDK 解析出的官方宿主命令、参数和工作目录写入各模式独立的 obj 配置；启动器只执行该命令，
不猜测 SDK 版本／NuGet 缓存位置，不改变绘制模式，也不向应用添加依赖。

收到官方宿主的本地 HTTP `App url:` 就绪通知后，只打开一次系统默认浏览器。查询参数保留，
HTTPS 开发证书不被自动信任或绕过。停止 VS 调试时，Windows job 会随启动器终止服务器；
浏览器不属于该 job，不会被连带关闭。普通取消与服务器退出码也保留。

可在项目中显式配置：

```xml
<PropertyGroup>
  <!-- 保留开发宿主，但不自动打开浏览器。 -->
  <MxuiWasmLaunchBrowser>false</MxuiWasmLaunchBrowser>
  <!-- 或完全使用原 WebAssembly SDK 的启动命令。 -->
  <!-- <MxuiUseWasmLauncher>false</MxuiUseWasmLauncher> -->
</PropertyGroup>
```

默认只在 Debug 且未启用 PublishAot／RunAOTCompilation 时接入；Release、AOT 编译和其他
原生平台不选择该入口。工具位于 SDK 包的 tools 目录，不进入应用引用、浏览器静态资源或
发布输出。配置缺失或工具损坏会明确报错，不切换 Software／GPU 后端。

定向检查包括：三模式普通／CPS 启动属性一致、配置隔离、自动打开开关、Release／AOT／
原生平台隔离、NuGet 包内工具解析，以及就绪 URL、退出码、取消、强制终止的进程释放。
完整 AOT 验收继续暂缓；本项不代表浏览器 C# 断点／Hot Reload 调试体验的完整验收。
本地创建模板已升级到 0.1.6；包用户使用 `Mxui.Sdk/0.1.6`，不需要为此升级 VS 扩展。

本机 `SingleProjectSample.slnx` 三组实际验证均通过：

| VS 解决方案平台 | 默认浏览器自动打开 | 完整 Gallery 与按钮切页 | 停止调试释放服务器 |
| --- | --- | --- | --- |
| Wasm-Software | 通过 | 通过 | 通过 |
| Wasm-NativeGpu（WebGL2） | 通过 | 通过 | 通过 |
| Wasm-SkiaGpu（CanvasKit） | 通过 | 通过 | 通过 |

均直接按 F5，不运行脚本或命令行代替启动。默认 Edge 新增 Gallery 页签；由于 Edge 桌面
控制授权超时，页面交互在 IAB 中使用同一个 F5 服务地址验证，保持正常 1280×720 CSS 视口。
Software／WebGL2 检查中出现过 CDP 操作超时，随后截图／无障碍快照确认已切到按钮页面，
控制台无错误；本轮只验证启动与功能，不宣称非 AOT 交互性能达标。记录为
`Binary/SingleProject/checks/vs-f5-Wasm-{Mode}-0.1.6.json`。

复现检查：`pwsh -File Source/Tools/Mxui.Sdk/Test-WasmLaunch.ps1`；进程生命周期测试：
`dotnet run --project Source/Tests/Wasm.Launcher.Tests/Wasm.Launcher.Tests.csproj`。
SDK 原有 55 组目标求值、模板创建及隔离缓存下的包内启动器解析也通过。源码模式下运行
启动器时不要同时重编译／重新打包该工具；应先停止调试，以免 Windows 占用正在执行的 DLL。

## 新建工程交付门禁

在已安装对应 .NET 工作负载的 Windows/macOS 桌面会话运行：

```sh
node Scripts/verify-singleproject-delivery.mjs
```

门禁新打包 SDK 与模板，在仓库外创建工程，先用空的独立包缓存核对 SDK 解析、版本一致性和平台源码隔离，再构建 Debug/Release Software 非 AOT。macOS 核对 Info.plist 的 CFBundleExecutable、执行权限和本机架构；Windows 核对可执行文件；两端均启动原生程序，等待测试专用 MainView 实际绘制并持续存活。探针只写入生成的测试工程，不修改正常模板或 Gallery，不主动刷新布局或焦点。

结果和逐步日志保存在 `TestResults/singleproject-delivery/`，任何缺包、缺执行文件或启动失败都会使门禁失败。框架库采用 `MxuiSourceRoot` 源码引用，因此结果证明已打包的 SDK/模板交付链，不代表全部框架 NuGet 包已发布可用。CI 同时在 Windows/macOS 执行；移动端和 Wasm 的安装/启动仍由各自验收承担。

### Linux DRM/KMS (opt in)

Create with `dotnet new mxui.single --platform linuxdrm --backend software`. Build with
`dotnet build -p:MxuiPlatform=LinuxDrm -p:RestoreAdditionalProjectSources=/absolute/path/to/feed`.
For an unpublished DRM build, set `-p:MxuiExtensionsVersion=<local-version>` and supply
the package on the local feed. For source builds set both
MxuiSourceRoot and MxuiExtensionsSourceRoot. The generated platform startup selects UseLinuxDrm.
Run only on a Linux seat with DRM and input access. Neither the host default nor the template's
`all` selection enables DRM.

### Foundation and extension versions

`MxuiVersion` selects the foundation release. The SDK uses the package versions
in that release’s manifest, including separately versioned HarmonyOS packages.
An entry without a version inherits `MxuiVersion`.

Automatic Skia, Vulkan, browser Skia Software and DRM references from the
extensions repository use the release’s tested extension version. Older
manifests default to the foundation version. To upgrade these packages together,
set this property in the application project and run `dotnet restore` again.

```xml
<PropertyGroup>
  <MxuiExtensionsVersion>1.0.0-rc.5</MxuiExtensionsVersion>
</PropertyGroup>
```
When upgrading from an earlier version, remove an old MxuiExtensionsVersion override to follow the SDK default or update it to 1.0.0-rc.5. The HarmonyOS packages use the same version as all others.


An explicit extension version lets NuGet resolve extension names absent from
the SDK list. MXUISDK012 still checks the foundation. Direct package references
and existing central PackageVersion entries take precedence. Source checkouts
use project references and ignore this setting.

### Foundation dependencies of extensions

At evaluation time the SDK adds references for the foundation packages reached
through known extension packages, using the selected foundation manifest.
This also works on a clean offline restore. Direct references and existing
central version entries take precedence, so you can explicitly select a newer
version. Keep explicit foundation references on the same release. For ordinary
projects, MXUISDK042 lists mismatched references at compile time. Add direct
references to those packages using the foundation release's versions.

When updating the supported extension batch, regenerate Sdk/ExtensionDependencies.props
with Update-ExtensionDependencies.ps1 using the extension packages.json, the
foundation release manifest and a directory of the published nuspec files named
by lowercase package ID. The graph covers that batch, not arbitrary third-party
packages. Test-TransitiveVersions.ps1 -Source <local-feed> checks GTK3 SkiaGpu
and Vulkan against actual releases.

## Portable shader effects

Place a uniquely named file such as Wave.mxshader under the application directory.
The SDK generates WaveEffect in the project root namespace. Numeric inputs precede
optional images in the constructor. Use named arguments, for example
`new WaveEffect(amount: .3, mask: image)`. Vector inputs use System.Numerics vectors.

```hlsl
param float Amount = 0.5;
param float4 Tint = 1;
image Mask;
float4 Main(float2 uv)
{
    float4 c = Source(uv + float2(0.035 * Amount * sin(uv.y * 25), 0));
    return c * Tint * Mask(uv).r;
}
```

Source samples premultiplied sRGB in element coordinates from (0,0) at the top
left to (1,1) at the bottom right. Outside this rectangle it returns transparent
black. Images clamp to the nearest edge. Size is in logical units and Scale is
pixels per unit. Declare helpers before callers. Fixed loops use
`for (int i = 0; i < 5; ++i)` with a positive literal limit up to 256. Use
`float(i)` in floating point arithmetic. Avoid nested loops and large numbers
of samples, especially on mobile GPUs. There is no runtime limit on shader time.
Backends without support display the unmodified content.
