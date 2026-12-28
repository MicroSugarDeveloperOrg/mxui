# DrawingStack

DrawingStack 是无 Handler 的可样式化线性布局容器，IDrawingStack 契约位于 Core/DrawingViews；不继承 Native IStackPanel。

```csharp
var stack = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = 10 };
stack.Children.Add(new DrawingButton { Content = "First", Width = 220, Height = 40 });
stack.Children.Add(new DrawingButton { Content = "Second", Width = 220, Height = 40 });
// 只给容器分配区域；子元素由容器测量和排布。
stack.Arrange(new Rect(0, 0, 450, 40));
```

- 默认 Vertical，Spacing 默认为 0，必须是有限非负数；方向必须是定义的枚举值。属性支持绑定。
- 主轴以无限约束测量子元素，按 DesiredSize（含 Margin）累计排列；仅相邻可见元素间增加 Spacing。
- 交叉轴提供容器宽/高作为槽位，子元素按自己的显式尺寸、Min/Max、Margin 和 Alignment 排布。
- Min/Max 约束内容尺寸，Margin 在约束后加回外部占位；Min 大于 Max 时 Min 优先。显式宽高由自绘基类统一处理，不要求自定义 MeasureOverride 重复实现。Arrange 槽位约束变化时重新测量，避免复用旧的期望尺寸。
- 自定义 MeasureOverride 必须返回有限非负内容尺寸；无限约束不代表可以返回无限期望尺寸。无效的 Spacing/Orientation 赋值遵循 BindableObject 验证规则：拒绝赋值并保留原值。
- 不可见或已销毁子元素不占位；IsEnabled=false 仍占位。主轴超出槽位时不按比例压缩，由 ClipToBounds 控制裁剪。
- 支持嵌套 Stack，以及实现 IDrawingElement 的第三方元素，不要求子元素继承 DrawingElement。
- 子尺寸、可见性、方向、间距和成员变化使布局失效；下次 UpdateLayout、绘制或命中更新布局。
- DrawingPanel 和 DrawingScene 仍保留绝对布局语义。把 Stack 放入 Scene 后，由调用方分配 Stack 的区域；共享示例根据 Scene.SizeChanged 同步区域。
- 按钮尚不根据文字自动测量，示例仍显式指定按钮 Width/Height。Grid、Padding、虚拟化和布局动画不属于本轮。
- 容器借用子元素，不改变原有生命周期、父链接、资源及释放规则。
