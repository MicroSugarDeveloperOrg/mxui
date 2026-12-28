# DrawingPath 圆弧便利 API

## API 与存储

```csharp
DrawingPathBuilder ArcTo(
    double centerX, double centerY, double radius,
    double startAngle, double sweepAngle);

DrawingPathBuilder EllipticalArcTo(
    double centerX, double centerY,
    double radiusX, double radiusY,
    double rotation,
    double startAngle, double sweepAngle);
```

两个方法都是 builder 便利能力，不增加 `DrawingPathCommandKind`。每段圆弧在构建时按不超过 90° 的区间拆分，
并用标准切线控制点转换为一至四段 `CubicTo`。圆弧属于三次贝塞尔近似；四分之一圆的最大径向误差约为半径的
0.027%。后续 Bounds、展平、命中、布尔运算、`StrokeToPath` 和八个后端继续处理已有三次曲线命令。

## 坐标和方向

- 角度单位为弧度。
- 坐标系沿用 Render 的 Y 向下逻辑坐标；未旋转椭圆的角度 0 位于中心右侧。
- 正 `sweepAngle` 顺时针，负值逆时针。
- `rotation` 表示椭圆局部 X 轴相对逻辑 X 轴的旋转；正值同样顺时针。
- 起始角和 rotation 会按 2π 归一化，避免巨大有限角度在逐段相加时继续放大。

当前 figure 的末点若不等于计算出的圆弧起点，builder 先生成一条 `LineTo` 再追加圆弧。调用方若不需要连接线，
应先 `MoveTo` 圆弧起点。连续圆弧可直接链式调用。

## 整圆与退化输入

- `sweepAngle` 的绝对值不得超过 2π；正负 2π 均生成四段三次曲线，最后端点精确复用起点。
- 零 sweep 是不修改 builder 的 no-op；其他参数仍先接受正常验证。
- 圆和椭圆半径必须有限且严格大于零。零半径不静默转换为直线或点。
- 中心、角度和旋转必须有限；生成控制点发生数值溢出时抛出 `ArgumentOutOfRangeException`。
- 所有生成命令先在局部完成验证，再一次性加入 builder；任何失败都不会留下连接线或部分圆弧。
- 与其他绘制命令相同，调用前必须已有开放的 `MoveTo` figure，`Close` 后需重新 `MoveTo`。

圆弧只拥有普通托管命令，不引入平台资源、释放规则或新的后端能力声明。

共享后端场景已用圆弧生成填充扇形：WinForms GDI+ 离屏像素验证通过，GTK3/GTK4 使用相同场景且源码编译
通过；Linux Cairo 像素执行仍按平台验收清单保留。
