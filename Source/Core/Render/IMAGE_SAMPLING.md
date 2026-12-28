# Render 图片采样规则

## 公共模式

通用 `MicroSugar.Mxui.Media.ImageSampling` 位于 Core，只有两档，并同时用于
`IImageSamplingDrawingContext.DrawImage`、`DrawingImageBrush.Sampling` 与自绘图片控件。
原 Render `DrawingImageSampling` 是公开 API 更名，不能用类型转发保留。模式如下：

- `Linear` 是默认值。后端必须启用相邻像素插值，适合照片、普通图标和非整数缩放。
- `Nearest` 必须关闭像素混合，选择最接近的源像素，适合像素画、调试图和整数倍缩放。后端若没有
  可保证该行为的原生能力，必须抛出 `NotSupportedException`，不得静默改用平滑采样。

当前不提供 `HighQuality`、三次或各向异性选项。这些名称在 GDI+、Canvas2D、Android、XAML、Cairo
和 CoreGraphics 中没有相同的核、色彩空间及边缘规则，作为公共枚举会制造无法兑现的一致性承诺。

## 平台映射

| 后端 | Linear | Nearest |
| --- | --- | --- |
| WinForms | `InterpolationMode.Bilinear` | `InterpolationMode.NearestNeighbor` |
| GTK3 / GTK4 | `Cairo.Filter.Bilinear` | `Cairo.Filter.Nearest` |
| Wasm | `imageSmoothingEnabled = true` | `imageSmoothingEnabled = false` |
| Android | `Paint.FilterBitmap = true` | `Paint.FilterBitmap = false` |
| WinUI | XAML 原生平滑采样 | 不支持，明确抛出 `NotSupportedException` |
| iOS / macOS | `CGInterpolationQuality.Medium` | `CGInterpolationQuality.None` |

采样设置属于单次图片操作。需要修改有状态原生上下文的后端必须在调用结束时恢复状态；图片画笔的所有
图块使用同一 `Sampling` 值。除 WinUI 的 `Nearest` 限制外，其余七个内置后端支持两档模式。
原有 `IImageDrawingContext.DrawImage(image, source, destination)` 保持不变并等价于 `Linear`；调用方只有
在需要显式模式时才查询 `IImageSamplingDrawingContext`，旧的第三方后端不受新增能力影响。

内置后端直接图片调用统一验证 `image`、`source`、`destination`、`sampling`，异常使用对应的公开
参数名。源或目标为空是合法无操作，并在像素复制、平台
互操作及原生缓存创建前返回。
非空矩形通过基础有限性检查后，后端还必须在创建资源前验证实际原生表示和源到目标变换。源矩形转换为
平台数值后退化为零时报告 `source`；缩放或偏移溢出时报告 `destination`。Wasm 将原始有限矩形直接交给
Canvas2D `drawImage`，不在托管层构造额外变换。

WinForms 的最近邻路径使用 `PixelOffsetMode.Half` 对齐像素中心，并用 `ImageAttributes` 的
`TileFlipXY` 延展图片边缘，避免 GDI+ 从源矩形外或图片外采入颜色；直接图片和图片画笔使用同一设置。
直接图片离屏回归还确认 Nearest 调用结束后会恢复调用前的 `InterpolationMode` 和
`PixelOffsetMode`；`image`、`source`、`destination`、`sampling` 在原生 Bitmap 建立前完成验证，
合法空源/目标矩形同样不建立缓存。
GTK3/GTK4 的 Cairo surface pattern 使用 `Extend.Pad`，避免线性放大单行/单列图片时把图片外透明黑色
混入内部。源矩形仍由目标裁剪和 pattern 变换限定；线性过滤在内部源边界附近允许读取相邻一个源像素。

## 边缘与比较规则

Core 像素是 straight-alpha sRGB，平台上传时可以转换为 premultiplied-alpha。像素验收先转换到
premultiplied RGBA 再比较，完全透明像素的 RGB 不参与比较。

- `Nearest`：在整数目标边界、整数倍轴对齐缩放和不透明源像素场景，图块内部颜色必须精确匹配；发生
  straight/premultiplied 往返时，每通道允许 1/255 的舍入差。
- `Linear`：不规定平台的精确插值核。均匀色块内部每通道容差为 1/255；颜色交界处只检查连续过渡、
  alpha 有界以及无黑边/色道交换，不用跨平台逐像素金图比较。
- 源区域给出几何采样范围。在线性模式的边界滤波足迹内，原生实现可能读取相邻的一个源像素；验收时
  将源边界对应的一个设备像素环排除出跨平台颜色比较。`Nearest` 不允许读取源区域外颜色。
- 旋转、非均匀缩放、非整数 DPI 和路径抗锯齿区域只验证裁剪、方向、连续性与状态恢复，不要求各平台
  产生完全相同的边缘像素。

以上容差只用于跨平台验收，不允许掩盖源/目标矩形错位、镜像奇偶错误、图块裂缝、透明黑边或绘图状态泄漏。

共享离屏用例使用双轴缩放 `(2,3)` 和非整数目标矩形：Nearest 从带哨兵列的 4×2 图片裁出中间 2×2，
分别通过直接图片和图片画笔验证源区域不会越界；Linear 将“透明红→不透明红”绘制到不透明蓝色背景，
要求存在过渡像素且红蓝通道总量保持有界，从而检测错误预乘导致的暗边。采样点均位于图块内部，避开
最近邻像素分界本身。
