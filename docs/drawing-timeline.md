# Timeline 时间轴

`DrawingTimeline` 按顺序展示一组事件或记录。视觉规范与展示语义参考 [Ant Design Timeline](https://ant.design/components/timeline/)，数据、绑定、模板、布局和生命周期采用 Mxui 自身机制。

## 接入

`DrawingTimeline` 位于 DrawControls，默认主题随 `UseAntDesignTheme()` 注册。示例在组件画廊的“数据展示 / Timeline 时间轴”，源码 `RenderSampleTimeline.cs`。

```csharp
var timeline = new DrawingTimeline
{
    ItemsSource = viewModel.Events,
    ItemSelector = static data =>
    {
        var item = (EventViewModel)data!;
        return new DrawingTimelineInfo(item.Description, item.TimeText,
            TimelineColor.Success, IsLoading: item.IsLoading);
    },
    Mode = TimelineMode.Alternate
};
```

`ItemsSource`、`ItemSelector`、各模板和显示设置均为可绑定属性。支持集合通知和条目 `INotifyPropertyChanged`，移除/更换数据及释放控件时解除订阅。静态映射不反射读取模型属性。也可直接使用不可变 `DrawingTimelineInfo` 或可通知的 `DrawingTimelineEntry`；无通知集合可调用 `RefreshItems()`。

时间轴展示调用方提供的顺序，不自动排序。`IsReversed` 只改变展示顺序，`SourceIndex` 保留数据源索引，`DisplayIndex` 表示当前视觉顺序；最后一个展示条目不绘制后续轴线。重复引用的模型拥有独立容器。

## 外观与模板

- `Orientation`：默认纵向，可切换横向。
- `Mode`：`Start`、`End`、`Alternate`，按逻辑方向排列，支持 RTL。条目 `Placement` 可单独覆盖；交替顺序按展示索引计算。
- `Variant`：默认 `Outlined`，可选 `Filled`。
- 条目 `Color`：`Primary`、`Success`、`Error`、`Disabled`；`IndicatorBrush` 可覆盖主题节点颜色。
- `Title`：显示于内容对侧的时间/标签。`TitleWidth` 在纵向分列时指定逻辑起始列宽；零表示两侧均分。横向排列忽略该宽度。
- `IsLoading`：每条记录独立加载状态。默认主题绘制旋转节点；继续连接下一条记录时采用虚线。
- `ItemTemplate`、`TitleTemplate` 收到原始源条目作为数据，`IconTemplate` 收到条目 `Icon`。自定义内容中的按钮直接绑定 ViewModel 命令并遵循其 `CanExecute`；时间轴自身是展示控件，不引入人工选中状态或截获内容输入。

普通内容自动换行；视觉对象内容为借用对象，移除时分离但不 Dispose。模板工厂必须返回新的、未挂载视觉树。动态生成的容器与模板内容由生成者释放，源模型始终由调用方管理。

## 分层与第三方扩展

Core 定义 `IDrawingTimeline`、`IDrawingTimelinePresenter`、`IDrawingTimelinePresentationContext` 和数据快照。DrawControls 实现数据观察、`DrawingTimelinePresenter` 容器生成、`DrawingTimelineLayout` 通用插槽布局及 `DrawingTimelineItem`。Styles 仅提供主题、节点/轴线绘制和加载动效。

第三方模板可以使用 Core 的 Presenter 和布局，给 `DrawingTimelineItem` 提供自己的模板；也可以实现 `IDrawingTimelinePresenter` 并在 `PART_ItemsPresenter` 注册。`Attach` 返回模板作用域租约，`Synchronize` 刷新数据。模板撤销后 context 变为 inactive，不能继续读取宿主。仅使用第三方模板无需引用 DrawControls.Styles。

布局插槽通过 `DrawingTimelineLayout.Part` 指定 `Indicator`、`Title`、`Content`、`Rail`、`Decoration`。节点尺寸、间距、轴线厚度和起始距离由模板提供；布局不读取 Ant Design 资源。

## 动效

加载动效只在 Styles 中实现，使用场景共享帧时钟，不创建私有计时器。遵循 `DrawingAnimationsEnabled`、场景动效设置和 reduced motion；关闭时保留静态加载符号并释放帧订阅。隐藏、卸载、换模板及 Dispose 均清理帧工作，重新显示时按策略恢复。

