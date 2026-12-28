# DrawingPath 描边轮廓化设计

## 目标

`StrokeToPath` 把中心线路径和 `DrawingStrokeStyle` 转换为普通填充路径。结果可以继续用于 `FillContains`、
`Combine`、路径裁剪和各后端 `FillPath`，从而让描边面积进入现有纯托管 Geometry 流程。

当前覆盖 `DrawingStrokeStyle` 允许的全部组合（2026-10-10 扩展）：

- 实线：Flat、Round、Square 端点，Round、Bevel、Miter 连接及 MiterLimit。
- 虚线：Flat、Round、Square 端点，Round、Bevel、Miter 连接，以及每个子路径独立重置的 `DashOffset`。
- 三次曲线：先按逻辑坐标容差展平，再计算描边轮廓。
- 显式闭合：没有端点；接缝按连接样式处理。开放子路径不隐式闭合。

独立首尾端点不在现有 `DrawingStrokeStyle` 契约中；同一 Cap 应用于所有开放着色区间。

## API

```csharp
public const int DefaultStrokeMaximumCenterlineSegments = 2048;
public const int DefaultStrokeMaximumPrimitiveSegments = 8192;
public const int DefaultStrokeMaximumIntersections = 100000;

public DrawingPath StrokeToPath(
    DrawingStrokeStyle style,
    double flatteningTolerance = DrawingPath.DefaultFlatteningTolerance,
    double topologyTolerance = 1e-9,
    int maximumCenterlineSegments = DrawingPath.DefaultStrokeMaximumCenterlineSegments,
    int maximumPrimitiveSegments = DrawingPath.DefaultStrokeMaximumPrimitiveSegments,
    int maximumIntersections = DrawingPath.DefaultStrokeMaximumIntersections);
```

`style == null` 抛出 `ArgumentNullException`。两类容差必须有限且严格大于零，三个预算必须大于零；非法值抛出
`ArgumentOutOfRangeException`。预算内无法形成有效闭合轮廓属于实现错误或数值拓扑失败，抛出
`InvalidOperationException`，不返回部分结果。

## 几何语义

描边以中心线两侧各 `style.Width / 2` 构造，宽度使用路径当前逻辑坐标。它与现有 `StrokePath` 一致：先对路径
调用 `Transform` 再轮廓化，宽度仍是目标坐标中的固定逻辑宽度，不等价于把源坐标描边结果做非均匀缩放。

### 端点

- Flat：轮廓终止在中心线端点的法线处。
- Square：沿首尾切线各向外延伸半个线宽。
- Round：以中心线端点为圆心添加半圆，圆弧折线误差不超过 `flatteningTolerance`。

开放实线路径与虚线构造出的每个开放可见区间均应用 `style.Cap`。连续着色的闭合接缝应用 Join，不叠加端点。

### 连接

- Bevel：用外侧两个偏移端点和中心顶点形成斜切区域。
- Round：在外侧添加以顶点为圆心、半径为半线宽的圆扇区；近似误差不超过 `flatteningTolerance`。
- Miter：偏移边交点到顶点的距离不得超过 MiterLimit × 半线宽，否则回退 Bevel。
- 反向折返不能按共线点删除；归一化阶段按最终覆盖区域解决重叠。

连接只出现在两个相邻非零长度中心线段连续着色的位置。开放路径首尾没有连接；显式闭合路径的末段与首段
在接缝连续时应用连接。

### 虚线

虚线长度和偏移沿展平中心线累计，每个子路径从同一规范化 `DashOffset` 重新开始。可见区间跨过顶点时保持
连续，并在该顶点应用连接；空白区间跨过顶点时不创建连接。显式闭合接缝只有在接缝两侧都属于同一个连续
可见区间时才连接，否则两个可见区间分别以 `style.Cap` 端点结束。

零长度段不推进虚线相位。只包含 MoveTo、重复点或其他零长度段的子路径不产生描边面积。

## 输出规范

生成阶段先建立线段矩形、端点和连接等面积图元，再用现有平面分割内核求它们的几何并集。输出遵守
`DrawingPath.Combine` 的规范轮廓规则：

- 只包含 `MoveTo`、`LineTo`、`Close`，所有轮廓显式闭合。
- 外轮廓和孔洞方向规范化，连续重复点、共线中间点及零长度边被删除。
- 起点和轮廓顺序确定，因此相同输入得到相同命令序列。
- NonZero 与 EvenOdd 填充结果相同。
- 自交中心线、重叠虚线和急转弯按最终覆盖区域归一化，不保留原中心线的 figure 索引。
- 空或全零长度输入返回普通空路径，`Bounds == null`。

输出只拥有托管命令，不持有平台对象，也不实现 `IDisposable`。

## 容差与复杂度预算

`flatteningTolerance` 同时控制中心线三次曲线和 Round 端点/连接的折线误差。`topologyTolerance` 只用于交点、
共边和轮廓归并，不能代替曲线误差或线宽。

- `maximumCenterlineSegments` 限制展平后的中心线段和显式闭合边。
- `maximumPrimitiveSegments` 限制归一化前由偏移边、端点和连接生成的面积图元边数。
- `maximumIntersections` 限制平面分割的交点切分事件。

超限抛出 `InvalidOperationException`，消息必须指出对应预算。调用方可提高预算、增大展平容差、先调用
`Flatten(...).Simplify(...)`，或拆分业务路径。预算只控制资源消耗，不改变预算内结果。

轮廓化包含面积图元分配和 O(n²) 交点检测，应在路径或样式变化时执行并缓存结果，不应在每个绘制帧重复调用。

## 实现与验收顺序

1. 展平中心线，过滤零长度段并建立每个 figure 的累计距离。
2. 首先实现单线段 Flat/Round/Square 实线端点。
3. 加入多段线 Bevel/Round 连接及闭合接缝。
4. 按现有虚线相位规则切分可见区间，处理跨顶点和闭合接缝连续性。
5. 生成面积图元并通过平面分割内核归一化为确定轮廓。
6. 用 `FillContains` 对照现有 `StrokeContains`，再把输出接入共享后端填充场景。

契约测试至少覆盖水平/斜线、三种端点、两种连接、折返、显式闭合、曲线、虚线相位、奇数数组规范化、
跨顶点连续、闭合接缝中断、自交、多子路径、零长度路径、确定性、两种填充规则一致性和三个复杂度预算。

当前实现已完成并公开 `DrawingPath.StrokeToPath`：覆盖中心线展平、零长度过滤、Flat/Round/Square 端点、
Bevel/Round 连接、折返、虚线相位、跨顶点连接、每个 figure 相位重置和显式闭合接缝。面积图元通过平面
分割内核完成 Union 归一化，输出确定的外轮廓与孔洞，并使 NonZero 与 EvenOdd 得到相同区域。公开入口已锁定
两类容差、三类复杂度预算和空路径行为。结果已加入共享后端 `FillPath` 场景：WinForms GDI+ 离屏像素覆盖
Square 端点、连接、虚线间隙和闭合孔洞，GTK3/GTK4 使用同一场景且源码编译通过，Linux Cairo 执行保留。
