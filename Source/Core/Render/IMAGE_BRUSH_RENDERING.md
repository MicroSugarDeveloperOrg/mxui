# Render 图片画笔设计

## 资源边界

控件背景使用 `Media.ImageBrush(ImageSource)`：它可以持有路径、编码字节或一次性流，解码和缓存由
平台 Handler 负责。即时绘制使用 `DrawingImageBrush(DrawingImage)`：传入资源已经解码，并拥有一份
不可变的 CPU 像素快照。两者不继承、不隐式转换，避免绘图期间访问文件、消费流或重复解码。

`DrawingImage` 当前固定为 RGBA32、straight alpha、sRGB。`FromRgba32` 复制调用方字节；`Decode`
通过已注册的图片解码器生成同样的 RGBA32 快照，并将不支持或损坏的编码归一为公开参数错误 `encoded`，
不向调用方暴露必须捕获的解码器异常类型。Core 资源只拥有托管数组，因此不实现 `IDisposable`。
平台会话可以按 `DrawingImage` 实例缓存原生位图，但缓存只能存活到会话结束，并由会话释放。
各后端的具体持有者、释放时机、自动验证边界与真实运行检查见
[`IMAGE_RESOURCE_LIFETIME.md`](IMAGE_RESOURCE_LIFETIME.md)。

`DrawingImageBrush` 构造参数按公开声明顺序验证：`image`、`source`、`stretch`、`tileModeX`、
`tileModeY`、`sampling`。源区域必须有限、非空并完全位于图片物理像素范围内；异常使用对应的公开
参数名。完整图片重载在进入相同验证路径前先拒绝 null `image`。这些规则已由 Core 契约测试锁定。

## 非平铺投影

`DrawingImageBrush.Source` 是物理图像像素区域，`brushBounds` 是逻辑像素视口。四种 `ImageStretch`
均以视口中心为锚点：`None` 保持源区域像素尺寸，`Fill` 独立拉伸两轴，`Uniform` 等比完整放入，
`UniformToFill` 等比铺满。目标矩形可以越过视口，后端必须裁剪到视口与填充形状的交集。

## 重复与镜像

X/Y 轴分别使用 `DrawingImageTileMode.None/Repeat/Mirror`：

- `None` 仅绘制居中的基准图块，视口其余区域透明。
- `Repeat` 以基准图块为索引 0，按图块宽或高向正负方向重复。
- `Mirror` 使用相同索引，奇数索引翻转该轴，偶数索引保持方向。负奇数同样翻转。

`DrawingImageBrushProjection.EnumerateTiles` 只返回与视口相交的完整图块，并通过 `FlipX/FlipY`
表达镜像。它不制造负源矩形，也不裁切边缘图块；平台在绘制时统一施加视口和形状裁剪。
投影会验证输入 bounds 及派生目标矩形的有限性；坐标或索引越界统一报告公开参数 `bounds`。
单次填充最多展开 65,536 个图块，超过时在返回首个图块前抛出 `InvalidOperationException`，避免极小图块
或极大视口造成无界 CPU、内存和原生绘制调用。该限制属于当前公共复杂度边界。
`EnumerateTiles` 在方法返回前完成这些验证，后端无需物化整个图块数组。六个会话缓存型后端均先取得
已验证的枚举，再创建或查询原生图片；Wasm 和 WinUI 原有调用顺序同样满足该边界。
Core 的 double 投影通过后，float 后端仍需验证原生表示。WinForms 与 Android 会在保存绘图状态和创建
图片缓存前遍历图块：画笔源区域无法表示时报告 `brush`，矩形或路径入口产生的图块无法表示时分别报告
`bounds` 或 `brushBounds`。Android 还预检每个图块的缩放及组合偏移；验证只枚举纯托管投影，不物化数组。

图块边界只是采样分区，不是可见几何边。逐块绘制的后端不得分别抗锯齿这些内部边界，否则分数 DPI、
非整数缩放或变换会在相邻图块之间留下半透明裂缝。WinForms 和 GTK3/GTK4 在图块局部关闭几何边界
抗锯齿，外层矩形或路径裁剪仍保留正常抗锯齿；状态必须随每次填充恢复。

## 采样

`DrawingImageBrush.Sampling` 默认为 `Linear`，也可以选择 `Nearest`。采样方式是画笔不可变值的一部分，
参与相等性和哈希；同一次填充的所有图块必须使用相同设置。直接图片绘制通过可选能力
`IImageSamplingDrawingContext` 使用同一规则，原 `IImageDrawingContext` 调用保持默认线性采样。
平台映射和像素验收容差见 `IMAGE_SAMPLING.md`。

## 可选能力与当前状态

图片画笔使用独立的 `IImageBrushDrawingContext`，不会扩大已有 `IImageDrawingContext` 或
`IBrushDrawingContext` 的承诺。调用方必须查询该接口。八个内置后端均已接入非平铺、重复和镜像路径。
WinForms、GTK、Android、WinUI 与 Apple 后端复用会话级 `DrawingImage` 原生缓存；Wasm 每次填充只建立一次临时
Canvas2D staging surface，再绘制 Core 已解析的全部图块。实现状态不等同于真实窗口或设备验证，尚未执行的
平台验收继续记录在 `ACCEPTANCE.md`。

WinForms 当前完整离屏测试 53/53 通过。图片画笔专项覆盖源区域、四种拉伸所依赖的 Core 投影、
Linear/Nearest、Repeat/Mirror、负方向图块、分数边界接缝、透明边缘、非均匀变换、矩形与 EvenOdd
路径孔洞裁剪、后续实色状态恢复、会话缓存复用/释放，以及公开异常参数名。合法空 bounds/空路径无操作；
非法 `bounds`、`brushBounds`、`path`、`fillRule`、`brush` 在创建原生资源前失败，且不会污染会话状态。

缓存型后端会在保存原生绘图状态、创建缓存或添加 XAML 图元之前，先完整枚举并验证本次调用的全部图块。
GTK3/GTK4、iOS/macOS 会预检每个目标矩形以及源到目标的缩放和组合偏移；WinForms、Android 还预检
float 原生表示范围；WinUI 预检相对 `ImageBrush` 的缩放和偏移。目标图块失败按入口报告 `bounds` 或
`brushBounds`，画笔源变换失败报告 `brush`。因此后续图块失败也不会留下前面图块的部分绘制或新增缓存。
