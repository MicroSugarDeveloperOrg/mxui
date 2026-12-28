# Divider 分割线与 Space 间距

`DrawingDivider` 用线条分隔内容，可带标题；`DrawingSpace` 按统一间距排列一组元素。视觉与交互语义参考 [Ant Design Divider](https://ant.design/components/divider/) 和 [Ant Design Space](https://ant.design/components/space/)。属性、绑定、内容模板与布局使用 Mxui 自身的机制。

## Divider

`DrawingDivider` 是无皮肤的内容控件。默认水平实线，支持标题 `Content` 和 `ContentTemplate`；普通 ViewModel、命令按钮、任意自绘内容均可作为模板数据。`Content`、方向、线型、标题位置等属性均可绑定，不要求 code-behind 业务事件。

```csharp
var divider = new DrawingDivider
{
    Content = "账户资料",
    TitlePlacement = DividerTitlePlacement.Start,
    Variant = DividerVariant.Dashed,
    Size = DrawingSpacingSize.Medium
};
```

- `Orientation`：水平或垂直。垂直时不显示标题。
- `Variant`：`Solid`、`Dashed`、`Dotted`。
- `TitlePlacement`：`Start`、`Center`、`End`，按逻辑方向支持 RTL。
- `TitleMargin`：标题靠近边缘一侧的线长，单位为逻辑像素；null 使用模板的相对边距，居中标题忽略该值。
- `IsPlain`：默认主题在标题样式与普通文字之间切换。
- `Size`：默认 Large；默认主题将水平外边距映射为 Small=8、Medium=16、Large=24。普通标题 16/Bold，Plain 14/Normal；垂直默认线高 14、左右外边距 8。
- `BorderBrush`、`BorderThickness`：默认主题的线色和粗细。应用本地值优先于主题预设。

Core 的 `DrawingDividerLayout` 只布局 `Before`、`Content`、`After` 插槽。模板通过 `DrawingDividerLayout.Part` 声明插槽；文字与线的间隔、相对边距等来自模板。`AntDesignDividerLine` 只负责线型绘制，位于 Styles。第三方模板可以直接使用普通 `DrawingContentPresenter` 或替换整个布局，无需引用 Ant Design 库。

## Space

`DrawingSpace` 是布局容器，复用 `DrawingItemsControl` 的数据生成与增量更新。静态自绘元素使用 `Children`；业务集合使用 `ItemsSource` 和 `ItemTemplate`。默认模板工厂必须创建新视觉对象，源模型始终为借用数据。

```csharp
var space = new DrawingSpace
{
    Wrap = true,
    ColumnSpacing = 12,
    RowSpacing = 16,
    ItemsSource = viewModel.Actions,
    ItemTemplate = new DrawingDataTemplate(data =>
    {
        var item = (ActionViewModel)data!;
        return new DrawingButton { Content = item.Title, Command = item.Execute };
    })
};
```

模板中会变化的模型属性使用 `TypedBinding`，模板根的 DataContext 保留原始源条目。无显式模板时，可用静态 `ItemTextSelector` 映射普通模型到文字；自动观察条目通知，并在移除、更换来源或 Dispose 时退订。不使用反射读取业务属性。集合通知按增量处理，插入与移动保留未受影响的容器。

- 默认 `Orientation.Horizontal`。`Wrap` 仅对横向生效，超出视口时换行；隐藏/已释放条目不留下间距空洞。
- `Size` 为 Small/Medium/Large；默认主题映射 `Spacing` 为 8/16/24。`Spacing` 可直接自定义；`ColumnSpacing` 和 `RowSpacing` 可分别覆盖列、行间距，null 回退到 Spacing。未加载任何主题时，Spacing 使用通用布局默认值 0，可由第三方主题或应用设置。
- `Alignment` 为 Auto、Start、Center、End、Baseline、Stretch。Auto 横向居中、纵向起始；控制的是子元素的交叉轴对齐。外部位置与拉伸由框架 `HorizontalAlignment`、`VerticalAlignment` 控制。默认主题采用自然大小，纵向希望占满父级宽度时设置 `HorizontalAlignment.Stretch`。
- Baseline 使用后端实际第一行指标；`DrawingTextBlock` 通过 `IDrawingBaselineProvider` 公开已准备的只读指标。自定义控件可实现该接口，或通过 `DrawingSpace.SetBaseline(element, offset)` 指定基线；无可用基线时回退到元素底部。
- `SeparatorTemplate` 为相邻可见条目生成独立分隔元素。数据是 `DrawingSpaceSeparatorInfo`（Before、After、Index、Orientation），源模型保留原引用。分隔符两侧各留一次主轴间距；换行交界处不显示多余的前导/尾随分隔符。模板切换及控件释放清理生成内容。
- `ItemsPanel` 支持第三方布局。设置后使用该面板管理生成条目，默认 Space 的间距、换行、分隔符及对齐策略交由自定义面板实现。自定义面板模式建议只使用 ItemsSource；静态 Children 的布局使用默认 Space 模式。

Space 的布局、容器和分隔符生命周期均在 DrawControls；Styles 仅提供间距预设，不持有功能 Presenter。直接子元素为借用视觉对象，移除或释放 Space 时分离但不 Dispose；数据模板与分隔符工厂创建的视觉树由框架释放。`DrawingSpace` 不合并子控件边框，与 Ant Design 的 `Space.Compact` 不同。

两个控件都没有自己的动画或计时器。

## 示例

共享示例「布局 / Divider 分割线与 Space 间距」，源码 `RenderSampleDividerSpace.cs`。业务动作通过普通 ViewModel 命令完成，包含标题更新、间距切换、集合增删和条目按钮。
