# Render 画笔填充设计

## 目标与边界

本阶段让即时绘制复用 Core 的 `Brush` 值对象，先支持 `SolidColorBrush` 和
`LinearGradientBrush` 的矩形、路径填充。径向渐变单列后续阶段：其偏心焦点在部分原生
后端不能精确表达，不能为了接口齐全而静默改变几何。

`IDrawingContext` 继续只承诺实色 API。需要画笔时调用方查询 `IBrushDrawingContext`；没有
声明该接口的后端不得假定可用。已声明接口的后端遇到不能精确实现的 Brush 子类型，抛
`NotSupportedException`，不回退成首末色、均色或近似坐标。

## 坐标规则

`FillRectangle(bounds, brush)` 的渐变局部盒子就是 `bounds`。`LinearGradientBrush` 的
`StartPoint` 与 `EndPoint` 是相对坐标，所以 `(0, 0.5) -> (1, 0.5)` 映射为该矩形的
左中点到右中点。随后整体绘图状态的仿射变换和裁剪照常生效。

`LinearGradientAxis.Resolve` 将相对端点一次性解析到调用方传入的逻辑 bounds；所有当前实现的即时绘制后端均通过它取得端点。相对端点允许落在 0 到 1 的范围之外，以便调用方延长渐变轴；Brush 构造拒绝非有限端点和零长度轴，解析器拒绝非有限坐标和负尺寸，因此非法几何不会落入原生 API。

路径没有稳定的隐含参考盒子：控制点包围盒、填充实际边界和原生路径 bounds 对曲线、空路径、
描边及数值舍入的结果都不同。因此 `FillPath` 显式接收 `brushBounds`。它必须是有限且非负的
逻辑矩形；空路径和空 bounds 都是不绘制。调用方可用自己的布局 bounds 来保持多路径之间渐变轴
一致。

## 色标、透明度与共享取样

Core 的 Brush 构造已经保证色标不可变、稳定排序且偏移量位于 `[0,1]`。原生渐变 API 能直接表达
色标时，后端按原顺序传递它们，包含同偏移量的硬边。颜色按 source-over 合成；插值空间遵循原生后端，
首轮不承诺 sRGB/线性色彩空间的逐像素一致性。

不能直接传递色标的后端必须复用 `LinearGradientSampler` 或实现与其等价的规则：取样位置钳制到
`[0,1]`；R、G、B、A 四个通道分别线性插值，并按最近整数舍入；取样位置恰好落在重复 offset 时选择
该组重复色标中的最后一个颜色，即硬边右侧颜色。iOS/macOS 的 `CGFunction` 回调采用此规则。不得以
等距色标、首末色或忽略 alpha 的方式替代。

## 实施顺序

1. **Wasm Canvas2D**：原生线性渐变支持任意色标、变换和路径，先实现并以 JavaScript mock
   锁定参数、裁剪及未声明能力的边界。
2. **WinForms GDI+**：用 `LinearGradientBrush` 加 `InterpolationColors`，每次调用创建并释放
   原生画笔；验证多色标、硬边与状态不泄漏。
3. **GTK3/GTK4 Cairo**：使用 `LinearGradient` pattern，调用后恢复 source pattern，避免污染
   后续实色绘制。
4. **Android / iOS / macOS / WinUI**：分别采用 Shader、CoreGraphics `CGShading` 和 XAML
   gradient。CoreGraphics 通过 `CGFunction` 保留任意色标位置；WinUI 的路径仍以图形树记录，画笔对象
   随发布 Canvas 生命周期释放。

每加入一个后端才将其标为 `IBrushDrawingContext`；不要求八个平台同时发布。

## 验收

纯托管契约由 `Source/Tests/Core.ContractTests/LinearGradientSamplerTests.cs` 锁定。当前实际执行
6/6 通过，覆盖 ARGB 四通道插值及舍入、重复 offset 的右侧硬边、NaN 和范围外取样收敛、
未覆盖轴端使用最近色标、越界相对端点，以及非法轴与 bounds。完整 `Core.ContractTests`
当前实际执行 503/503 通过。

WinForms 的 GDI+ 离屏验收当前实际执行渐变定向测试 8/8、完整 `WinForms.Render.Tests`
47/47 通过。它覆盖矩形局部 bounds、线性及径向 R1 透明色标的 source-over、重复 offset 硬边、未覆盖轴端、
线性及径向 R1 路径的显式 brush bounds、非矩形和 EvenOdd 孔洞裁剪、旋转与非均匀缩放下的外层路径裁剪、路径外不着色、后续实色绘制不受画笔状态污染，以及径向 R2
抛出 `NotSupportedException`。GDI+ 会在重复 offset 的栅格边界产生最多一个混色覆盖像素；边界两侧保持
对应纯色。理论位置恰好等于重复 offset 时选择右侧颜色的数值规则仍由 `LinearGradientSampler` 保证。
当首末色标不在 0/1 时，WinForms 映射会用最近色标显式补齐端点，以满足 `ColorBlend` 约束。

WinForms 在空 bounds 或空路径短路前仍验证所有参数：矩形错误分别报告 `bounds` 或 `brushBounds`，
非法填充规则报告 `fillRule`，null Brush 报告 `brush`，未知 Brush 始终抛出 `NotSupportedException`。
合法空几何不绘制；任何验证失败都不会改变 Graphics 状态或使会话失效。

WinForms 不跨调用缓存渐变原生对象。每次填充创建的 `LinearGradientBrush`、`PathGradientBrush`、
径向 `GraphicsPath`、外部差集 `Region` 和边缘 `SolidBrush` 都在调用结束时确定释放；线性/径向构造中途失败时释放已创建对象。
径向末色只填充 bounds/path 位于椭圆外的差集，不能先铺满目标再用透明渐变覆盖，否则透明中心会错误透出末色。
径向填充先释放依赖路径构造的 Brush，再释放构造几何；Graphics 的临时裁剪状态始终在 `finally`
中恢复。R2 在创建原生 Brush 和保存 Graphics 状态前拒绝，测试同时验证拒绝后会话仍可继续绘制。
这些规则覆盖单次调用的所有权；真实进程长期运行时的 GDI+ 私有堆增长仍属于手工压力验收。

- 两色和三色线性渐变，包含透明色标和同偏移量硬边。
- 非默认轴、越界相对坐标、平移/旋转/非均匀缩放与矩形/路径裁剪组合。
- 多次画笔、再画实色，确认原生 source/shader/brush 不泄漏。
- 空 bounds、负尺寸、非有限坐标、空路径、未知 Brush 均有明确结果。
- 资源测试确认会话结束时不保留 GDI+/Cairo/Shader/CoreGraphics 临时资源。

径向渐变、图像画笔、重复/镜像平铺、色彩空间、共享原生画笔缓存与 `TextLayout` 不属于本阶段。
