# DrawingPath 路径布尔运算设计

## 目标与边界

路径布尔运算在 Core 中对填充区域执行 `Union`、`Intersect`、`Difference` 和 `Xor`，返回不持有平台资源的
新 `DrawingPath`。它服务于复合图形、裁剪区域预计算和命中区域复用，不调用 GDI+、CoreGraphics、Pango、
Win2D 或浏览器原生几何，因此同一输入在所有平台得到相同命令序列。

首版只处理面积几何。描边、端点、连接、虚线和线宽不参与运算；需要对描边轮廓做布尔运算时，应先通过
`StrokeToPath` 转为填充区域。该能力的契约及纯托管实现见 `STROKE_TO_PATH.md`。布尔结果不
保留三次曲线：输入曲线按指定容差展平，输出只包含 `MoveTo`、`LineTo` 和 `Close`。

## API

```csharp
public enum DrawingPathBooleanOperation
{
    Union,
    Intersect,
    Difference,
    Xor
}

public DrawingPath Combine(
    DrawingPath other,
    DrawingPathBooleanOperation operation,
    DrawingFillRule fillRule = DrawingFillRule.NonZero,
    DrawingFillRule otherFillRule = DrawingFillRule.NonZero,
    double flatteningTolerance = DrawingPath.DefaultFlatteningTolerance,
    double topologyTolerance = 1e-9,
    int maximumSegments = DrawingPath.DefaultBooleanMaximumSegments,
    int maximumIntersections = DrawingPath.DefaultBooleanMaximumIntersections);
```

`Difference` 始终表示 `this - other`。两个输入分别声明填充规则，因为 `DrawingPath` 自身只保存几何命令，
不保存绘制时选择的 `NonZero` 或 `EvenOdd`。未知操作、未知填充规则、非有限或非正容差必须抛出
`ArgumentOutOfRangeException`；`other == null` 抛出 `ArgumentNullException`。

## 区域语义

- 每个开放子路径按填充语义隐式闭合，与 `FillPath` 和 `FillContains` 一致。
- 只有点、重复点或共线边组成的子路径没有面积，不向结果贡献轮廓。
- 自相交路径先按自己的填充规则求面积，再参与两个操作数之间的布尔运算。
- 相切点和共边属于边界，不凭空产生面积；零面积碎片不进入输出。
- 空区域遵守集合恒等式，例如 `A Union Empty = A`、`A Intersect Empty = Empty`、
  `A Difference Empty = A`、`Empty Difference A = Empty`。
- 结果边界本身仍由 `FillContains` 的“边界算命中”规则处理。

## 两类容差

`flatteningTolerance` 只控制三次曲线到折线的最大近似误差，与现有填充命中和路径测量相同。

`topologyTolerance` 是逻辑像素中的顶点归并网格，用于稳定交点、共边分割和轮廓闭合。它不是描边宽度或
命中扩张半径，但顶点规范化可能让边界在该容差量级内轻微移动。距离小于该值的顶点会归并为同一个拓扑节点。
两者必须分开：默认 0.25 的曲线展平精度不能被误用为
0.25 像素的顶点吸附。业务若处理微米级或超大坐标，应显式选择与其坐标尺度匹配的拓扑容差。

## 输出规范

输出路径采用规范轮廓，使 `NonZero` 和 `EvenOdd` 填充都得到相同区域：

- y 向下坐标系中，外轮廓按顺时针输出，孔洞按逆时针输出。
- 每个轮廓移除连续重复点、共线中间点和零长度边，并显式 `Close()`。
- 起点选择该轮廓按 X、再按 Y 排序的最小顶点。
- 轮廓按最小 X、最小 Y、绝对面积降序及顶点序列排序，保证相同输入得到确定命令顺序。
- 空结果是命令数为零且 `Bounds == null` 的普通 `DrawingPath`。

规范化只改变轮廓表达，不承诺保留输入子路径编号、起点、方向、曲线控制点或命令数量。

## 实现方案

纯托管内核按以下阶段工作：

1. 分别按 `flatteningTolerance` 展平两个输入，并按各自填充规则保留面积语义。
2. 使用 `topologyTolerance` 规范顶点，将所有边在相交点及共边端点处分割为原子边。
3. 在每条原子边两侧取不跨越相邻边的测试点，使用两个输入的填充规则计算布尔表达式。
4. 只保留两侧结果状态不同的边，并把边定向为结果内部位于其左侧；重合边按方向抵消或去重。
5. 从定向边图追踪闭合轮廓，删除零面积环，计算包含层级并统一外轮廓/孔洞方向。
6. 规范起点和轮廓顺序，再创建新的不可变 `DrawingPath`。

首版可使用边对边相交检测，时间复杂度为 O(n²)，其中 n 是展平后的边数；文档不承诺大型 CAD 数据性能。
若实际控件场景证明需要，再替换为扫描线算法，公开结果语义不变。

为避免恶意或意外复杂路径阻塞 UI 线程，曲线展平在生成折线时就受 `maximumSegments` 限制，默认最多 2048 条
输入边；检查交叉、相切和共边端点时受 `maximumIntersections` 限制，默认最多 100000 个切分事件。上限必须
大于零。超限抛出 `InvalidOperationException`，消息会指出应提高哪个上限，或通过增大 `flatteningTolerance`、
预先简化路径来减少工作量。预算只控制计算资源，不改变预算内输入的集合语义。

当前实现已经接入公开 API 和上述平面分割流程。自动契约覆盖矩形分离、包含、部分重叠、完全相同、共享整边、
顶点相切、T 形接触、自相交、开放与退化子路径、相反绕向孔洞、两个操作数独立填充规则、三次曲线展平和
确定性输出及复杂度预算；四种集合操作均有覆盖。Geometry 测试总数持续增长，当前执行结果统一记录在
`GEOMETRY_CAPABILITIES.md`，避免本设计页保留过期计数。

## 验收矩阵

实现必须至少覆盖：

- 分离、包含、部分重叠和完全相同的矩形四种操作。
- 外轮廓与孔洞、NonZero 与 EvenOdd、相反绕向及多子路径。
- 共享整边、部分共边、仅顶点相切、T 形相交和交叉边。
- 自相交输入、开放子路径隐式闭合、退化子路径和空路径。
- 三次曲线展平、不同曲线容差和独立拓扑容差。
- 确定性命令顺序、输入不可变、结果 Bounds、FillContains 以及重复调用一致性。
- null、未知枚举、非法容差、非有限中间结果和无法闭合的拓扑图异常。

编译和这些契约测试只能验证托管区域语义。结果通过各后端 `FillPath` 绘制时，仍需用共享离屏场景确认轮廓
方向、孔洞和边缘像素；像素抗锯齿差异不反向改变 Core 的几何结果。
