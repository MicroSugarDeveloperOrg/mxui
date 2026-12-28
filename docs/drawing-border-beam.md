# BorderBeam 边框流光

设计依据：[Ant Design BorderBeam](https://ant.design/components/border-beam/) 与[官方样式实现](https://github.com/ant-design/ant-design/blob/master/components/border-beam/style/index.ts)。它是纯装饰效果，不替代焦点环、校验边框或业务状态提示。

## 使用

```csharp
var beam = new DrawingBorderBeam {
    Content = new DrawingBorder {
        Child = new DrawingTextBlock { Text = "工作空间概览" },
        Padding = new Thickness(24),
        BorderThickness = 1,
        CornerRadius = new CornerRadius(12)
    },
    Count = 2,
    Duration = TimeSpan.FromSeconds(6),
    BeamSize = 100,
    LineWidth = 1
};
```

| 属性 | 默认值 | 含义 |
| --- | --- | --- |
| Content / ContentTemplate | null | 使用标准内容控件的内容与模板 |
| IsBeamVisible | true | 单独显示/隐藏流光，隐藏即释放帧订阅 |
| Count | 1 | 均匀分布的光束数量，正整数 |
| Duration | 6 秒 | 匀速运行一圈的时间，必须大于零 |
| BeamSize | 100 | 对应 Ant Design 的 size，移动渐变正方形的边长，逻辑像素 |
| LineWidth | 1 | 光束线宽；零表示不绘制、不订阅帧 |
| Outset | null | 外扩距离；null 跟随实际内容 BorderThickness；0 适合裁剪容器 |
| BeamBrush | null | null 使用主题主色与悬停主色；支持 SolidColorBrush 或 LinearGradientBrush |

默认模板在内容外叠加无命中测试的流光层，不改变内容布局、点击、焦点或生命周期。内容的圆角和边框宽度发生变化时，装饰同步更新；在包装控件上通过样式、本地值或绑定显式设置 CornerRadius 可以覆盖流光圆角，沿用框架的属性优先级。Outset 不增加布局占位，外扩区域仍受祖先裁剪约束。

自定义渐变使用框架的不可变画笔，无需专用色标类型：

```csharp
beam.BeamBrush = new LinearGradientBrush(
    new GradientStop(0, Color.FromHtml("#1677ff")),
    new GradientStop(.52, Color.FromHtml("#36cfc9")),
    new GradientStop(1, Color.FromHtml("#95de64")));
```

色标偏移沿用框架的 0～1，依次代表光束头部到尾部，不采用网页字符串或百分数。样式层把色标映射至前 70%，保留最后 30% 用于透明渐隐。线性画笔的轴方向在此用作色板，不决定流光方向。

BeamSize 与 Ant Design 一样是正方形遮罩的边长，并非沿路径截取的弧长。过大的光段可能同时覆盖容器相对的两条边，建议小于容器短边的两倍。

悬停显示可以由应用或第三方主题控制 IsBeamVisible，不向所有业务控件添加专用状态：

```csharp
beam.IsBeamVisible = false;
void Hover(object? sender, DrawingRoutedPointerEventArgs args)
{
    if (args.Pointer.Device is PointerDeviceType.Mouse or PointerDeviceType.Unknown)
        beam.IsBeamVisible = (DrawingTree.GetVisualRoot(beam) as IDrawingPointerPresence)
            ?.IsMouseOver(beam) == true;
}
using var enter = DrawingTree.AddHandler(beam,
    DrawingInputRoutedEvents.PointerEntered, Hover, handledEventsToo: true);
using var exit = DrawingTree.AddHandler(beam,
    DrawingInputRoutedEvents.PointerExited, Hover, handledEventsToo: true);
```

这里使用路由事件覆盖内容子元素，并通过场景指针状态避免在子元素间移动时闪烁；订阅由所在页面或模板的生命周期释放，示例中的 using 范围需要覆盖使用期。

## 分层与生命周期

Core 中的 IDrawingBorderBeam 定义参数；DrawControls 的 DrawingBorderBeam 只提供参数验证和标准内容能力。第三方可以只为 DrawingBorderBeam 提供自己的 Template，不需要引用 DrawControls.Styles，也无需使用 AntDesignBorderBeamEffect。

默认样式在 DrawControls.Styles/DrawingBorderBeam.mxaml 中；AntDesignBorderBeamEffect 承担色板映射、路径采样、环形遮罩、帧订阅和清理。复用通用 DrawingGrid、DrawingContentPresenter，不新增功能 Presenter，也不新增全局注册器。绘制只使用框架的路径、渐变和变换接口，不包含平台分支或运行期反射。

圆角边框遮罩和采样路径按几何参数缓存，渐变画笔按色板缓存；每帧仅推进相位与采样位置，不创建离屏位图、模糊图层或独立计时器。描边遮罩确保流光不覆盖内容内部。

全局 DrawingAnimationsEnabled、场景 AnimationsEnabled 和 IsReducedMotionPreferred 都会生效。关闭或减少动效时隐藏流光并取消共享场景帧订阅；重新开启后从保留相位继续。透明色板、零线宽、空内容、隐藏、卸载、更换模板和 Dispose 都会停止无效工作。功能计时器不受影响。

效果需要绘制上下文支持 IPathClipDrawingContext 与 IBrushDrawingContext；能力不足时隐藏装饰并停止帧订阅，内容继续显示。

## 示例

共享示例「装饰 / BorderBeam 边框流光」包含基础、多束、渐变、线宽与速度、悬停显示、动态圆角及全局动效切换。
示例行容器允许默认边框外扩；裁剪容器中可以使用 `Outset = 0`。
