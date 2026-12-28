# DrawingPathBuilder 常用形状助手

## API

```csharp
DrawingPathBuilder AddRectangle(Rect bounds);
DrawingPathBuilder AddEllipse(Rect bounds);
DrawingPathBuilder AddRoundedRectangle(Rect bounds, double radius);
DrawingPathBuilder AddRoundedRectangle(Rect bounds, CornerRadius cornerRadius);
```

这些方法只组合已有路径命令，不建立新的 Shape/Geometry 对象模型。每次调用都会追加一个新的显式闭合 figure；
即使 builder 之前存在开放 figure，也会以新的 `MoveTo` 开始形状，并在返回前 `Close`。因此返回后若要继续添加
普通线段或曲线，必须重新调用 `MoveTo`。

## 输入和几何规则

- bounds 的 X、Y、Width、Height、Right 和 Bottom 必须有限，Width 与 Height 必须严格大于零。
- `AddRectangle` 生成一个 MoveTo、三个 LineTo 和一个 Close。
- `AddEllipse` 使用 bounds 的中心与半轴，生成一个 MoveTo、四个 CubicTo 和一个 Close。它与圆弧 API 使用相同
  的三次贝塞尔近似误差。
- 圆角矩形的 `CornerRadius` 顺序沿用 Core 类型：左上、右上、右下、左下；每个值表示圆形角的半径。
- 负圆角按 `CornerRadius` 既有落地点语义归零；非有限圆角被拒绝。
- 当任一边两端的半径和超过该边长度时，四个角使用同一比例缩小。这样保留角之间的相对大小，并保证相邻
  圆弧之间的直线不会反向或交叉。
- 四角归零后，圆角矩形输出与 `AddRectangle` 完全相同的命令序列。

所有命令先在临时 builder 中构造和验证，再一次性追加到目标 builder。异常不会改变已有命令或开放状态。结果
只持有普通托管路径数据，所有后端继续回放既有 LineTo、CubicTo 和 Close。

共享后端场景已覆盖二次曲线拱形、圆弧扇形、椭圆中心/外接矩形角以及圆角矩形内部/裁切角。WinForms GDI+
离屏像素测试通过；GTK3/GTK4 同源场景已编译，Linux Cairo 执行保留。
