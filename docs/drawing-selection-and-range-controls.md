# 选择、折叠、范围、日历与分页控件

本文介绍一组自绘控件的功能、模板入口和内容归属：ComboBox、Expander、Slider、ProgressBar、TabControl、日历与日期范围选择、TreeSelect 与 Cascader、Pagination。

这些控件全部是自绘树中的元素，不使用 native Handler。属性命名和 ResourceDictionary → 类型键 ControlTheme → 内联 ControlTemplate 的组织方式沿用 Avalonia 的习惯，但不代表兼容 Avalonia 的全部 API 和行为。

## 分层与外观

- Core 定义控件与 Popup 契约，以及 native 和自绘都能使用的范围接口 `IRangeValue`、方向值 `ExpandDirection` 和 `Dock`。
- DrawControls 提供行为、模板部件和所有权管理，本身不安装任何外观。
- DrawControls.Styles 为每个控件提供一个 `.mxaml`，包含类型主题与内联模板。`AntDesignResources` 统一合并默认外观。
- 应用可以替换 Template 或 Theme，使用应用级或局部主题、动态画刷和可选的 CSS。
- `DrawingRangePresenter` 是可替换的矢量模板部件，画刷、轨道厚度、圆角和滑块尺寸来自 XAML。控件不要求必须使用它。

## 控件功能

| 控件 | 行为 | 模板入口 |
| --- | --- | --- |
| DrawingComboBox | ItemsSource、ItemTemplate、ItemsPanel、SelectedIndex/SelectedItem、PlaceholderText、MaxDropDownHeight、IsDropDownOpen、打开/关闭事件；单选，方向/Page/Home/End 导航，Space/Enter/F4 或 Alt+Down 展开；支持可编辑输入、搜索和自动完成 | SelectionBoxItem 只读输出；默认 PART_SelectionBox 使用数据 Presenter，不把业务 DrawingElement 当成模板所有物 |
| DrawingExpander | Header/HeaderTemplate、Content/ContentTemplate、IsExpanded、ExpandDirection 四方向、Expanded/Collapsed；标题点击和 Space/Enter | PART_Header 点击区域；内容 Presenter 的 IsVisible 绑定 IsExpanded，折叠内容不参加测量 |
| DrawingSlider | Minimum/Maximum/Value、SmallChange/LargeChange、方向与反向、TickFrequency、IsSnapToTickEnabled、IsMoveToPointEnabled；捕获拖动、轨道大步和键盘步进 | 可选 PART_Track 提供默认轨道几何；控件无绘图代码，无模板时不呈现外观 |
| DrawingProgressBar | 统一范围、横/纵向、ShowProgressText、ProgressTextFormat、IsIndeterminate；由场景帧驱动，不创建独立计时器 | PART_Indicator、ProgressText 只读输出；success/error 类由默认主题定义 |
| DrawingTabControl | ItemsSource、ItemTemplate、ContentTemplate、单选与默认首项、TabStripPlacement；DrawingTabItem 的 Header/HeaderTemplate 与 Content 分离；方向/Home/End 和场景内 Ctrl+Tab/Ctrl+Shift+Tab；标签头溢出滚动、关闭和重排 | PART_TabStrip；SelectedContent/SelectedContentTemplate/HeaderPlacement 为只读输出；只呈现当前页 |

SelectedIndex/SelectedItem、IsExpanded、IsDropDownOpen、Value 默认双向绑定。

### 范围值

- 范围值拒绝非有限数。Maximum 不低于 Minimum，Value 被夹在范围内。
- 范围变化时会重新夹取当前值，并保留现有 Style/Template/绑定的优先级，不把它们升级成本地值。
- 默认值被夹取时可能成为本地有效值。夹取前的原始值不会保留，范围再次扩大后也不会恢复。
- `RangeFraction` 是只读的可绑定输出，极大或极小的有限范围也能算出比例。
- 键盘按刻度步进时，不会因为 SmallChange 小于 TickFrequency 而卡在同一刻度。
- `ProgressTextFormat` 的参数依次为百分比、Value、Maximum、Minimum，不合法的格式会被拒绝。
- 不确定进度隐藏文本。控件卸载或释放后取消场景注册，祖先隐藏时不持续请求帧。

## 页头输入与替换模板

`DrawingExpander` 对应 Ant Design 的 Collapse。点击模板里的 `PART_Header` 时，控件切换 `IsExpanded`；Ant Design 主题用 `DrawingBorder` 做这个部件。文字、图标及内边距都属于同一个页头交互，在页头外释放时取消激活。展开状态归控件管理，外观和默认激活按钮归主题管理。

HeaderTemplate 可以包含 ToggleButton。它不会自动绑定或猜测业务意图，需要显式连接 `IsChecked` 与外层的 `IsExpanded`。以下片段沿用页面的 `xmlns:d="using:MicroSugar.Mxui.DrawControls"` 与 XAML `x` 命名空间：

```xml
<DrawingExpander.HeaderTemplate>
  <DataTemplate>
    <DrawingToggleButton Content="展开 / 折叠"
      IsChecked="{Binding IsExpanded, Mode=TwoWay, RelativeSource={RelativeSource FindAncestor, AncestorType={x:Type d:DrawingExpander}, Tree=Visual}}" />
  </DataTemplate>
</DrawingExpander.HeaderTemplate>
```

`DrawingTabControl.HeaderTemplate` 是全体页头共用的数据模板：

- 优先级为 TabItem.HeaderTemplate、TabControl.HeaderTemplate、ItemTemplate。
- 前两者针对 TabItem.Header，ItemTemplate 针对完整的 item。使用普通数据源时，共用的 HeaderTemplate 针对该数据项。
- 改变 HeaderTemplate 只重建显示内容，保留页头容器、选中项与业务页面。它不替代 DrawingTabHeader 的 ControlTemplate。

### 嵌套输入

- 场景通过可选的 `IDrawingPointerInputOwner`，把普通装饰文字上的激活和捕获交给最近的按钮。HitTest 仍返回实际的视觉元素，滚轮、tooltip 和光标也从实际命中的元素开始。
- 嵌套按钮或其他可聚焦的输入控件形成独立边界。点击关闭按钮不会同时选择标签，自定义页头中的输入框和开关也不会触发外层按钮。
- `IsTabStop` 控制 Tab 顺序导航，`Focusable` 保持鼠标和程序聚焦能力。默认的 Collapse 页头不会重复成为 Tab 停靠点，也不会重复播报。
- 第三方模板中的独立输入不会触发外层的导航、提交、重排或选择。注册为功能部件的元素仍参与控件的组合操作。
- 更换模板或释放主题时会清理生成的内容及绑定，不释放调用方的 Header 和 Content。同名部件和借用内容的焦点会保留，不重复滚动定位。

## Popup 的边界与生命周期

DrawingPopup 保持 Content 的逻辑归属，默认呈现在当前场景的顶层面板中。定位以目标变换后的位置为基准，优先向下，空间不足时向上，并限制在当前场景内。同一场景可以堆叠多个弹出层。

- 主指针在外部按下时关闭弹出层，并消耗这次按下，避免激活背后的按钮。
- Escape 关闭弹出层并恢复原焦点。Tab 关闭后继续正常的焦点遍历。原焦点不可用时不强行恢复。
- 场景失焦、目标卸载/隐藏/禁用、模板替换和释放都会清理视觉挂载、捕获与事件订阅。
- ComboBox 的下拉列表沿用 ListBox 的纵向虚拟化。

默认的 `Scene` 呈现是**单个 DrawingScene 内的覆盖层**，不能越过 native 父容器的裁剪，也不能覆盖场景外的 WebView 或跨窗口显示。需要越出场景时，把 `PresentationMode` 设为 `Native`，用独立的平台表面承载。各平台的浮层能力见[浮层能力对比表](popup-capability-matrix.md)。

## 内容与声明的所有权

- Expander 的 Header/Content、TabItem 的 Header/Content 都是借用的用户元素，不能同时归属两个逻辑槽，也不能形成祖先环。模板替换时释放旧 Presenter、部件和订阅，不释放业务内容。
- TabControl 用 DrawingTabItem 表示独立的标题和内容。普通数据可以配合 ItemTemplate（标题）和 ContentTemplate（选中数据）使用。
- 从集合删除后解除逻辑所有权，但不释放业务 TabItem 或页面。不支持重复展示同一个自绘标题实例。
- 只读的可绑定字段可以被 TemplateBinding/Binding 读取，不能作为 XAML/CSS/Theme Setter 的写入目标。以 TwoWay TemplateBinding 绑定到只读源会在编译期报错。

## 日历与日期范围

`CalendarSelectionMode` 提供 None、SingleDate、SingleRange、MultipleRange；`CalendarMode` 提供 Month、Year、Decade。

- `SelectedDates` 是按日期去重的可观察集合，直接编辑集合时也会在通知前验证当前模式。
- 范围操作一次发布。SingleRange 不允许中间有缺口或不可选日期。单次展开的范围最多 100,000 天。
- Shift+点击和 Shift+方向键把锚点扩展到当前显示端点。模式变化或新增不可选日期时会整理已有选择。

`DrawingDatePicker.FirstDayOfWeek` 传给日历。

`DrawingDateRangePicker` 提供 `SelectedRange`、DisplayDateStart/End、BlackoutDates、CultureName、FormatString。它使用一个 SingleRange 日历，两次选择构成范围，关闭时撤销未完成的锚点。文本默认为 `yyyy-MM-dd .. yyyy-MM-dd`，提交时验证完整范围，失败不替换已有范围。日期边界按公历计算，不受非公历文化的格式化限制影响。

这不是完整的 Avalonia Calendar API，也不支持无界的逐日范围展开。

## TreeSelect 与 Cascader

`DrawingTreeSelect` 和 `DrawingCascader` 使用已加载的层级数据与静态类型化的 `DrawingTreeDataTemplate`，也可以借用显式的 `DrawingTreeViewItem`。选中路径会验证可达性及禁用的祖先。借用的节点不因控件释放而销毁。

- TreeSelect 支持搜索、完整的 SelectedPath、叶节点约束与键盘选中。
- Cascader 默认只能选叶项，用虚拟化 ListBox 呈现当前打开的层级，不创建未打开分支的视觉树。

### 异步加载子项

- `HasUnloadedChildren` 提示某项是否有未加载的子项，不应执行 I/O。`LoadChildrenAsync` 是可选的异步子项提供者。
- 最多两个加载并发进行。关闭、卸载、更换源或释放时取消旧请求，迟到的结果不会挂入已关闭的页面。
- 真正异步的结果必须通过 UI Dispatcher 或已捕获的 UI 上下文回送。没有上下文时明确报告错误。
- 加载失败后可以重试，结果按对象身份缓存。加载委托只返回数据，不要在后台修改控件或集合。
- 搜索只查已加载的分支，不触发全树 I/O。节点数量、深度和循环都有上限保护，它不是无限规模的远程搜索服务。

默认主题在 DrawingTreeSelect.mxaml 和 DrawingCascader.mxaml。

## Pagination

Core 的 `IPagination` 与 `PaginationChangedEventArgs` 是 native 和自绘共用的契约，`IDrawingPagination` 另外包含自绘模板的显示选项。

`DrawingPagination` 提供 TotalItems、PageSize、CurrentPage、只读的 PageCount、PageChanged、IsSimple、ShowTotal、ShowSizeChanger、ShowQuickJumper。

- 页码从 1 开始，空数据为 1 页。TotalItems 与 PageSize 使用 int，int.MaxValue 的页数计算也不会溢出。
- 非法的 PageSize 被拒绝。范围缩小时重新夹取当前页，不把样式或绑定升级为本地值。
- 最多保留九个页码/跳跃按钮。翻页不重新创建模板，也不读取、枚举或加载业务数据。
- 可以使用左右键、PageUp/PageDown、Home/End、上一页/下一页和快速跳转。
- 一次范围或大小修改只发布最终页码。应用用 PageChanged 发起远程请求、取消旧请求或选择当前页模型。控件不持有服务、线程或计时器。

分页控件与 `PagedItemsSource<T>` 的内部缓存页没有绑定关系。

## 手势与命令

滑块和滚动条的方向键、PageUp／PageDown、Home／End 可改绑，范围模式的 Tab 和 Shift+Tab 切换手柄。DrawingThumb、分隔条和抽屉调宽共用 DrawingControlDrag，保留拖动事件。详见[常规控件输入清单和替换示例](control-gestures.md)。

## 无障碍

RangeValue、ExpandCollapse、Selection 语义及各平台映射见[无障碍语义](drawing-accessibility-patterns.md)。

## 参考

API 命名参考：[ComboBox](https://docs.avaloniaui.net/api/avalonia/controls/combobox)、[Slider](https://docs.avaloniaui.net/controls/input/selectors/slider)、[ProgressBar](https://docs.avaloniaui.net/controls/feedback/progressbar)、[Expander](https://docs.avaloniaui.net/controls/layout/containers/expander)。
