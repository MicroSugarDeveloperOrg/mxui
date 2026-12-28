# Badge 徽标与缎带

`DrawingBadge` 在内容旁显示计数、圆点或状态，`DrawingBadgeRibbon` 给内容加一条缎带。

两者都是无皮肤的内容控件。未安装主题或模板时不创建默认外观；它们不引用 `DrawControls.Styles`，不注册 native handler。

## 职责与依赖

- `Core` 的 `IDrawingBadge` / `IDrawingBadgeRibbon` 定义数据、只读显示状态和枚举。
- `DrawControls` 提供控件、内容所有权、数据校验，以及可选的 `DrawingBadgePresenter` 通用布局。
- `DrawControls.Styles` 提供 Ant Design 的 XAML 主题、预设色、尺寸、processing 脉冲和 Ribbon 折角；移除主题会清理这些部件及其订阅。

第三方模板库只需引用 `DrawControls`，无需引用、加载或注册 Ant Design。模板可以直接复用 `DrawingBadgePresenter`，也可以使用 `IDrawingBadge` / `IDrawingBadgeRibbon` 读取数据，通过 `IDrawingContainer`、`Measure`、`Arrange` 契约自行布局。控件不强制使用某种布局部件或指示器类型。接口中的只读状态无需模板重复计算封顶、隐藏或红点规则。

## 数据与外观

`Count` 是可空非负整数，默认不显示。超过 `OverflowCount`（默认 99）显示 `99+`；零值隐藏，`ShowZero` 可显示零。`Dot` 隐藏数字，仅显示圆点；显式零值仍按 `ShowZero` 决定可见性。`Status` 支持 None、Default、Success、Processing、Error、Warning。只要 `Status` 设为非 `None` 且 `Count` 未设置，即使 `Dot=false` 也会显示状态点，可配合 `Text` 显示文字。要关闭自动状态点，将 `Status` 设为 `None`。显式的 `Dot=true` 仍会请求圆点。`DisplayCount`、`IsDot`、`IsIndicatorVisible` 均为只读可绑定状态。

Ant Design 主题提供高 20 的普通数字、高 14 的小号数字（`Size=Small`）、直径 6 的点、白色分隔边缘、状态文字及宿主帧时钟驱动的 processing 脉冲。`Background`、`Foreground`、`BorderBrush` 可在本地覆盖徽标外观；正文使用独立的主题文字颜色。计数变化即时更新，没有滚动数字过渡。

预设颜色类为 `pink` / `magenta`、`red`、`volcano`、`orange`、`gold`、`yellow`、`lime`、`green`、`cyan`、`blue`、`geekblue`、`purple`；Badge 和 Ribbon 均可使用。颜色类属于主题，应用可使用普通样式或本地 Brush 覆盖。数字尺寸和字体定义在模板中，不写入控件本地值。

有 `Content` 时徽标默认覆盖内容的逻辑末端上角，`Offset` 是逻辑水平方向与竖直方向的偏移；RTL 时水平位置和水平偏移镜像。没有 `Content` 时指示器独立参与布局。状态文字仅在无内容、无数字且有状态时显示。

Ribbon 使用独立 `DrawingBadgeRibbon`，`Text` 设置标签，`Placement=Start/End` 随 RTL 镜像。它保持被装饰内容的期望尺寸，位置及外伸距离由模板决定。

## 复用通用 Presenter

在模板的 `DrawingBadgePresenter` 下，为直接子元素设置附加属性 `DrawingBadgePresenter.Part`：`Content`、`Indicator` 或 `StatusText`。子元素顺序和绘制类型由模板决定；普通 `DrawingContentPresenter`、自绘图形或第三方元素均可作指示器。使用 `PART_ContentPresenter` 和常规 ContentTemplate 绑定，保持框架的借用内容投影机制。

`Gap` 控制独立状态点与文字的间距；`RibbonInset` 控制缎带位置。两者默认均为 0，没有 Ant Design 尺寸默认值。`DrawingBadgePresenter` 不负责颜色、形状或动画。第三方可完全替换它；读取接口的数据与只读状态即可，模板解绑、Dispose 时需按框架惯例撤销自己的订阅。嵌套部件可通过公开的 `DrawingTree.ResolveSource(part, DrawingSourceReference.TemplatedParent)` 获取模板宿主；不需要调用内部模板管理方法，也不应假设每个子部件都有直接的 `TemplatedParent`。

覆盖角标或外伸缎带的模板应在控件主题及模板根上声明 `ClipToBounds=False`，为正常内容布局预留外伸空间。用户主动裁剪的祖先仍遵守其裁剪策略。

## 示例

共享示例「数据展示 / Badge 徽标与 Ribbon」演示计数、封顶、零、尺寸、状态、颜色、本地 Brush、交互更新、偏移与双向 Ribbon。

设计参考：[Ant Design Badge](https://ant.design/components/badge/)。
