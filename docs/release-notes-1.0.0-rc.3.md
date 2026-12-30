# Mxui 1.0.0-rc.3 发布说明

1.0 的第三个候选版，以新功能为主：自定义着色器、相机、扫码和麦克风，以及做大型表格用的底层类型。从 rc.2 升级只要改版本号，不需要改代码。

## 版本

| 包 | 版本 |
|---|---|
| 基座的包，包括 `Mxui.Sdk`、模板和样式编译器 | `1.0.0-rc.3` |
| 扩展包（Skia、Vulkan、媒体、相机、截图、打印等） | `1.0.0-rc.3`。接口在 `1.0.0` 之前仍可能调整 |
| `Mxui.Interactivity`、`Mxui.Composition`、`Mxui.Composition.Mxui` | `1.0.0-rc.3`，从这一版起与基座用同一个版本号，原来是 `0.1.0-preview.7` |
| 鸿蒙的包 `Mxui.HarmonyOS…`，包括扩展里的 | `0.1.0-preview.11`，接口仍可能变化 |

从 rc.2 升级时，把 `Mxui.Sdk`、`MxuiVersion` 和直接引用的扩展包都改成 `1.0.0-rc.3`。以前写过 `MxuiExtensionsVersion` 的应用，删掉它或改成 `1.0.0-rc.3`。

rc.2 的说明没有写清楚：`Mxui.Interactivity` 和两个 `Mxui.Composition` 包没有 `1.0.0-rc.2`，配合 rc.2 时请用 `0.1.0-preview.7`。

## 新增

- **自定义着色器**：在工程里放一个 `.mxshader` 文件，构建时生成一个效果类，放进 `DrawingElement.Effects` 就能用在任意自绘控件上，相当于 WPF 的 `ShaderEffect`。一份源码用于 Direct2D、Win2D、Metal、OpenGL、OpenGL ES、WebGL 2、Skia GPU 和 Vulkan；写错时构建报错，并指出行号。写法和对照表见[从 WPF ShaderEffect 迁移](wpf-shader-effect-migration.md)。
- **大型表格的底层类型**：`DrawingAxisLayout` 管理行高、列宽、隐藏、插入和删除，占用的内存只与改过的行列有关；`DrawingFrozenViewport` 计算冻结行列后的坐标和可见范围；`DrawingInlineTextEditor` 在一块画布上就地编辑文字。用来自己写电子表格一类的控件，普通表格仍用 `DrawingDataGrid`。
- **编译绑定支持只有 `init` 的属性**，例如 `record` 的成员：默认双向的绑定改为只读，不再报 CS8852。

### 扩展包

下面 22 个包第一次发布。

- **相机**：`Mxui.Camera`、`Mxui.DrawingCamera` 和各平台的相机包。预览、按相机的最大尺寸拍照、闪光、手电、变焦和点击对焦，设备不支持的会明确告诉应用。
- **扫码**：`Mxui.Scan`、`Mxui.DrawingScan`、`Mxui.Scan.ZXing`，识别图片或相机画面里的二维码和条码。`Mxui.Scan.SimdFace` 在本机检测人脸，浏览器用 `Mxui.Wasm.Scan.SimdFace`；只检测位置，不识别身份。
- **麦克风**：`Mxui.Microphone` 和各平台的麦克风包。录成 WAV、AAC 或浏览器的 WebM，也可以直接读声音数据；支持暂停、继续和取消。

相机和麦克风都要由应用在需要时请求权限，注册服务不会打开设备。

## 修复和改进

- **WinUI 自绘输入框**：输入中文时滚动页面，候选栏跟着光标移动。
- **用 NuGet 包编译 `LinuxDrm` 不再报 MXUISDK012**。rc.1 和 rc.2 的 `Mxui.Sdk` 漏登记了 `Mxui.Linux.Drm`。暂时不能升级时，在应用工程里写 `<MxuiExtensionsVersion Condition="'$(MxuiPlatform)' == 'LinuxDrm'">$(MxuiVersion)</MxuiExtensionsVersion>` 可以绕开（rc.1 请写 `0.1.0-preview.9`）。
- **应用用到的基座包统一到同一个版本**：以前引用较早的扩展包时，部分基座包会停在旧版本。
- **`Mxui.Headless` 的动画总在推进时间的那个线程上完成**。以前运行测试的线程带有会转到其他线程的同步上下文时，偶尔会在别的线程上完成，弹出层关不掉，测试时过时不过。
- **`Mxui.Headless` 可以推进含有带遮罩的 Lottie、渐变或描边文字的 SVG，以及 `DrawingPixelEffect` 的界面**，以前第一帧就抛 `NotSupportedException`。应用 30 秒内停不下来时，释放会话会抛出 `TimeoutException` 并带上测试里先发生的异常，不再一直等待。

### 扩展包

- **WinForms 播放视频不再需要高版本的目标框架**：`net10.0-windows` 就可以引用 `Mxui.WinForms.Media`，应用也不再带 Windows App SDK，示例的输出从 328 MB 减到 174 MB。
- `Mxui.WinForms.WebView` 与视频包一起引用时，不再报 APPX1101。
- 异常信息统一为英文。

## 已知限制

除上面已修复的，与 [1.0.0-rc.2](release-notes-1.0.0-rc.2.md) 相同。

- **着色器在软件绘制时没有效果**，控件照常显示；需要时可以改用 `DrawingPixelEffect`。WinUI 例外：它的 `Software` 模式使用 Win2D，着色器有效果。
- **带着色器的内容不能独立播放动画**，只有 macOS 和 iOS 的原生 GPU 绘制可以；其他平台自动用普通播放。
- **iOS 应用引用 `Mxui.DrawingDocuments.CodeAnalysis` 时，以 .NET 10 为目标的 Release 编译非常慢**：实测 34 分钟仍未完成，模拟器和真机目标都会遇到。原因在它使用的 Roslyn（`Microsoft.CodeAnalysis`），单独引用 Roslyn 也一样，以前的版本也有。不需要编译器级的代码着色就不要引用它；需要时加 `-p:TrimMode=full`，实测约 6 分钟，着色正常，但它会裁剪整个应用，请先测试应用的全部功能；也可以以 .NET 11 为目标，约 1 分钟。
- **iOS 和浏览器的 Release 构建**引用 `Mxui.DrawingDocuments.CodeAnalysis` 时，可能出现一条来自 `Microsoft.CodeAnalysis` 的 `IL2104` 警告，C# 着色显示正常。
- **输入中文时滚动页面**，GTK 3（IBus）和 WinForms 的候选栏要到下一次按键才跟上，这是系统输入法的行为。
- **Windows 相机**：拍照时预览停约 1.5 秒；录成 AAC 只支持 44.1 和 48 kHz。外接相机、变焦、手电和闪光没有在真实设备上验证过。
- **下面的相机和麦克风包能编译，但从来没有在真实设备上运行过，可能不能用**，用之前请先自己试，有问题欢迎开 issue：
  - 安卓：`Mxui.Android.Camera` 只在模拟器的虚拟相机上预览和拍照过；`Mxui.Android.Microphone` 只用合成声音编码过。
  - iOS 和 macOS：`Mxui.iOS.Camera`、`Mxui.macOS.Camera` 没有打开过相机；`Mxui.iOS.Microphone`、`Mxui.macOS.Microphone` 只用合成声音编码过。
  - Linux：`Mxui.GStreamer.Camera`、`Mxui.GStreamer.Microphone` 只用合成的画面和声音试过。
  - 浏览器：`Mxui.Wasm.Camera`、`Mxui.Wasm.Microphone` 只在 Chromium 的虚拟设备上试过。
  - 鸿蒙：`Mxui.HarmonyOS.Camera` 的较早版本在 Pura 70 上预览过，现在的包和拍照没有在手机上试过；`Mxui.HarmonyOS.Microphone` 只在模拟器上验证过系统编码器。
