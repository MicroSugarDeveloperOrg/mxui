# DrawControls（实验）

自绘软键盘：`DrawingSoftKeyboard` 支持 MVVM、模板与编辑行为定制。

Badge：`DrawingBadge` / `DrawingBadgeRibbon` 提供无皮肤的数据与内容契约，
`DrawingBadgePresenter` 提供可选通用布局。第三方只引用本工程即可编写模板；也可通过 Core 的
`IDrawingBadge` / `IDrawingBadgeRibbon` 自行布局，无需引用 Ant Design 样式库。

## 模板部件契约（2026-10-09）

Core 公开必需、可选及模式条件契约；静态 XAML 检查名称/类型，代码模板在提交前验证。
失败保留旧模板，ComboBox/TabControl 不机械继承 ListBox 的部件要求，运行期不扫描特性。

## 通用 Geometry Clip（2026-10-07）

DrawingElement.Clip 使用不可变局部 DIP 几何，裁剪自身与完整视觉子树，并与 ClipToBounds 相交。
Core 可选 IDrawingGeometryClip 契约支持接口赋值；绘制、孔洞命中、损伤和语义点查询共用几何。
接入静态 XAML/CSS 和共享图库；后端复用路径能力，未增加 native Handler。

## Shape / Geometry（2026-10-07）

后续热路径修正：渐变/图片描边使用单次 NonZero 复合遮罩，不再在悬停中做布尔轮廓归一化；
向量源与描边缓存分离，普通字体/同尺寸布局变化保持缓存，生命周期仍释放。

新增 DrawingPathShape、DrawingRectangle、DrawingEllipse、DrawingLine、DrawingPolyline、DrawingPolygon。
不可变 DrawingGeometry/Points/DashArray 支持共享资源、路径文本、填充/描边、拉伸和精确几何命中，
接入静态 XAML/CSS 自发现与统一 RenderSampleCore 图库，不为图形新增 native Handler。

## 基础输入、日期时间与布局控件（2026-10-05）

本批补齐 12 个基础控件及 `DrawingCalendarDatePicker` 命名别名，新增七个共享图库分类。
这不是 Ant Design 业务组件全集或 Avalonia 全功能兼容的声明；表格、上传、富文本等仍不属于本批实现。

| 分类 | 控件及主要能力 |
| --- | --- |
| 交互 | DrawingSwitch 的 TwoWay/加载态；DrawingRepeatButton 的延迟/间隔、按下激活、场景帧时钟；DrawingThumb 的单指拖拽/取消/可绑定 IsDragging |
| 范围与编辑 | DrawingScrollBar 的视口比例和垂直自上而下数值；DrawingNumericUpDown 的 nullable decimal、范围/步进、提交、无效文本、只读与文化/格式 |
| 日期时间 | DrawingCalendar、DrawingDatePicker / DrawingCalendarDatePicker、DrawingTimePicker：单日期 Gregorian、范围/禁选、键盘确认、12/24 小时与 AM/PM、分钟/秒步进 |
| 布局 | DrawingDockPanel、DrawingWrapPanel、DrawingUniformGrid、DrawingViewbox：附加 Dock、换行、等分、保持用户变换的私有缩放节点 |

交互控件不内置外观；安装 DrawControls.Styles 后使用控件同名 ResourceDictionary、
ControlTheme、ControlTemplate、TemplateBinding 和局部 Light/Dark Brush 资源。结构布局容器不需要主题。
接口位于 Core/DrawingViews，DateRange/DateRangeCollection、StretchDirection 和拖拽事件值也在 Core，
没有引入 IViewHandler、Controls 依赖或平台专属日期控件。

数字模板部件为 PART_TextBox、PART_IncreaseButton、PART_DecreaseButton；
日期模板为 PART_TextBox、PART_DropDownButton，日历内部为 PART_PreviousButton、PART_NextButton、PART_Days；
时间弹层模板为 PART_Hour、PART_Minute、PART_Second、PART_Period、PART_AcceptButton。
应用可以换模板；缺失部件不凭空补默认外观。编辑部件复用 DrawingTextBox 的 IME、剪贴板和文本输入桥。

数字输入的 Enter/失焦提交不把无效文本覆盖为旧值；空文本产生 null，Spin 保持 decimal 精度并安全夹取范围。
日期默认文本格式 yyyy-MM-dd；显示范围和禁选区间只接受日期部分。Calendar 键盘导航保留弹层，
Enter 或日期点击确认；F4 开关、Escape/light dismiss 关闭，并按场景规则恢复焦点。
TimePicker 使用 TimeSpan 表示一天内时间，不是时区/持续时间；12 小时弹层包含 AM/PM，秒可隐藏。
Gregorian 控件不会因 ar-SA 等文化的默认历法把公历边界年格式化为异常；本批不实现非公历日期运算。

性能边界：日历固定七个标题和 42 个复用日期格；选择器弹层内容首次打开才挂入逻辑树并应用模板，
之后开关复用内容和原 Scene，不增加 Surface。RepeatButton 没有私有计时器，每帧最多激活一次，
不会在 UI 阻塞后补发点击风暴；移出按下范围暂停帧请求，释放/禁用/失焦/移根/释放对象取消重复。
Viewbox 不覆盖子控件的 RenderTransform；结构子元素继续借用，模板生成内容继续由模板所有者释放。

XAML 的 decimal、DateTime、TimeSpan 生成静态数值/构造代码；CSS 支持 decimal(...)、date-time(...)、
time-span(...) 及其变量/回退，不引入运行时 XAML/CSS 解析器。DateRange 的 Start/End 构造参数也编译成静态日期。
参考使用习惯：[Avalonia CalendarDatePicker](https://docs.avaloniaui.net/controls/input/date-and-time/calendardatepicker)、
[NumericUpDown](https://docs.avaloniaui.net/controls/input/selectors/numericupdown)、
[Ant Design TimePicker](https://ant.design/components/time-picker/)。实现范围由上述说明约束，不宣称这些文档的全部功能已覆盖。

仍待独立开发：Calendar 多日期/日期区间选择、月/年选择面板、完整日期网格与 spinbutton 无障碍语义，
以及 DataGrid/Table、TreeSelect、Upload、富文本等大型业务组件。ScrollBar 当前是可绑定的独立范围控件，
不替换 DrawingScrollViewer 既有滚动实现。Wasm 专项性能优化仍暂停。

新增 ComboBox、Expander、Slider、ProgressBar、TabControl，仍保持 lookless、逻辑内容借用与 handler-free 场景输入。公共范围接口位于 Core；Popup 为单场景视觉覆盖层，不创建 native 窗口。

独立自绘控件库，命名空间 `MicroSugar.Mxui.DrawControls`。
依赖 Core 的 BindableObject、输入、几何等基础类型及 Render；**不依赖 Controls、IViewHandler 或任何平台桥**。

## 组成与边界

助记符沿用 `_Save` / `__`、ContentPresenter.RecognizesAccessKey 和 AccessText 的使用习惯。
Core 提供可供 native/drawing 共用的 AccessKeyText 与可选 KeyEventArgs.KeySymbol；自绘场景按需
路由、显示提示并沿按钮 Command/Click 激活，同键多个目标只轮换焦点。主题和共享示例均为
静态 XAML/CSS 工厂，不建立跨场景全局注册表。

### 视图和样式接口

接口已迁入 Core 的 DrawingViews、Styling 目录，命名空间不变；本工程保留实现。
基础绘制协议位于 Core/Rendering，具体渲染与几何算法仍在 Render。

接口继承：`IDrawingElement : IView` → `IDrawingControl : IDrawingElement, IStyleable` → `IDrawingButton`；
`IDrawingRoot : IDrawingContainer` 标记绘制根，`IDrawingScene : IDrawingRoot` 向控件暴露焦点/捕获状态查询。
`IView` 本身不继承 IVirtualView，也不加入样式成员。Native 的 IButton/View/Button 不接入 IStyleable。

实现继承：`DrawingElement : BindableObject` → `DrawingControl` → `DrawingButton / DrawingPanel`；`DrawingStack : DrawingPanel, IDrawingStack`。
`DrawingScene : DrawingElement` 实现 `IDrawingScene`（继承 IDrawingRoot/IDrawingContainer）与 `IDrawingContent`，与 DrawingPanel 分开，不强制拥有控件样式能力；控件侧（DrawingButton、DrawingFocus）仅依赖 `IDrawingScene` 契约，可替换任意场景实现。
VisualParent、LogicalParent 和 TemplatedParent 均使用 IDrawingElement；IDrawingContainer 共享视觉子元素契约，不将“容器”等同于“可样式化控件”。

### 接口实现者与树关系

父关系、Children 元素、命中结果、焦点/捕获目标和递归遍历均使用 IDrawingElement，
不要求第三方继承 DrawingElement。DrawingElement 只是 BindableObject 上的默认实现。

```csharp
// 自定义 IDrawingElement 的只读父关系：
public IDrawingElement? VisualParent => DrawingTree.GetVisualParent(this);
public IDrawingElement? LogicalParent => DrawingTree.GetLogicalParent(this);
public IDrawingElement? TemplatedParent => DrawingTree.GetTemplatedParent(this);

// 自定义 IDrawingContainer 构造时：
Children = new DrawingElementCollection(this);
```

接口 Children 类型为 IDrawingElementCollection，默认实现公开 DrawingElementCollection 并显式实现接口属性。由默认集合维护父链接、
单父节点、防循环、引用身份比较、输入/重绘订阅和移除时的资源释放。不能直接写父关系。
同一元素只能属于一棵树；移除不等于 Dispose，仍由调用方管理控件所有权。
DrawingTree 的父链接采用弱键存储，不要求元素实现值相等或继承任何基类。Parent/GetParent 暂时保留为 VisualParent 的兼容别名。

普通 DrawingElementCollection 默认同时建立视觉和逻辑关系。模板生成的内部节点应使用
`new DrawingElementCollection(owner, DrawingChildRelationship.Visual)` 加入视觉树，再通过
`DrawingTree.SetTemplatedParent` 标记模板所属控件；它们不会因此成为控件的逻辑子节点。
布局、绘制、裁剪、命中和坐标换算沿视觉树；绑定属性继承、StyleParent、资源和未来的样式继承优先沿逻辑树。
模板内部节点没有 LogicalParent 时，以 TemplatedParent 作为继承与 StyleParent 的回退链，因此无需把模板视觉节点伪装成逻辑子节点。

IDrawingElement 还声明 UpdateLayout、ReleaseDrawingResources、父关系变更通知、OnAncestryChanged、
InvalidateVisual、OnFocusRequested，替代此前仅存在于基类内部的方法。
自定义容器要把布局/祖先通知/资源释放向子节点传播；焦点通知须保留原请求元素作为 sender。
树变更在通知前提交；通知抛错后仍保持已提交的父关系/Children，一次移除仍尝试后续通知和重绘。
结构提交的临界区禁止重入；父关系、Loaded/Unloaded 和祖先通知在临界区外执行，因此回调可以继续修改树。

绑定属性继承优先沿逻辑父链：默认 DrawingElement 把 LogicalParent（模板内部节点则回退到 TemplatedParent）为 BindableObject 时作为属性继承源。
纯接口父节点不被强转为基类，也不会被隐式跳过；它不自动获得 BindableObject 的属性继承能力。

IStyleable 提供 StyleId、StyleKey、StyleClasses、只读 StyleStates、StyleParent 和 StyleChanged。
StyleParent 是逻辑树上最近的可样式化祖先，模板内部节点回退到 TemplatedParent；当前状态包含 disabled/focused/focus-within/focus-visible/hover/pressed，由控件报告。focus-within 沿视觉树计算，focus-visible 由键盘/指针输入模态决定。DrawingFocus 可查询状态、标记焦点范围并显式恢复范围中最近的焦点；范围不改变 Tab 顺序。
BindableObject 已提供可独立撤销的多来源值槽，当前有效值优先级为
Animation > Binding/Local > StyleTrigger > Template > Style > Inherited > Default；
每个样式、模板 Setter 或动画以稳定 provider token 写入，撤销后会显露仍然有效的下一层值。
SetStyleValue/ClearStyleValue 是单一默认样式来源的便捷 API，完整引擎使用 SetValueFromProvider/ClearValueFromProvider。
DrawingStyleSheet 已实现选择器匹配、Setter、作用域与跨表级联，模板实例化也已接入上述树关系及样式值槽，而非把结果写入 Local。DrawingControlTheme 提供按 StyleKey 类型资源查找的隐式主题、显式 Theme、BasedOn、变体和默认模板。
CSS 生成的强类型局部变量在同一目标的多张样式表之间按 scope、specificity 和声明/附着顺序合并；沿 StyleParent 继承已计算值，缺失时撤销相应 Setter。资源值变量在声明节点计算并订阅变化，回退资源在消费节点计算。颜色变量可供 Color 属性直接使用，供 Brush 属性使用时包装为不可变的 SolidColorBrush；`:template` 只筛选模板视觉子树。受控 CSS 的值与单位契约见 `docs/drawing-css-design.md`。
`Attach(target)` 仅为该目标创建会话，需覆盖子树时使用 `AttachScope(root)`。Native 分支不受影响。

ListBox 的 ItemsPanel 已支持静态 XAML 工厂。DrawingVirtualizingStackPanel 通过 Core 的
IDrawingVirtualizingPanel 提供纵向可见范围、间距和项目几何，容器生成/回收仍归 ItemsControl。
普通面板使用真实测量并全量实现项目，不冒充虚拟化；定位使用实际项目边界。

DrawingElement.Transitions 支持静态 XAML 的属性过渡集合：有效基础值变化（含 Local/Binding）触发，
重定向从当前呈现值开始，完成/取消/脱离场景撤销自身 Animation 贡献。声明可以共享，状态按目标隔离。
DrawingElement.Styles 及绘制页面 `.Styles` 支持局部 XAML 样式；CSS 仍是可选扩展。

为落实 IView，DrawingElement 已补齐尺寸/约束/对齐/Margin 的绑定属性、Measure/Arrange、
布局失效、背景/裁剪、生命周期回调及 bool Focus()。显式 Arrange 槽位保留，布局失效后在下一次
命中或绘制前重新结算；DrawingStack 在此基础上提供线性自动布局。Focus 返回是否接受请求，不代表原生焦点已获得。
Loaded/Unloaded 提供幂等回调及子树传播，由宿主调用；Cursor 目前保留属性意图，尚未完成平台光标映射。
ClipToBounds=false 的越界绘制与命中受上层裁剪和整个表面边界约束。

- `IDrawingElement / DrawingElement : BindableObject`：自绘元素、绑定属性、父子关系、可见性、输入与局部绘制。
- `IDrawingButton / DrawingButton`：纯托管按钮，不继承 Button/View/MxObject；无 Handler、PlatformView。
- `DrawingPanel`：首版为显式矩形布局。子元素 Arrange 使用父级局部坐标，后加入者位于上方。
- `DrawingScene`：一棵自绘树共享一个表面，管理递归绘制、祖先裁剪、命中、逻辑焦点与单活动指针捕获。
- `Render/Hosting`：通用 Native 布局适配层，只依赖 IDrawingContent；只有 DrawingContentView 接 IViewHandler。
- `Mxui.WinForms.Render/Hosting`：直接挂到现有 WinForms Control 的平台适配，不需要 MxObject 或 MxuiApplication。

控件只处理逻辑输入；原生表面的捕获由适配器保证。绘制变换目前只用于父子平移，
不支持任意控件旋转/缩放命中。DrawingPanel/Scene 保持显式矩形布局；线性自动布局可用 DrawingStack，详见 [DrawingStack](DRAWING_STACK.md)。自绘 Grid 留待后续。

## 自绘树：独立于 Native 创建

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;

var scene = new DrawingScene();
var button = new DrawingButton { Content = "Hello" };
button.Arrange(new Rect(20, 10, 140, 40));
scene.Children.Add(button);
var another = new DrawingButton { Content = "Same surface" };
another.Arrange(new Rect(170, 10, 140, 40));
scene.Children.Add(another);
```

没有应用单例或 Handler 初始化要求。独立渲染器通过 scene.CreateRenderer() 获得；
自定义适配器需取得 AcquirePresentation() 的排他租约，驱动 Render 生命周期，
订阅 Invalidated 请求帧、响应 FocusRequested 并回报 OnGotFocus/OnLostFocus。
隐藏表面也需要持有租约，防止同一 Scene 重复挂载。

## 接入现有 Mxui Native StackPanel/Grid

引用 `Render`，使用 `MicroSugar.Mxui.Rendering.Hosting`：

```csharp
using MicroSugar.Mxui.Rendering.Hosting;

provider.RegisterDrawingContentViews(() => new WinFormsRenderSurfaceHost());
// ApplicationBuilder 初始化后：
var view = new DrawingContentView(scene) { Width = 340, Height = 80 };
nativeStack.Children.Add(view);
```

只有区域适配器进入 Native 布局树；添加自绘按钮不会添加 Native 子控件。
原有 Native Button 与 Controls 均不修改。LastRenderError、RenderFailed、RetryRendering 在区域适配器上。

## 直接挂到 WinForms 容器，或置顶覆盖

引用 `Mxui.WinForms.Render`（挂载类型仍保留原命名空间 `MicroSugar.Mxui.WinForms.DrawControls`）：

```csharp
using MicroSugar.Mxui.WinForms.DrawControls;

// nativeContainer 是现有 System.Windows.Forms.Control；不需要 Mxui 应用初始化。
var mount = new WinFormsDrawingSceneMount(nativeContainer, scene,
    new Rect(20, 20, 340, 80), DrawingScenePlacement.Region);
// Native 容器重新布局时主动调用 mount.SetBounds(...).
```

使用 `DrawingScenePlacement.Overlay` 会把区域作为前置子表面放到该容器内。
这可以叠放到 Native 子控件上方，但当前是**不透明矩形区域**，会接收区域内的输入。
它不是透明 WebView 合成，也不提供空白处点击穿透。不要用覆盖整个窗口的区域假冒透明覆盖层。
WebView 真实叠放、透明合成、裁剪和穿透还需专项平台实现/验收，当前不作跨平台保证。
纯 Native WinForms 使用直接挂载入口；Mxui Native 布局使用 DrawingContentView，避免混用键盘路由。

## 所有权、输入及资源

- Loaded/Unloaded 表示逻辑挂载/卸载，不表示显示/隐藏或渲染表面的创建/销毁。两条现有挂载入口均已接入；已加载容器中增删子节点也会发出对应通知。默认实现通知幂等，卸载不等于 Dispose。

- 全部操作在 UI 线程；Scene/控件不自行调度后台线程。
- 父容器借用子元素，Dispose 父容器会断开子树但不会 Dispose 子元素；调用方负责各控件和命令生命周期。
- Mount/View 借用 Scene。卸载释放原生表面、输入、renderer 和租约；同一 Scene 可重新挂载。
- DrawingScene.Dispose 会断开当前挂载。控件 Dispose 取消交互、退订 Command，并自动从父容器移除。
- ClipToBounds 默认开启；绘制与命中采用同一祖先裁剪规则，倒序选择最上层有效元素，根表面始终裁剪。
- 失焦、禁用、隐藏、移除、销毁取消交互；外部释放不激活其他按钮；未知坐标不补为零。
- Scene 管理单个活动指针；原生 WinForms 本轮仅接鼠标，未声明触摸/笔完整支持。
- Tab 在 Scene 内按树序导航，到边界不设置 Handled，交还 Native 导航。Space/Enter 保持一次激活语义。
- 文字布局按内容/尺寸缓存，移除与表面换代释放；自定义控件通过 OnReleaseDrawingResources 释放资源。
- 已有视觉树路由事件、受控样式/ControlTheme 与按钮无障碍语义桥；完整控件无障碍能力仍需逐控件扩展及实机验收。文字自动测量和自绘 Grid 仍不在当前能力范围；DrawingStack 支持基本自动布局。

## 可选开发工具

需要观察布局、视觉/逻辑关系、有效属性来源、样式、资源和路由事件时，显式创建
引用独立的 `DrawControls.Diagnostics` 后创建 `DrawingInspectionSession(scene)`，用 `Capture()` 获取值快照，用 `FindResource(...)` 查询解析结果，
并在需要时订阅 `RoutedEventObserved`。退出时释放会话；默认绘制路径不会运行检查器。
面板默认模板由独立的 `DrawControls.Diagnostics.Styles` 显式安装，普通控件主题不加载开发工具。
接口、编辑保护及生命周期见 [工具库说明](https://github.com/MicroSugarDeveloperOrg/mxui-extensions/blob/main/Source/Core/DrawControls.Diagnostics/README.md)。

## 内容控件与对齐基线

`DrawingButton : DrawingContentControl`，其下提供 `DrawingToggleButton`、`DrawingCheckBox`、
`DrawingRadioButton`。这一家族保持 lookless，不增加 Native Handler；默认外观由可选
`DrawControls.Styles` 的 Ant Design XAML 模板和 ControlTheme 提供。

- `HorizontalAlignment` / `VerticalAlignment`：控件本身在父布局槽中的位置，默认为 Stretch。
- `HorizontalContentAlignment` / `VerticalContentAlignment`：内容在控件内部槽中的位置；通用
  `IContentAlignment` 契约放在 Core，模板控件与内容呈现器实现该契约。按钮默认 Center / Center；
  普通 ContentControl / Border 默认 Stretch；TextBox 默认 Left / Center。
- `DrawingTextBlock.TextAlignment`：文字段落内部的行对齐，不代替上述布局或内容对齐。
- 尺寸及 Min/Max、Margin、可见性、Opacity、裁剪、Cursor、Focusable、字体与 Brush 外观沿用
  既有基类；内容槽补齐 Padding，对齐在扣除内边距和边框后执行。子元素自己的 Margin 与对齐仍有效。
- `DrawingControl.IsEnabled` 为公共输入能力；禁用容器会禁用后代，即使后代本地值为 true，
  并刷新禁用样式和按钮交互。此改动不改变 Native 控件的样式策略。

`Content` 统一为 `object?`：字符串可显示文字，自绘元素可直接投影，数据对象需提供
`ContentTemplate : IDrawingDataTemplate`。直接提供的元素由控件建立逻辑关系但仍借用，
替换内容或释放控件不销毁它；文字和数据模板新建的呈现树由呈现器拥有并释放。
数据模板必须每次返回新的、未挂载的非 Scene 元素。读取旧的强类型 Content 的代码需改用
`as IDrawingElement` / `as string` 等显式判断。

Toggle/CheckBox 的 `IsChecked : bool?` 支持 false / true / null，`IsThreeState` 控制用户三态循环；
RadioButton 点击只选中，未命名组按逻辑父容器划分，命名组按逻辑树和 GroupName 划分，
方向键在可用组成员间移动选择和焦点。`IsChecked` 的绑定属性默认 TwoWay，生成的 XAML
绑定采用此默认值；显式 `Mode=OneWay` 可覆盖。直接调用自绘绑定帮助方法时仍以传入的
`DrawingBindingValueOptions` 为准。

`DrawingBorder.Child` 提供单子元素装饰器；`DrawingCheckIndicator` 是模板用的矢量标记，
避免依赖各平台字体字形。按钮与选择控件在 Render 语义桥中暴露角色、选中/混合状态和操作，
与渲染后端选择无关。示例位于 `RenderSampleControlLibrary.mxaml` / `.cs`，同时用于 Native
与 Skia 入口，包含局部暗色主题、三态、分组、富内容、数据模板和居中编辑器。

本批使用已有静态 DataTemplate 工厂资源与构建期类型发现，无需使用者准备 symbols。
这不代表任意 CLR 对象图或完整 Avalonia DataTemplate XAML 语法已经实现。
下一批可基于已有 ItemsControl/虚拟化推进 ListBox / ListBoxItem 与集合选择模型。

## 装饰、浮层与树

`DrawingDecorator` 是 `DrawingBorder` 的单子元素基类。`DrawingAdornerDecorator` 提供局部装饰层；`DrawingFlyout` / `DrawingToolTip` 共用场景 Popup；`DrawingTreeView` 支持显式逻辑 Items、静态 TreeDataTemplate 与可见行虚拟化。默认外观来自独立 Styles 工程，不依赖 native Handler 或 Skia。

共享 Composition 已接入 scene renderer。`DrawingComposition.GetElementVisual` 提供显示变换和透明度，不改布局/绑定或增加 Handler；取得句柄的子树可重用未变化的绘制命令。外部时间/数据驱动的 painter 应失效或将 `DrawingComposition.CacheMode` 设为 `None`。输入、弹层、装饰与语义共用显示坐标。
Skia 保持可选；独立线程动画和实际 3D 引擎没有实现。

## 菜单、命令与标签

`DrawingMenu`、`DrawingMenuItem`、`DrawingContextMenu`、`DrawingMenuFlyout`、`DrawingSeparator` 和 `DrawingLabel` 均为 lookless 自绘控件。外观在 DrawControls.Styles 的同名 ResourceDictionary/ControlTheme 内；默认勾选标记使用矢量，主题 Brush/局部 Light/Dark 与其他控件一致。MenuFlyout 复用 ContextMenu 主题，可放入 Button.Flyout 或 AttachedFlyout。不创建 native 菜单窗口，不穿越 native WebView 的叠放边界。

Menu/ContextMenu 的模板部件为 `DrawingMenuPresenter#PART_ItemsPresenter`；MenuItem 使用 `PART_ContentPresenter` 呈现 Header/HeaderTemplate，并可独立呈现 Icon、InputGesture 和子菜单状态。Header 是同一个 Content 槽的别名，不产生第二个逻辑父。显式 Items 或 ItemsSource 中的 MenuItem/Separator 被借用；数据与工厂生成的容器由菜单释放。工厂须返回新建、未挂接的树，源管理的借用后代不随生成容器释放。一个节点只能有一个逻辑拥有者。

`ItemsSource` 接受 IEnumerable，INotifyCollectionChanged 自动刷新；普通枚举变化后调用 `RefreshItems()`。`ItemTemplate` 复用静态 DataTemplate/TreeDataTemplate 及作用域查找，层级模板的 Children accessor 生成子菜单。相同数据对象和模板复用容器，Move 不重新挂接；普通数据没有模板时使用 ToString 作为 Header。源生效期间不混用显式 Items，切回 null 后可以手工编辑。集合和模型变化应在 UI 线程进行；每层最多 1024 项、深度最多 64，快捷键遍历预算 16384，菜单不作为百万项虚拟化列表。

F10 进入菜单；方向键/Home/End 导航、Enter/Space 执行、Escape 逐层关闭、Tab 离开，叶命令执行前关闭整链并恢复之前焦点。同级 Radio 按 GroupName 分组，CheckBox/Radio 的 IsChecked 默认双向绑定。长菜单支持滚轮、键盘焦点跟随和无惯性的触摸拖动，拖动不触发菜单命令。鼠标悬停切换当前分支；尚未实现延迟打开、三角安全区和 Menu 专属读屏器角色。

`DrawingControl.ContextMenu` 提供最近祖先匹配的右键/Apps/Shift+F10 和长按入口；`DrawingScene.ContextRequestedEvent` 可拦截请求。Open(target, point) 的 point 是 target 本地 DIP，内部转换到 scene 并限制弹层范围。平台输入桥转发右键/长按，移动端也可显式 Open。浏览器只有自绘请求被处理时才阻止原生 contextmenu；没有自绘 ContextMenu 时保留 Apple/Android 已有文字编辑菜单。

Core/Input 的 `KeyGesture` 供 native/drawing 共用，XAML 字面量如 Ctrl+Shift+F12、Cmd+N。Ctrl 与 Cmd 不自动互换；字面量目录包含字母/数字/NumPad/F1–F24 和常见导航编辑键。`DrawingButton.HotKey`（MenuItem 继承）在所属 scene 中按需路由，不注册全局快捷键；仅接收 Ctrl/Cmd/Alt 组合或 F1–F24，保留文本键和既有已处理事件，重复按键不重复执行。`InputGesture` 只是菜单显示提示，不会注册快捷键。静态绑定可读取 ICommand 或其实现类型，不从字符串生成命令。

`DrawingLabel.Target` 被借用；Alt 助记符只聚焦同场景的可用目标，不点击按钮。XAML 可直接使用 `Target="{Binding ElementName=SearchInput}"`，亦可用 Path=. 和已有 RelativeSource；身份绑定仅允许 OneWay/OneTime，沿用命名域替换/释放订阅，不引入运行时反射或 x:Reference 对象解析。示例为共享 `RenderSampleMenus` 菜单组件页。

## 验证范围

### 命令控件与普通内容滚动

Core/Input 新增非视觉 `InputBinding`、`KeyBinding` 与 `InputBindingCollection`，
可供 native/drawing 共用，不依赖 View、IViewHandler 或任何平台后端。
DrawingElement.InputBindings 在已聚焦场景中按焦点元素到视觉祖先查找；
编辑器/路由事件先处理，只有未处理的键才匹配命令。CanExecute、IsEnabled、
AllowRepeat 每次检查；默认消耗重复按键但不重复执行。Ctrl/Cmd 不自动互换。
窗口级协调采用可选 `IInputBindingHost`，View（含 Window/DrawingContentView）与
DrawingElement 共用；不要求第三方 IView/IDrawingElement 新增接口成员。
Window 路由只进入当前聚焦的 native 视图及其祖先；DrawingContentView 先交给自己的 Scene，
Scene 未处理才继续 host/原生容器/Window 的事件和声明。未聚焦 Surface 不参与。
普通焦点查询使用焦点记录并校验当前祖先链，包含直属标题栏；第三方无记录时保留树查询兼容路径。
各层事件先于本层 InputBindings；禁用命令可向外回退，命令在 CanExecute 中移除/释放自身不会执行旧声明。
复制/粘贴/选择/撤销、导航删除、普通文本、AltGr/Ctrl+Space 由编辑器保留；
桥和可选 `IKeyboardCompositionSource` 报告 IME 状态时不执行命令或普通 Tab 导航，
且不将“交还原生处理”冒充 Handled。第三方输入桥仍需正确报告焦点、Handled 与组合状态。
修饰 Tab 不做普通遍历。InputBindings 快照仅在集合修改后重建，不按键分配。
仍无操作系统级全局快捷键注册，也没有隐式 Ctrl/Cmd 映射。

Native Window/UserControl/容器 XAML 支持 `<控件名.InputBindings>`、静态 Gesture、
字面值、StaticResource/x:Static/x:Null 和静态生成的扩展工厂；资源/扩展在原生树挂接后解析。
Native View 并没有 drawing DataContext，`{Binding}` 会给出编译诊断；显式源绑定用
`View.BindInputBinding(..., new TypedBinding<...>(...))`，值扩展用 BindInputBindingValue，
声明移除、替换或视图销毁释放对应订阅，命令与声明本身仍是借用对象。
View.FindResource/TryFindResource 按 native 祖先作用域、局部主题与 Application 查询，仅查资源，不给 native 外观套样式。

`DrawingToolBar` 的 Items 是借用逻辑子项，PART_ItemsPresenter 提供视觉挂接；
水平/垂直、Spacing 与方向键/Home/End 已支持。`DrawingSplitButton` 的主区域沿用
Button Command/Click，PART_SecondaryButton 只打开借用的 DropDownFlyout；
F4/Alt+Down 可打开，禁用、换模板、移根、释放时关闭。富 Content 不被二次逻辑挂接。
默认 Ant Design 外观为控件名 XAML 资源字典，不在控件内部写外观。
ToolBar 支持 `ItemsSource`、静态 `ItemTemplate`（含最近作用域 DataTemplates）、
`RefreshItems()` 和 `INotifyCollectionChanged` 的增删/替换/移动/Reset。
Items 与 ItemsSource 互斥；不支持同时混入声明项。模板生成项由 ToolBar 释放，
源中的现成 IDrawingElement 与显式 Items 仍是借用项；解绑、换模板、释放工具栏不会销毁借用项。
普通 IEnumerable 原地更新后调用 RefreshItems；模板内的数据属性更新使用既有静态绑定。
命令栏非虚拟化，单栏最多 1024 项，大数据列表继续使用虚拟化 ItemsControl。

`DrawingToolBar.OverflowMode` 附加属性支持 `Auto` / `Never` / `Always`。
Auto 按可用主轴尺寸进入溢出；Never 优先留在栏内，空间不足时按槽裁剪；Always 始终进入菜单。
水平与垂直共用同一布局，隐藏项不占位置；只读 `HasOverflowItems` / `OverflowItems` 公开结果，
`IsOverflowOpen` 支持 TwoWay，`OverflowButtonExtent` 控制按钮预留尺寸（默认 32）。
有界容器/明确尺寸决定何时溢出，无界轴不会把 Auto 项移入菜单。
F4/Alt+Down、方向键/Home/End、Escape 和 light dismiss 沿用场景焦点/弹出层机制。
默认模板部件为 PART_ItemsPresenter、PART_OverflowButton、PART_OverflowPopup、PART_OverflowPresenter；
自定义模板只保留 ItemsPresenter 时退化为普通命令栏，不凭空创建有外观的默认弹出层。
Presenter.OverflowPopup 是模板拥有的非视觉逻辑槽；弹出内容仍在原 Scene，不新建 Native 窗口或 Surface。

性能约束：索引集合通知不重枚举源；按数据/模板身份复用已生成项（值类型按值匹配），
相同数据的多个出现位置独立生成。缩放和开关溢出菜单不调用数据模板工厂，
稳定视觉顺序不重复移项；失效以 Scene 更新批次发布，属性/逻辑祖先通知仍即时。
原生 Window 命令协调已实现可选窗口焦点路由，不注册跨 native/drawing 表面的全局快捷键。

`DrawingScrollViewer.Content` 可承载一个普通借用子树，与 Items 模式互斥；
`IDrawingContentScrollViewer` 是 Core 内可选二维契约，不破坏原有 IDrawingScrollViewer。
有限视口、实际内容 extent、双轴偏移/夹取、滚轮/页键及无惯性触摸平移共用场景输入。
它裁剪显示，但不将普通内容自动变成虚拟化列表；大数据继续用既有 ItemsPanel 虚拟化。

性能基础：稳定子树跳过重复 UpdateLayout，根/祖先去重使用身份集合；
`DrawingScene.BeginUpdate()` 合并嵌套批次的场景失效通知，保留即时属性回调和脏区。
它是 UI 线程通知批处理，不是事务回滚、跨线程锁或全量重绘开关。

`DrawingDataGrid` 提供显式文本/模板列、稳定排序、出现位置选择、校验编辑和双轴虚拟化。
仅可见区域生成行列容器，使用静态 XAML 访问器/显式委托，普通索引源不复制或重枚举；
默认样式及专用轻量 CellPresenter 可替换，Native 与可选 Skia 共用同一行为、输入桥和 Surface。

Core 契约覆盖脱离应用创建、无 native 契约/Controls 依赖、命令、状态机、树约束、坐标、
裁剪、焦点、捕获、重入移除及共享绘制会话。
WinForms 测试覆盖直接挂载的单表面、多按钮、Overlay 置顶、排他租约及卸载/销毁后的资源边界。
这些测试不是可见窗口或 WebView 验收。示例 RenderSurfaceDemo 展示两个按钮共用一个区域。

### 应用默认字体与字体资源

`ApplicationBuilder.UseFonts` 为 Native/Drawing 配置同一个启动字体注册表。
登记 `FontAsset.FromFile` 或 `FontAsset.FromStream` 后，将
`fonts.DefaultFamily` 设为 `FontFamily.Embedded("app-body")` 或安装字族候选链。
注册表和默认值在 Build 时封存。Drawing Typography 默认请求 `FontFamily.Application`，
通过既有属性继承传递；局部 FontFamily 覆盖应用选择，显式 `FontFamily.System` 使用系统默认。
CSS/XAML 支持首项 `application`，例如 `font-family: application, "Arial", system;`。

统一资源不保证各文字引擎的像素输出相同。
