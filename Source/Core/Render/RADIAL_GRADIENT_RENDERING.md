# Render 径向渐变设计

## 范围

`IBrushDrawingContext` 已接收抽象 `Brush`，因此不需要为径向渐变增加第二套即时绘制接口。
在任何后端开始声明 `RadialGradientBrush` 支持前，必须先满足本文的几何、色标和资源规则；
不能把首个色标、末个色标或一个普通线性渐变作为静默替代。

## 几何契约

一次填充总是以调用方传入的 `bounds` 为局部盒子。对 `RadialGradientBrush`：

- 圆心 `C` 为 `(bounds.X + Center.X * bounds.Width, bounds.Y + Center.Y * bounds.Height)`。
- 焦点 `O` 按相同方式由 `Origin` 得到。
- 椭圆半径为 `rx = RadiusX * bounds.Width`、`ry = RadiusY * bounds.Height`。
- 色标 `0` 位于 `O`；色标 `1` 位于以 `C` 为圆心、`rx`/`ry` 为半径的椭圆边界。

当 `O == C` 时，位置 `P` 的归一化取样坐标是
`sqrt(((P.X-C.X)/rx)^2 + ((P.Y-C.Y)/ry)^2)`。当 `O != C` 时，沿从 `O` 指向 `P`
的射线求其与该椭圆的交点 `B`，取样坐标为 `|P-O| / |B-O|`。R2 要求 `O` 严格位于椭圆内部，
以保证每条射线恰有一个向外的边界交点；结果钳制到 `[0,1]`；
同 offset 色标和 alpha 仍沿用 `LinearGradientSampler` 已定义的排序、硬边和逐通道插值规则。

矩形或路径为空时不绘制。`RadialGradientBrush` 构造已拒绝非有限圆心/焦点以及零/负/非有限半径；
后端还必须拒绝非有限 bounds。圆心允许在局部盒子之外，表示只截取渐变的一部分；偏心焦点在椭圆
外部或边界上不属于 R2，后端不得把它静默映射为其他几何。

## 能力分级

| 级别 | 可声明的行为 | 约束 |
| --- | --- | --- |
| R1 | 同心椭圆（`Origin == Center`） | 椭圆、任意色标、透明度、变换与路径裁剪均正确。 |
| R2 | 椭圆内部的偏心焦点 | 必须按上文射线定义绘制，不能只移动椭圆圆心。 |
| R3 | 近似 | 不能作为 `IBrushDrawingContext` 的径向支持声明；需独立、显式的近似能力以后再设计。 |

首个接入后端优先实现 R1。只有原生 API 可同时表达两圆/焦点与椭圆，或可在受控变换下保持上述
几何时，才进入 R2。WinForms `PathGradientBrush` 的 `FocusScales`、以及仅拥有中心点的原生 API
不满足 R2，不能用来声称支持偏心焦点。

## 后端接入顺序

1. **Wasm Canvas2D**：以 Canvas 的两圆径向渐变和受控坐标变换实现 R1，再验证 R2。
2. **Android**：R1 使用原生 shader，R2 使用按变换倍率采样的临时 BitmapShader，确保每帧清除 Shader。
3. **WinUI**：映射原生 `RadialGradientBrush`，先以实际 XAML 窗口验证 R1 和 `GradientOrigin` 的 R2。
4. **GTK3/GTK4**：已以 Cairo 两圆 pattern 和椭圆矩阵实现 R1/R2（2026-10-10）。
5. **iOS/macOS**：已以 CoreGraphics 两圆 shading 和椭圆坐标变换实现 R1/R2，待真实设备/窗口验收。
6. **WinForms**：已以 `PathGradientBrush` 实现 R1，并只在 bounds/path 与椭圆的外部差集填充末色；
   透明中心、重复 offset、未覆盖中心/边缘、非矩形与 EvenOdd 孔洞路径、旋转/非均匀缩放与外层路径裁剪和后续状态恢复已有离屏像素验证。R2 已增加精确射线采样位图分支，未使用 `FocusScales` 近似。

每个后端必须补矩形、显式 `brushBounds` 的路径、透明色标、重复 offset 硬边、裁剪/变换、隐藏恢复和
资源释放测试。真实窗口、浏览器或设备运行记录是能力矩阵从“待运行”变为“已验收”的必要条件。

## 2026-10-10 R2 补齐

GTK3／GTK4 使用 Cairo 两圆焦点渐变，归一化椭圆并使用 Pad；WinForms／Android 在 R2 分支使用共享精确射线采样。
焦点必须严格位于外椭圆内，边界／外部焦点明确失败。采样保留颜色停靠点、硬边、透明度、源形状和用户裁剪，
按当前物理变换倍率生成临时 RGBA 位图，原生位图／shader 在本次填充后释放；不进入持久图片缓存。
每轴最多 8,192 像素，总像素不超过 4,194,304（RGBA 数据 16 MiB），超限抛出 InvalidOperationException。
当前 R2 位图每次填充重建，不能将功能完成解读为 R2 动画性能已经优化；R1 继续使用原生原路径。
