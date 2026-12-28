# 图片控件的平台能力对比

`MicroSugar.Mxui.Image` 用平台的原生控件显示图片。主要成员：

| 成员 | 说明 |
|---|---|
| `Source` | `ImageSource?`。支持文件、资源、字节和流四种来源。`null` 表示不显示 |
| `Stretch` | `ImageStretch`，默认 `Uniform`。决定图片如何放进控件，不影响控件的自然尺寸 |
| `ImageFailed` | 图片无法打开或解码时触发，在 UI 线程上，每个 `Source` 最多一次 |

## 1. 各平台的控件和尺寸

| 平台 | 原生控件 | 解码 | 自然尺寸 |
|---|---|---|---|
| WinForms | `PictureBox` | GDI+ `Bitmap` | 像素 ÷ 控件所在屏的缩放 |
| WinUI 3 | `Microsoft.UI.Xaml.Controls.Image` | `BitmapImage.SetSourceAsync` | 图片的像素数，直接作为逻辑尺寸 |
| Wasm | `<div>`，浏览器图片显示在其中 | 浏览器 | `naturalWidth`、`naturalHeight` |
| GTK3 | `Gtk.Image` | `Gdk.Pixbuf` | 像素 ÷ GTK 换算系数 |
| GTK4 | `Gtk.Picture` | `Gdk.Texture`，按显示尺寸解码，放大后重新解码 | 原图像素 ÷ GTK 换算系数 |
| Android | `Android.Widget.ImageView` | `BitmapFactory` | 像素 ÷ 屏幕密度 |
| iOS | `UIKit.UIImageView` | `UIImage` | `UIImage.Size` |
| macOS | `AppKit.NSImageView` | `NSImage` | `NSImage.Size` |
| HarmonyOS | ArkUI Image 节点 | 系统解码（`OH_ImageSourceNative`） | 像素 ÷ 窗口密度 |

没有设置 `Width` 或 `Height` 时，控件使用图片的自然尺寸。

## 2. 加载和失败

- 不超过 64 KB 的图片立即解码，避免图标闪烁。更大的图片在后台解码。WinUI 和 Wasm 总是异步加载。
- **加载期间自然尺寸为 0**，加载完成后重新布局。要避免布局跳动，请设置宽高。
- 加载中途更换 `Source` 时，旧图片的结果会被丢弃。
- 图片无法打开或解码时，区域保持空白，并触发 `ImageFailed`。
- 从流创建的来源在 UI 线程上读完，框架不关闭这个流。

## 3. `Stretch`

图例：`✅` 与定义一致，`⚠️` 用最接近的效果代替，`❌` 不支持。

| 平台 | `None`（1:1，超出裁剪） | `Fill`（变形铺满） | `Uniform`（等比完整显示） | `UniformToFill`（等比铺满，超出裁剪） |
|---|---|---|---|---|
| WinForms | `Normal` ✅ | `StretchImage` ✅ | `Zoom` ✅ | ⚠️ 按 `Uniform` 显示 |
| WinUI 3 | `None` ✅ | `Fill` ✅ | `Uniform` ✅ | `UniformToFill` ✅ |
| Wasm | `object-fit: none` ✅ | `fill` ✅ | `contain` ✅ | `cover` ✅ |
| GTK3 | 1:1 ⚠️ 不保证裁剪 | ❌ 1:1 | ❌ 1:1 | ❌ 1:1 |
| GTK4 | ⚠️ `ScaleDown` | `Fill` ✅ | `Contain` ✅ | `Cover` ✅ |
| Android | `Center` ✅ | `FitXy` ✅ | `FitCenter` ✅ | `CenterCrop` ✅ |
| iOS | `Center` ✅ | `ScaleToFill` ✅ | `ScaleAspectFit` ✅ | `ScaleAspectFill` ✅ |
| macOS | `NSImageScale.None` ✅ | `AxesIndependently` ✅ | `ProportionallyUpOrDown` ✅ | ⚠️ 按 `Uniform` 显示 |
| HarmonyOS | `NONE` ✅ | `FILL` ✅ | `CONTAIN` ✅ | `COVER` ✅ |

- **WinForms**：`PictureBox` 没有等比铺满并裁剪的模式。
- **GTK3**：`Gtk.Image` 不能缩放，四种值都按原始大小显示。超出的部分是否可见取决于父容器。
- **GTK4**：`ContentFit` 没有 1:1 并裁剪的值。`ScaleDown` 不放大图片，图片过大时会缩小而不是裁剪。

需要在所有平台上得到相同的缩放效果时，使用自绘图片控件。

## 4. 其他限制

- HarmonyOS 的动图只显示第一帧。来源、资源打包和其他限制见[图片来源和资源归属](../Scripts/harmonyos/README.md#image-图片来源和资源归属)。
- `Image` 与 `ImageBrush` 的尺寸算法不同：`ImageBrush` 只用图片尺寸计算比例，可以直接用像素；`Image` 的自然尺寸参与布局，必须换算成逻辑像素。修改平台实现时不要把两者统一。

## 5. 编写平台处理器

1. 处理器映射 `IImage` 的 `Source`、`Stretch`、`Width` 和 `Height`，并处理布局命令 `SetFrame`。Android 和 HarmonyOS 以 `MxuiPlatformCommands.Default` 为基础。
2. 在平台的 `ViewHandlerProvider` 中为 `IImage` 返回这个处理器。
3. 自己编写的处理器通过 `IMeasureCapability<ImageSource>` 提供自然尺寸，用 `UseCapability<IMeasureCapability<ImageSource>, ImageMeasurer>()` 注册。没有注册时，没有设置的宽高按 0 处理。
4. `Measure` 在布局过程中调用，必须同步返回，不能抛出异常。得不到尺寸时返回 `Size.Zero`，返回值使用逻辑像素。
5. macOS 的 `NSView` 默认不裁剪，处理器要设置 `WantsLayer` 和 `MasksToBounds`；iOS 要设置 `ClipsToBounds`。

框架自带的 WinUI 和 Wasm `ImageMeasurer` 总是返回 `Size.Zero`，因为这两个平台没有同步解码 API。这不影响 `Image`，它的自然尺寸来自已经加载的图片。
