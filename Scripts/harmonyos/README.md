# HarmonyOS 5.0 (API 12+) 构建与验证

## 共享宿主

Sample、Gallery 和 Render 示例通过 `ProjectHarmonyOSHostShared.projitems` 将 [共享宿主](../../Source/Shared/ProjectHarmonyOSHostShared) 编入各自的应用程序集。3D、图表、媒体、截屏录屏和打印的鸿蒙示例在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions)，用 `MXUI_SOURCE_ROOT` 指定本仓库的检出，构建时把共享宿主同步到各自的 `hap/mxui`，所以先执行 `aot` 再执行 `hap`。应用入口提供 `CreateApplication()` 和日志标签。需要 ArkWeb 的应用引用 WebView 桥并设置 `MxuiHarmonyOSWebView=true`。应用的 `AssemblyName` 应与入口 CMake 的 `MXUI_APP` 一致。

Hvigor 从共享工程同步 ArkTS 实现和类型声明。修改共享源码时编辑 `Source/Shared/ProjectHarmonyOSHostShared`，生成的 `ets/mxui` 与 `generated.d.ts` 不提交。每个应用保留可供 Hvigor 首次扫描的 EntryAbility 和页面入口，窗口选项放在 `ets/Options.ets`。CMake 直接编译共享 C++ 源文件。

构建后在仓库根目录运行以下检查，确认包内含页面字节码、双 ABI 宿主和指定的应用库。仅检查宿主时省略 `--abi`。此检查不覆盖签名或设备运行。

```powershell
$sample = 'Source/Samples/Sample/Sample.HarmonyOS'
python Scripts/harmonyos/verify-host.py "$sample/Sample.HarmonyOS.csproj" "$sample/hap/entry/build/default/outputs/default/entry-default-unsigned.hap" --abi x86_64
```

## 单工程

`SingleProjectSample`、mxui-extensions 的 `ExtensionsSample` 与使用 `Mxui.Sdk` 的应用由 SDK 导入共享宿主和 AOT 规则，不需要手工导入 `.projitems`。目录和命令见 [Mxui.Sdk 说明](../../Source/Tools/Mxui.Sdk/README.md#harmonyos)。

新建应用用项目模板：`dotnet new mxui.single --platform harmonyos` 或 `dotnet new mxui.multi --platform harmonyos`，见[模板说明](../../Source/Tools/Mxui.Templates/README.md#harmonyos)。

2026-12-27 在 Windows 和 2in1 模拟器（x86_64）验证：只用本机打出的 `Mxui.*` 包，两种模板的应用都打出未签名 HAP 并显示首页。没有验证：arm64 真机、签名后的包，以及在 DevEco Studio 桌面上打开模板工程。

## Software 软件绘制

平台入口调用 `UseRender()` 注册 Software。单独验证时不要启用 `UseNativeGPURender()`。只有 Software 注册的 XComponent 使用窗口缓冲队列，OpenGL ES 和 Vulkan 保留各自的提交路径。

- 帧回调内由现有 `IDrawingSurfaceFeature.BeginDraw` 申请缓冲区，等待并关闭 acquire fence，检查 RGBA8888、像素尺寸和行跨度。OH_Drawing 位图直接引用映射的像素，绘制坐标使用逻辑单位。结束会话后由宿主在帧回调成功返回时提交。未关闭、中止、失效或绘制异常的帧归还队列。
- 软件窗口通过 `IRenderSurfaceDamageFeature` 接收脏区，按原生缓冲区序号累积错过的变化。`IDrawingSessionDamage` 向现有绘制器报告实际补画区域。新缓冲、尺寸或密度变化、失败恢复时全量重绘。外部 RGBA 预乘栅格帧走已有 `IRenderSurfaceRasterFrameFeature`。
- `UseRender(independentComposition: true)` 让符合条件的动画和惯性滚动在专用 GPU 线程上推进，UI 线程繁忙时仍保持流畅。它在绘制面上方叠加一个不接收输入的透明 XComponent，只用于软件绘制，与其他平台一致；`UseNativeGPURender()` 不提供。设备验证前默认关闭。窗口未就绪、没有硬件 GLES 或出错时自动使用原有的 UI 线程动画。
- 窗口与快照共用 OH_Drawing 上下文，覆盖变换、裁剪、图形、渐变、描边、图片采样、文本布局与命中、透明度、混合、模糊及阴影。阴影只捕获源图层，按缩放和效果预算检查尺寸。3D 投影直接使用画布的透视矩阵。布局绑定创建它的宿主和代次。绘制之外和离屏快照也能取得排版服务。自绘文字支持应用注册的字体、默认字体和后备字体，并能查询字体是否包含某个字符。字宽（`FontStretch`）和 OpenType 特性（`FontFeatures`）交给系统排版，字体没有对应字宽或特性时不变。系统缺少首字形指标时使用同一个排版对象提供的宽高和基线。
- 验收使用完整 Render 示例，检查组件目录、Checkbox 选择与取消、连续切页、主题切换、图片预览及关闭、横竖屏切换和后台恢复。核对日志中是否出现 Render failure，不能仅凭顶部原生导航变化判定自绘内容已更新。离线队列测试只测调度与资源协议。

## 系统平台服务

HarmonyOS 入口注册现有 Core 服务，ArkUI 共享宿主负责系统通知和原生对象的生命周期。应用通过原有服务查询当前值并订阅变化。首个窗口挂载前，设备和键盘信息可能为 `Unknown`。

- 系统偏好提供文字缩放。API 23 起可读取减少动效设置，读取不到时不声明该能力。自适应环境结合设备类型和实际输入更新，实体键盘接入状态与单个按键状态分别查询。旧系统无法区分虚拟与实体键盘时保留未知状态。
- 图片剪贴板通过 PixelMap 读写，读取支持 RGBA/BGRA 8888。读取受系统粘贴授权限制，见下一条。
- API 12 起，没有受限权限 `ohos.permission.READ_PASTEBOARD` 的应用不能直接读剪贴板。用户点击、触摸或按键后 2 秒内的读取被拒绝时，宿主在该位置显示系统粘贴按钮（`PasteButton`），用户点它即授权，读取随后继续。点别处、返回、窗口失焦或 10 秒内不操作则读取失败。自绘控件、原生按钮命令和应用代码都走同一条路，不需要另外处理。没有近期操作的读取直接失败，不显示按钮。不需要按钮时设 `HarmonyOSClipboard.AllowPastePrompt = false`。
- 剪贴板支持同时写入多种格式、应用自定义格式和文件。API 14 起同一内容的多种格式放在一条记录中，更早的系统每种格式一条记录，其他应用可能只读第一条。沙箱文件以系统 URI 发布，粘贴得到的文件以流读取，只在本次授权内有效。
- 打开文件时仅对 `file://docs/` 文档提供只读授权持久化入口。应用按需配置 `ohos.permission.FILE_ACCESS_PERSIST` 并显式请求持久化。恢复时重新激活并验证文件可读，授权失效时返回空结果。
- 拖放接收纯文本、HTML 和文件。文件以流的方式读取，只在本次拖放授权内有效，不提供本地路径。宿主将窗口坐标换算为内容区坐标，交由现有 `DragDrop` 路由决定是否接受。向外拖出由长按或鼠标拖动发起。

设备验收需分别验证设置变化、键盘热插拔、图片往返与拒绝访问、重启后恢复或撤销文件授权、跨应用拖入及离开。服务注册检查和契约测试不能替代这些操作。

## 主题与系统字号

应用把 `RequestedThemeVariant` 设为深色或浅色时，宿主用 `setColorMode` 让整个应用跟随，包括系统绘制的窗口标题栏、密码框图标和消息框。设回 `ThemeVariant.Default` 后重新跟随系统。从未指定主题的应用不会调用这个接口。

- **应用要带深色资源**，至少一项，例如 `entry/src/main/resources/dark/element/color.json` 里的启动窗口颜色。这是系统的规则：应用没有任何 `dark` 资源时，跟随系统的应用在深色下，系统绘制的部分仍是浅色。各示例都已带上。
- 应用固定主题期间，`SystemTheme` 仍是系统自己的明暗。API 24 起随系统更新；更早的系统在固定期间不通知，保留固定之前的值，设回 `Default` 时更新。
- 应用自己的 ArkTS 页面也会跟随。应用自己也调用 `setColorMode` 时，后调用的生效，`SystemTheme` 可能不准，请改用 `RequestedThemeVariant`。
- 文件选择、权限等由其他进程显示的界面，以及网页内容，不受影响。

原生 `TextBlock`、`TextBox` 和 `Button` 的字号是逻辑像素，不随系统字号改变，与 Android 一致。应用在 `app.json5` 的 `configuration` 里声明 `"fontSizeScale": "followSystem"` 后，`SystemUiPreferences.TextScaleFactor` 才是真实倍数，否则始终是 1。自绘文字用 `UseDrawingUiPreferences(DrawingUiPreferencePolicy.TextScale)` 选择跟随，这时同一页的原生文字不会一起放大，所以示例没有声明。

## 折叠屏

折叠屏的折痕通过 `window.GetWindowEnvironment()` 上报，用法与 Android 相同：`Current.LayoutFeatures` 列出穿过窗口的折痕，`GetUsableContentRegion` 选出不跨折痕的区域，`Changed` 在折叠状态、旋转或窗口位置变化时通知。

- 完全展开时 `Posture` 为 `Flat`，没有 `Division`，应用不用分栏。半折时为 `HalfOpened`，`Division` 给出分栏方向，`ReserveDivisionBounds` 为 true：系统建议整条折痕区域不放控件。三折屏同时显示三屏时有两条折痕，各有自己的状态。
- 折痕不在窗口里时（分屏的一侧、外屏、另一块屏幕）列表为空。手机的悬浮窗也为空：系统缩小显示它，但不提供缩放比例，算不出折痕的位置。没有折叠屏的设备上 `LayoutFeatures` 为 null。
- API 20 起使用系统按当前方向给出的折痕。更早的系统只给出一个固定方向的值，由桥按屏幕方向转换。它不区分旋转 180 度，折痕不在正中的设备可能差几十像素。

折叠、展开、旋转或分屏后，对话框等子窗口按打开时要求的大小和位置重新摆放：居中的重新居中，放不下的缩小并移回应用区域内，展开后恢复。电脑和平板的自由窗口由用户摆放，不处理。

ArkTS 的 `MxuiFold.ets` 只转发系统的值，换算在 `OhosFoldState`，由 `HarmonyOSFoldTests` 锁定。

## ArkUI 原生控件

- 在 SampleCore 的 TextBox 专项页输入中文并选择候选字，检查实时回显和程序赋值。切换到只读框时检查键盘收起、文本仍可选择且无法修改。切换密码、长度限制后核对原生状态。
- 在 ScrollViewer 专项页分别使用手势和按钮滚动。核对首尾可见行、视口与偏移回显。内容 Stack 只设置尺寸，位置由 ArkUI Scroll 管理。DidScroll 回调读取绝对偏移，使用 vp 回传给框架。ArkUI 共用滚动条显示模式，双轴自由滚动需要 API 20 及以上。
- HarmonyOS.ContractTests 覆盖双向绑定、原生回调去重、焦点与命令、卸载重挂及原生事件注销。模拟后端的重复事件耗时只反映托管路径。

### 原生控件的字体

- `TextBlock`、`TextBox`（含占位文字）和 `Button` 使用应用注册的字体、默认字体和后备字体。ArkUI 只从应用的全局字体集合中按名称查找，所以每个字体第一次使用时写入应用临时目录，再由 ArkTS 宿主同步加载一次。较大的字体会让首次使用它的页面多花一点时间。
- 名称中含逗号的已安装字体不能用于原生控件，因为 ArkUI 用逗号分隔字体名。
- `FontFeatures` 用于 `TextBlock` 和 `TextBox`。ArkUI 的按钮没有这项属性，三种控件都没有字宽属性，需要时使用自绘控件。
- 测量使用与控件相同的字体、字重、斜体、字距、OpenType 特性、行高和最大行数。

### Image 图片来源和资源归属

HarmonyOS 平台入口项目可用以下声明打包图片。逻辑名称与 `ImageSource.FromAsset("assets/image-demo.png")` 的参数一致。

```xml
<EmbeddedResource Include="../Assets/*.png" LogicalName="assets/%(Filename)%(Extension)" />
```

- 共享宿主从入口程序集打开嵌入资源，未命中时用系统资源管理器打开 HAP 的 `rawfile` 目录中的同名文件。两种资源都不需要指定显示尺寸。
- `FromFile` 支持沙箱绝对路径和 `file://` 地址，不支持网络地址。`FromBytes` 使用编码图片数据。`FromStream` 在 UI 线程从当前位置读到结尾，不关闭调用方流，同一个流再次显示时使用已读到的数据。
- 原生 `Image` 和自绘图片都用系统解码（`OH_ImageSourceNative`）。超过 64 KB 的图片在后台线程解码，加载期间尺寸按 0 计算。动图在原生 `Image` 中只显示第一帧。
- 来源无法读取或解码时图片区域保持空白，并触发 `Image.ImageFailed`，与其他平台一致。图片替换、清空及节点销毁时解除旧图引用并释放原生描述符和 PixelMap。
- 在 Sample 的 `SamplePage.ImageView` 横向检查四种 Stretch，依次切换字节、清空、流、损坏、资源。确认坏图不残留旧内容，有效来源可恢复，未指定宽高的图片按像素尺寸除以密度布局。

## ArkUI 原生无障碍

自绘内容沿用 `IRenderSurfaceSemanticFeature`。软件和 OpenGLES 使用同一个 XComponent 宿主。API 13–14 的原生回调没有实例参数，仅注册一个绘制面，API 15 起按实例路由。API 12 保留托管语义根。原始 Vulkan 渲染面没有自绘语义根。

- 系统根查询 `-1` 映射到虚拟根 `0`，根的父 ID 按 [XComponent 自绘协议](https://developer.huawei.com/consumer/en/doc/HarmonyOS-Guides/ndk-accessibility-xcomponent/) 固定为 `-2100000`。其余 ID 来自 `DrawingSemanticBridge`。节点矩形按绘制面分轴缩放为局部像素，ArkUI 合并子树时统一叠加屏幕偏移。按 ID 预取与方向导航遍历已呈现节点，按文本查找也可返回已加载的屏外逻辑条目。
- 读屏焦点与输入焦点独立。支持激活、滚动、调整范围值、设置文本、选区与光标。编辑偏移按 UTF-16 计算，密码使用框架脱敏文本。语义变更在帧后合并，实时区域和显式播报通过公告事件发送。共享宿主订阅系统无障碍状态，服务关闭时停止主动推送，原生查询仍可按需读取。
- 使用 `dotnet test Source/Tests/HarmonyOS.Render.Tests -c Release --filter FullyQualifiedName~HarmonyOSAccessibilityTests` 验证托管映射。在设备开启读屏后，使用完整 Gallery 检查焦点顺序、列表滚动、复选状态、只读与密码编辑框、弹窗作用域和实时播报。可从 `AceAccessibility` 核对注册，从 `MxuiAccessibility` 核对首次按 ID 查询状态。注册成功不能代替读屏验收。

## 多模态输入

软件、OpenGL ES 和 Vulkan 3D 视口共用 XComponent 事件源。宿主按 SDK 版本选择回调，修改原生声明后运行 `python Scripts/harmonyos/generate.py`，再用 `--check` 验证生成文件。基座的声明在 `Scripts/harmonyos/abi.tsv`，网页、扫码、媒体和拍摄的声明在各自工程旁的 `abi.tsv`，一次运行全部生成。其他仓库的库把自己的 `abi.tsv` 路径作为参数传入，`Abi.g.cs` 写在它旁边，命名空间取该工程的 `RootNamespace`。

- 触摸按变化的 ID 处理按下和抬起，移动时展开活动触点。原生像素转换为绘制面逻辑坐标，纳秒时间戳转换为毫秒。笔和橡皮擦归入 Pen，保留零压感及双轴倾角，API 15 起接入笔悬停移动。
- 鼠标支持进出、移动、左右中键、前进与后退键和双轴滚轮。来自鼠标的重复触摸事件会被过滤。XComponent 提供接触事件流，按设备、指针 ID 和按键维护绘制面内捕获。松开、主动释放、取消、失焦或卸载结束捕获。此机制不提供跨窗口系统级鼠标抓取。
- 实体按键通过窗口或输入视图上报，保留左右修饰键与重复状态。API 14 起通过 ArkUI 读取按键组合与当前布局的 Unicode 字符并回传 Handled，API 17 起读取轴事件修饰键，API 20 起读取鼠标修饰键快照。较低版本使用已按下的修饰键。仅在编辑器未处理按键、未组合输入且没有 Ctrl、Alt、Meta 修饰时转发可打印字符。API 12–13 的 XComponent 按键接口没有 Unicode，文本依赖 IME。
- 设备验收应分别使用外接键鼠、双指和压感笔。模拟器单指操作与离线事件测试不能代替真机验收。

## 系统输入法与自绘编辑器

软件和 OpenGL ES 绘制面通过同一个 `OhosSurfaceInput` 接入 `IRenderSurfaceTextEditingFeature`。共享宿主传入主窗口的系统 ID，窗口重建时更新注册。光标矩形按绘制面位置和密度转换为窗口内的物理像素。

- 文本、选区与预编辑区间使用 UTF-16 偏移。同步查询直接读取编辑器发布的不可变快照。左右上下文分别从选区起点向前、终点向后读取，不截断代理对。密码和 PIN 字段返回空上下文，选区通知只传等长掩码。
- `SetPreviewText(-1, -1)` 更新整个预编辑串。显式区间可标记原文或替换预编辑串的一部分。提交时保留原替换区间，取消时撤销预览。方向键和扩展编辑操作经现有按键路由交给上层。
- 自绘编辑器支持 `SoftKeyboard.For(window)` 的显示与隐藏。隐藏保留焦点和输入会话，光标刷新、普通聚焦和绘制面重建都不会重新弹出键盘。切换编辑器、用户再次点按该编辑器或调用 `Show()` 后恢复。`ReturnKey=Done` 走同一路径。`UseSystemSoftKeyboard=false` 的编辑器不建立系统输入会话，`Show()` 返回 `Rejected`。
- 页面用 `DrawingInputPaneAvoidance` 包裹 `DrawingScrollViewer` 后，键盘弹出时输入框会自动移到键盘上方。
- `HarmonyOS.Render.Tests` 通过 C ABI 回调和真实 `DrawingTextBox` 检查区间替换、提交与上下文读取。真机验收还需检查中文输入法候选窗位置、选区拖动、切换编辑器与后台恢复。

## 可选子桥

各子桥单独引用，需要的权限由应用在 `module.json5` 声明。桥只在用户操作触发时申请相机和麦克风权限。

| 子桥 | 注册 | 能力与限制 | 权限 |
| --- | --- | --- | --- |
| `Mxui.HarmonyOS.Printing` | `UseHarmonyOSPrinting()` | 生成 PDF 后打开系统打印面板。份数和页范围在面板中选择，结果是系统任务状态，不代表纸张已输出 | `ohos.permission.PRINT` |
| `Mxui.HarmonyOS.Scan` | `UseHarmonyOSScan()` | 相机 NV21 帧转 RGBA 供识别，不提供原生纹理预览 | `ohos.permission.CAMERA` |
| `Mxui.HarmonyOS.Media` | `UseMedia(() => new MediaHandlerProvider())` | 系统 AVPlayer 输出到 `MediaView`，也向 `DrawingMediaView` 提供 SDR 画面：`OutputKind` 为 `Gpu` 时在 OpenGL ES 绘制面内直接采样解码纹理，为 `Software` 时提供 8 位内存图片。HDR 只能用 `MediaView`；GPU 路径从 API 22 起能识别并拒绝 HDR。请求头需要 API 23，列表外的倍速需要 API 20 | 网络源需 `ohos.permission.INTERNET` |
| `Mxui.HarmonyOS.Capture` | `UseHarmonyOSCapture()` | 录制默认屏幕为 MP4，开始时由系统征得同意。截图限于应用自己的窗口 | 录制麦克风需 `ohos.permission.MICROPHONE`。录制时要切到其他应用的，再声明 `ohos.permission.KEEP_BACKGROUND_RUNNING`，并给 Ability 加 `"backgroundModes": ["audioRecording"]`，否则系统可能挂起应用 |
| `Mxui.HarmonyOS.Render3D.Vulkan` | `UseVulkanRender()` | 用 Vulkan 绘制 3D 视口，二维内容仍用软件或 OpenGL ES 绘制 | 无 |

这些子桥和 `Mxui.HarmonyOS.WebView` 都在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 仓库，示例也在那里：`MediaSample.HarmonyOS`、`CaptureSample.HarmonyOS`、`PrintSample.HarmonyOS`、`ChartSample.HarmonyOS`、`RenderSample.3D.HarmonyOS`，扫码和网页在 `ExtensionsSample` 中。示例使用本仓库的共享宿主和 AOT 规则，打包时要设置 `MXUI_SOURCE_ROOT`。

## 原生控件叠加

绘制面由一个 Stack 承载 XComponent，`DrawingNativeViewHost` 的内容放在其上方的裁剪容器中，适用于 Software、OpenGL ES 和 Vulkan。工厂返回值须为 `OhosArkUINode`。

## 多窗口

默认只有一个窗口。在 `UseHarmonyOS()` 之后调用 `UseMultiWindow()`，后续的 `Window` 以同一 UIAbility 的系统子窗口打开，适用于 2in1 和支持自由窗口的平板。

- 子窗口异步创建，页面挂载后才触发 `Shown`。`Owner` 决定父窗口，`CenterParent` 与 `CenterScreen` 都相对父窗口居中，`WindowStyle.None` 不带系统标题栏。
- 用户关闭窗口时先触发 `Closing`，取消后窗口保留。主窗口的标题栏关闭按钮需要 API 14，更早的系统不通知应用。主窗口销毁时子窗口随 UIAbility 结束。
- `Owner` 还在打开时，子窗口等它创建好再打开。`Owner` 没有打开过时，子窗口属于主窗口。手机只允许一层系统子窗口：从子窗口再打开的窗口在系统中属于主窗口，由宿主让它随 `Owner` 隐藏、显示和关闭。
- `ShowDialogAsync` 以模态方式打开子窗口。被禁用的窗口由宿主页面盖一层透明视图拦截触摸、鼠标和拖放，由系统按键过滤拦截键盘；点它、关闭它或按返回键都会激活对话框，但窗口仍可拖动和调整大小。应用切到后台时对话框保持打开。没有调用 `UseMultiWindow()` 时抛 `NotSupportedException`，不支持嵌套等待（`PushFrame`）。应用没有处理返回键时，最上层的对话框关闭，与点标题栏的关闭按钮相同：先触发 `Closing`，可以取消。实体键盘的 Esc 在系统里也是返回键。不是对话框的子窗口不受影响。
- 子窗口页面由共享宿主的 `MxuiWindow` 命名路由提供，应用不需要在 `main_pages.json` 中登记。
- `WebView` 在所属窗口的页面中显示。移到另一个窗口时重新加载当前网址，页面内的状态不保留。网页不能访问应用的文件，内联 HTML 不受影响。

## 向外拖出

`UseHarmonyOS()` 已注册拖出。场景设置 `SelectionDragModifiers` 后，触摸和手写笔长按 0.5 秒、鼠标按住所设修饰键拖动即可开始。文本、HTML 和文件会交给系统，其他自定义格式没有对应的系统类型，只含这类数据时不会开始系统拖动。结果只有复制和取消。

## 单窗生命周期与系统对话框

共享宿主把 UIAbility 前后台和主窗口焦点分别上报。窗口失焦时应用可以仍在前台。进入后台暂停呈现，恢复时重新读取窗口尺寸、密度与焦点。WindowStage 卸载时撤销订阅、解绑原生节点并结束宿主待处理请求。重新挂载复用同一个托管窗口，UIAbility 销毁时才执行应用关闭回调。

宿主始终使用沉浸式布局，由托管端按安全区避让内容（`AutoSafeAreaPadding`）。`Options.ets` 的 `FULLSCREEN` 只决定系统栏是否透明，不改变内容位置。

系统回调中的异常写入 hilog，并在界面线程交给应用的 `OnError`，不会越过原生边界。投递到界面线程的任务总是排队，每轮事件循环只处理当时已有的任务。

系统返回由入口页的 `onBackPress` 同步转发。自绘编辑器的软键盘可见时，返回先收起键盘并保留焦点，不进入应用。其余情况默认向窗口发送一对 Escape 按键事件，依据按下事件的 `Handled` 决定是否消费。应用可设置 `HarmonyOSContext.Windows.Primary` 对应窗口的 `BackHandler` 接管处理，返回 `false` 交还系统，设为 `null` 恢复默认路由。

文件对话框分别映射到选文件、选文件夹和保存。消息框按托管端提供的按钮顺序和结果码返回，未点击按钮的关闭返回 `None`。修改宿主协议时同步重建 NativeAOT 应用库和 HAP，避免混用不同版本。

## 工具链与构建脚本

- `native/ohos_runtime_shim.c`：拦截 `get_mempolicy`、`mbind` 和 `set_mempolicy`，通过 `-Wl,--wrap=syscall` 返回 `-1` 与 `ENOSYS`，避免沙箱 seccomp 以 `SIGSYS` 结束进程。
- `native/ohos_openssl.c` 和 `Build/HarmonyOS/openssl`：鸿蒙不提供应用可用的 OpenSSL，而 .NET 的哈希、随机数、加密和 HTTPS 都依赖它，找不到时会直接中止进程。应用库静态链接 OpenSSL 3.5.10，并通过 `-Wl,--wrap=dlopen`、`-Wl,--wrap=dlsym` 把 .NET 对 `libssl` 的查找指向这些函数，每种架构的应用库增大约 4 MB。宿主把 `SSL_CERT_DIR` 设为系统根证书目录，应用已设置时不覆盖。用户自行安装的证书不受信任。OpenSSL 采用 Apache 2.0 许可，发布应用时应附上 `Build/HarmonyOS/openssl/LICENSE.txt`。库由单独的 NuGet 包 `Mxui.Runtime.OpenSSL.HarmonyOS` 发布，版本写在 `Build/HarmonyOS/openssl/Version.props`，`Mxui.Sdk` 按这个版本引用；源码构建直接用仓库里的库，不需要这个包。
- `openssl/build.py` 和 `openssl/symbols.py`：只在维护时使用。升级 OpenSSL 时先更新 `build.py` 中的版本和哈希并重新编译，再运行 `symbols.py`，并更新 `Version.props` 中的版本。已发布的版本不能改内容，只改包时在版本后加第四段。鸿蒙包列入发布清单时，把 `Mxui.Runtime.OpenSSL.HarmonyOS` 一起列入，并在 `Build/Release/embedded-payloads.json` 登记四个 `.a` 文件的来源、许可和 SHA-256；它有自己的版本，发布脚本里按 MoltenVK 运行时包的方式处理。.NET 需要的函数变化时只运行 `symbols.py`，`verify-host.py` 会检查应用包是否缺少函数。
- `Build/Mxui.HarmonyOS.Aot.targets`：从 Windows、Linux、macOS 交叉链接 .NET 10 NativeAOT 库，并用 `llvm-readobj --needed-libs` 检查依赖。
- `build-ohos.ps1` 用于 Windows，`build-ohos.sh` 用于 Linux 和 macOS，子命令均为 `doctor`、`aot`、`hap`、`deploy`。

脚本默认构建 `Sample.HarmonyOS`。用 `-Project`（`--project`）选择其他工程时，HAP 目录取工程旁的 `Platforms/HarmonyOS/hap` 或 `hap`，也可用 `-HapDir`（`--hap-dir`）指定。`deploy` 从 HAP 工程读取包名和日志标签。

## 公共环境配置

请将 HarmonyOS 5.0（API 12+）工具链放在自选的目录，并设置：

- `OHOS_NDK_HOME`：指向 `.../ohos-ndk-5.0` 或 `.../sdk/default/openharmony/native`
- `OHOS_CLT_HOME`：指向 `.../ohos-clt-5.0`（Command Line Tools，包含 `hvigorw` / `ohpm` / `hdc`）

## 运行步骤

Windows：
```powershell
./Scripts/harmonyos/build-ohos.ps1 doctor
./Scripts/harmonyos/build-ohos.ps1 aot
./Scripts/harmonyos/build-ohos.ps1 hap
./Scripts/harmonyos/build-ohos.ps1 deploy
```

Linux / macOS：
```bash
./Scripts/harmonyos/build-ohos.sh doctor
./Scripts/harmonyos/build-ohos.sh aot
./Scripts/harmonyos/build-ohos.sh hap
./Scripts/harmonyos/build-ohos.sh deploy
```

## 模拟器 vs 真机验证边界

`entry/build-profile.json5` 已同时配置 `arm64-v8a`（真机 / Apple Silicon 模拟器）与 `x86_64`（Windows / Intel Mac 模拟器）。在没有实机阶段，可先用 DevEco HarmonyOS 5.0 模拟器推进大部分功能验证，但最终签收仍需 `arm64-v8a` 真机补验：

| 验证维度 | 模拟器是否可替代 | 说明 |
| --- | --- | --- |
| ABI 握手 / `uv_async` 派发 / `TMPDIR` / GC / `Task.Run` | ✅ 可验证 | 逻辑与架构无关 |
| `ArkUI_NativeNodeAPI_1` 布局 / 原生控件 / AvoidArea / 旋转与折叠 UI 流 | ✅ 可验证 | 适合日常功能迭代 |
| `OH_Drawing` 2D 与基础 GLES 3.0 渲染流程 | ⚠ 部分可验证 | 宿主 GPU 转译（ANGLE/SwiftShader/Lavapipe），像素细节与性能不代表 Kirin 实机 |
| seccomp 严格策略（`__NR_get_mempolicy` 等 `SIGSYS`） | ⚠ 不能替代终验 | 模拟器内核策略可能与零售真机不同，真机仍须复测 |
| Vulkan `VK_OHOS_surface` 驱动能力与扩展行为 | ❌ 不可替代 | 依赖真机 GPU 驱动实现 |
| 真实中文 IME / 手写笔压感 / 相机 / 折叠屏 `OHNativeWindow` 缓冲队列 | ❌ 不可替代 | 须在真机补验 |

## 可行性验证记录

三道门槛的探针工程已完成任务并从主线移除，源码保留在 `feat/harmonyos-phase0-spike` 分支，合入本分支的版本见 `6eb6d79ef` 及更早提交。

| 门槛 | 已通过 | 待验 |
| --- | --- | --- |
| 运行时、seccomp、沙箱 | x86_64 模拟器 | arm64-v8a 真机启动 `Sample.HarmonyOS`，确认无 `SIGSYS` 且可读写 `TMPDIR` |
| 交叉编译 | Windows 主机，双 ABI | Linux、macOS 主机执行 `aot` |
| 图形表面与驱动 | x86_64 模拟器上的 `OH_Drawing`、EGL/GLES3、`vkCreateSurfaceOHOS` | arm64-v8a 真机 |
