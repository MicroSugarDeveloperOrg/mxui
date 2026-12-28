# DrawingPath 展平几何快照

## 目的

`DrawingPath` 保存精确的线段和三次贝塞尔命令。填充命中、描边命中、长度计算和沿路径采样都需要先按给定
容差把曲线展平。一次性查询可直接调用 `DrawingPath`；交互命中、路径动画等重复查询应调用
`CreateGeometrySnapshot`，避免每次重新细分曲线和分配轮廓。

```csharp
var geometry = path.CreateGeometrySnapshot(
    flatteningTolerance: 0.1,
    maximumSegments: DrawingPath.DefaultGeometryMaximumSegments);
var length = geometry.Length;
var sample = geometry.GetPointAtDistance(length * progress);
var hit = geometry.FillContains(pointerPosition);
```

## 数据与生命周期

- 创建时复制出展平轮廓，后续不读取 builder，也不依赖源路径继续存活。
- `FlatteningTolerance` 在创建时固定；同一快照内所有查询使用相同近似精度。
- `Bounds` 沿用源路径包含三次曲线内部极值的精确边界，不从近似折线反推。
- `SegmentCount` 统计实际保存的非零长度折线段；显式闭合边计入，隐式填充闭合边不计入。
- 创建预算默认最多接受 65536 个展平段；直线、曲线细分段、零长度段和显式闭合边都消耗预算。
- 快照只拥有托管数据，不持有 GDI+、Cairo、Canvas、CoreGraphics 或浏览器对象，不实现 `IDisposable`。
- 公共状态不可变，查询只使用局部计算状态，因此同一实例可由多个线程并发读取。

框架不按路径和容差建立全局缓存。调用方明确保存快照即可控制内存与复用周期，普通托管引用释放后由 GC 回收。
创建时还会预计算每个子路径的段长表和全路径非零段累计距离表。预热后的 `FillContains`、`StrokeContains` 与
`GetPointAtDistance` 查询不重新展平，也不产生逐次托管分配；路径采样通过累计距离二分定位目标段。契约测试
以实线、虚线、填充和采样的重复查询线程分配计数保护这一行为。

## 查询与异常

`FillContains`、`StrokeContains` 和 `GetPointAtDistance` 的规则与 `DrawingPath` 对应方法一致。非法点、填充规则或
距离仍抛出 `ArgumentOutOfRangeException`；空路径和仅含零长度段的快照长度为零，采样时抛出
`InvalidOperationException`。创建时若容差不是有限正数，会立即拒绝。
`maximumSegments` 必须大于零；展平超过预算时，在构建段长与累计距离缓存前抛出 `InvalidOperationException`。
调用方可以提高预算，也可以增大展平容差或先简化源路径以减少内存占用。

采样累计距离忽略 `MoveTo` 跳跃和零长度段。距离零选择首个有效段的离开切线；距离恰好落在段边界或子路径
边界时选择到达该边界的段及其切线；总长度位置选择最后一个有效段。二分累计距离表仍保持这些规则，大规模
路径、多子路径、零长度段、首尾和越界距离均有契约覆盖。

快照不替代渲染后端的原生路径缓存，也不参与 `DrawingPath.Combine` 的拓扑运算。布尔运算需要两个输入的填充
规则、展平容差、拓扑容差和复杂度预算，应继续显式调用 `Combine`，再按查询频率为结果创建快照。
