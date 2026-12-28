# Segmented 与统一动效开关

`DrawingSegmented` 是分段单选控件。本文同时说明应用级的动效开关，它对全部自绘控件生效。

## 使用 Segmented

```csharp
var segmented = new DrawingSegmented {
    ItemsSource = new[] { "Daily", "Weekly", "Monthly" },
    SelectedIndex = 1,
    Size = SegmentedSize.Medium
};
segmented.SelectionChanged += (_, _) => SaveViewMode(segmented.SelectedValue);
```

支持双向 SelectedIndex、SelectedItem、SelectedValue。普通数据的 SelectedValue 就是数据本身；DrawingSegmentedOption 可分别设置 Value、Label、IsEnabled。默认选择第一项，保持单选。ItemsSource 支持集合变更通知，选项属性变更也会更新显示。

IsBlock 等分水平宽度；Orientation 支持横向和纵向；IsRound 使用胶囊外观。标准 Small / Medium / Large 高度为 24 / 32 / 40，使用最小高度允许自定义 ItemTemplate 放入图标或多行内容。键盘支持方向键、Home / End，跳过禁用选项并遵循 RTL；鼠标输入和辅助功能选择由控件负责。

默认 Ant Design 模板提供明暗配色、悬停和文字颜色过渡、选中滑块阴影，以及 300ms cubic-bezier(0.645,0.045,0.355,1) 的位置/宽度过渡。连续选择会从当前可见位置接续，更换模板、卸载和关闭动效会清理旧动画。

## 应用统一开关

共享应用配置中调用，平台入口可用同一方法覆盖：

```csharp
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    builder.UseAntDesignTheme();
    builder.UseDrawingAnimations(false); // 低配置设备可以默认关闭
    builder.UseDrawingUiPreferences(DrawingUiPreferencePolicy.ReducedMotion);
}
```

运行时通过 MxuiApplication 实例控制所有关联场景：

```csharp
app.DrawingAnimationsEnabled = false;
app.DrawingAnimationsEnabled = true;
```

第三方应用实现可使用 Core 中的 IDrawingMotionPolicyHost。开关沿 DrawingApplicationScope 同步到关联的 DrawingScene，包括后续创建的场景，没有进程级宿主或额外注册表。遵循 UI 线程设置；应用作用域通过 Dispatcher 转发场景更新。

单个场景可额外关闭：

```csharp
scene.AnimationsEnabled = false;
```

全局关闭时，场景开启也不会绕过它。DrawingElement.AreAnimationsEnabled 是只读继承状态，IsMotionEnabled 同时考虑该状态和 IsReducedMotionPreferred。重新开启不会重放已完成的选中切换；Loading、Processing 等持续反馈会根据当前状态恢复。系统偏好需通过 UseDrawingUiPreferences 启用，也可以手工设置减少动态效果。

覆盖范围包括样式 keyframes、属性过渡、波纹、徽标脉冲、Loading、弹层动效、页面过渡、惯性滚动、显式 DrawingAnimationClock 动画、交互 Composition 动画以及 DrawingDecorationScheduler 发布。关闭时释放视觉帧工作，结束或撤销动画贡献，解除通知关闭延期；Message 自动关闭等功能计时不受影响。

DrawingAnimationClock 的有限动画到达终值，无限动画撤销。交互 Composition 动画按策略取消，保留有限 HoldFinalValue 的终值，其余恢复基础值；策略取消不会触发页面切换完成事件。各 API 自己的取消/完成任务语义不变。自定义视觉帧订阅应检查 IsMotionEnabled，功能帧订阅不应因关闭视觉动效而停止。

## 控件与样式边界

Core 提供 IDrawingSegmented、IDrawingSegmentedPresenter；DrawControls 提供选择、值同步、输入、语义、选项模型和通用 DrawingSegmentedPresenter。第三方模板可直接使用该 Presenter，也可实现接口。布局的 SelectedBounds 和 SelectedBoundsChanged 供模板装饰选中区域。

AntDesignSegmentedIndicator、颜色、尺寸、圆角和动效在 DrawControls.Styles。第三方模板只需为 DrawingSegmented 和 DrawingSegmentedItem 提供模板，不需要引用 Ant Design 样式库。模板替换保留数据和选择，释放旧容器、订阅、动画。动态容器由通用 Presenter 持有与退役，不累积历史容器。

同理，AntDesignBadgeIndicator 的折角/脉冲、AntDesignInteractionBorder 的波纹和 AntDesignOverlayBorder 的进出动画属于样式职责。核心控件保留计数、布局、点击/命令、弹层管理和通用关闭延期机制，撤除样式后功能仍可运行。

示例位于「数据录入 / Segmented 分段控制器」。

设计参考：[Ant Design Segmented](https://ant.design/components/segmented/) 与[官方样式源码](https://github.com/ant-design/ant-design/blob/master/components/segmented/style/index.ts)。

## 默认手势、命令、交互、请求事件

分段的轴向方向键与 Home、End 使用 SegmentMove 系列命令，移动前可用 SelectionRequested 否决。Space 和 Enter 使用 ConfirmInput。详见[常规控件输入清单和替换示例](control-gestures.md)。
