# Mxui.Wasm.Render.Dom

可选的 Wasm DOM／CSS／SVG 呈现原型，通过平台入口 `UseDomRender()` 注册。它保留 Drawing 的控件、布局、模板和输入语义；普通纯文本编辑可使用原生 input／textarea。没有注册时不加载 DOM 模块，不替换 Software／WebGL2／CanvasKit。

本轮未证明整体切页／滚动性能优于软件模式，不能将原型标记为已解决 Wasm 性能问题。

标准 `DrawingExpander` 的实际被动 `PART_Header` 使用可见 HTML `button`，复用整个 Expander 的语义身份，
以 `aria-expanded` 表达展开状态。正文 `PART_ContentPresenter` 使用独立的 `div role="region"`，
通过 controls／labelledby 关联；真实编辑器和正文按钮不放入标题按钮，也不由标题按钮 aria-owns。
展开 TwoWay、Space／Enter、指针和命令沿共享模型；折叠正文焦点返回标题，外部焦点保持原位。
仅图标触发、交互标题、未知派生及不符合注册部件契约的模板保留相应 Drawing 路径，内部控件仍按自身资格呈现。
该映射没有使用 HTML details／summary 接管布局或另建展开状态。

标准 `DrawingSwitch` 使用可见 HTML `button role="switch"`，保留轨道、滑块、标签与加载动画的主题绘图。
两态 `aria-checked`、`aria-busy`、`aria-disabled`／`disabled` 随共享模型同步，不使用 Switch 上无效的
`aria-pressed`／mixed。状态 TwoWay、Space／Enter、命令／CanExecute、加载和禁用守卫、拖动及取消
继续由 Drawing 负责；浏览器端不另建开关状态或计时器。未知派生类及交互内容／标签模板保留原路径。

标准 `DrawingTreeView` 使用可见 `div role="tree"`，合格已实现行使用 `div role="treeitem"`，
保留主题内容与原生容器内的展开按钮绘图。展开、选择、层级、键盘和 SelectedItem TwoWay 仍由共享树模型负责；
普通数据通过静态 `ItemEnabledSelector` 提供节点禁用状态，禁用祖先的后代也受保护。
标准已注册 `DrawingTreeViewPresenter` 的合格纵向虚拟视口以 `data-mxui-dom-scroll-kind="tree"` 接管滚轮，
偏移同步到原虚拟化模型，缓冲固定为 0，不把内部 ListBox 作为第二份语义列表。
逻辑祖先滚出视口时，原生树仍持有当前行的活动后代；未实现行继续使用既有逻辑查询。
未知派生／呈现器、交互行内容、重排、复杂几何等保留相应 Drawing 路径；本项不是整棵树的 HTML 布局。
真实触摸／笔及完整读屏仍待验。

标准 `DrawingToggleButton`／`DrawingRepeatButton` 使用可见 HTML `button`，保留主题绘图、
共享焦点／键盘、命令及双向绑定。Toggle 以 `aria-pressed=false/true/mixed` 表达三态；
Repeat 沿共享帧时钟执行 Delay／Interval，释放、取消、失焦、禁用或卸载时停止，浏览器不另设计时器。
它们使用 HTML 隐式 button 角色，未知派生类型及交互／可聚焦内容保留 Drawing 路径。

标准 `DrawingCheckBox`、`DrawingRadioButton` 和标准 RadioGroup 的已实现条目也可使用可见
HTML `button` 容器，以 `role="checkbox"`／`role="radio"`、`aria-checked` 和 `disabled` 表达交互状态，
容器内保留原主题绘图。它们复用同一语义身份、场景 Tab／键盘、命令及 MVVM 模型；
CheckBox 支持 mixed，Radio 使用布尔选中状态，互斥及 RadioGroup 值绑定仍由共享模型负责。
这不是透明语义代理，也不是 `input type=checkbox/radio`、HTML 表单提交或整组 CSS 布局。
未知派生类型、交互／可聚焦子内容保留原路径。框架恢复原生焦点时不反向触发选择；浏览器／AT 主动聚焦仍正常回写。

标准 `DrawingSlider` 使用可见 HTML `div role="slider"`，合格的 `DrawingNumericUpDown` 使用
可见 `div role="group"` 拥有已注册的真实 `input role="spinbutton"`；范围值、只读／禁用状态同步到实际输入，
Slider 另有横向／纵向标记。容器保留主题轨道／滑块／数值框绘图；数值框保留小数、格式、草稿及浏览器选区。
它们没有改为 `input type=range/number`，也不接管控件布局。键盘、捕获拖动、刻度、RTL／反向、双端范围
及 MVVM 值均由共享控件负责，DOM 不另做一套步进运算。双端范围仍使用一个语义身份，值表达当前活动端。
未知派生类、交互前后缀、受保护或不合格编辑器保留原路径；模板步进按钮通过真实模板归属检查。
真实触摸、完整读屏及其他浏览器仍待验。

标准 `DrawingComboBox`／单选 Select 使用可见 `div role="combobox"`；编辑／搜索模式使用
`div role="group"` 拥有真实 `input role="combobox"`。模板清除按钮保持独立的原生动作，
候选列表使用可见 listbox 容器；主题绘图、ItemsSource／SelectedItem／Text／SearchText 绑定、
禁用候选及 Popup 选择模型继续复用 Drawing。没有改为 HTML select 或另一套候选集合。
浏览器编辑保留原生选区／输入，仅把候选方向键、F4／Alt+Down 等交回共享编辑会话。
原生容器通过弱引用管理的呈现身份关联候选列表，aria-controls／活动候选可跨独立 Popup 表面同步，
关闭／离页／表面销毁时撤销。真实候选的名称与虚拟查询都读取现有类型化 TextSelector。
第三方派生控件、交互前后缀、受保护或复杂编辑器保留回退；AutoComplete、多选及树选择不自动提升。
合格编辑器挂接到原 Drawing 位置的 DOM 槽中，继承实际变换／裁剪和堆叠顺序，避免在表面根部覆盖场景 Popup。
完整 Gallery 的选择、自由编辑、动态集合、虚拟化及 Scene／Native Popup 焦点结果见上述验证记录；
Debug 主线程响应仍较慢，本项未宣称通过流畅度预算，真实触摸和完整读屏仍待验。

标准 `DrawingTabControl` 将实际 `PART_TabStrip` 提升为可见 `div role="tablist"`，
生成的合格页签头使用 `div role="tab"`，活动内容宿主独立为 `tabpanel`；主题绘图与布局保持原路线。
方向、选中、禁用、名称和内容关联同步到同一套语义身份；tablist 不拥有正文编辑器，关闭按钮保留独立动作。
选中项绑定、方向键／Home／End、Ctrl+Tab／Ctrl+W、集合变化和内容焦点均由共享 Drawing 模型处理。
正文编辑器只将活动原生页签面板内、精确修饰键的 Ctrl／Cmd+W 交回共享窗口；普通编辑按键及 IME 不受影响。
普通 VM 的页签名称复用虚拟条目的类型化名称投影；内容／模板成对刷新，空集合不构造空数据页面。
未知派生、未注册的模板部件及交互页签内容保留相应回退；独立 `DrawingTabStrip` 仍沿原 ListBox 路线。
这里没有预建所有页面、重建 JS 选择模型或将整个页签控件改成浏览器布局。

普通纵向 `DrawingScrollContentPresenter` 可映射为真实 overflow 视口：保留主题滚动条，
不增加 Tab 停靠点；浏览器滚动／揭示通过现有滚动语义同步 Drawing 偏移和虚拟化，
程序滚动则同步原生 scrollTop。被动内容、释放时激活的标准按钮和 Inline 菜单可进一步交给浏览器处理普通纵向滚轮，
并声明 `touch-action: pan-y pinch-zoom`；保留触摸按下／释放／取消以支持点击，平移移动不再重复进入 Drawing。
滚轮到达边界时先同步浏览器偏移，再交还共享输入路由；修饰键、横向滚轮、拖动中的滚轮继续走原路径。
自定义内容／控件、可选择文本、数值交互、按下即激活的按钮及混合滚动祖先不接管输入。
已知按钮／菜单的被动模板部件沿用控件输入约定。偏移、虚拟化和内容绘制仍由 Drawing 同步，尚非整页 CSS 布局。
横向范围、吸附、独立合成、空间视口、包含文本编辑器的视口、自定义 ScrollViewer 子类、复杂祖先变换／效果
及超过 1,000,000 CSS px 的范围保留原有 Drawing DOM 呈现。
实际接管范围可通过 `data-mxui-dom-scroll-input="browser"`、`data-mxui-dom-native-scroll-inputs` 检查。
标准 `DrawingListBox` 另有专用纵向视口：默认 `DrawingListBoxPresenter` 及标准
ScrollViewer＋ItemsPresenter 两部件模板通过实际模板归属和 `ListBox.Scroll` 核对，
以 `data-mxui-dom-scroll-kind="listbox"` 标识。被动行可在 Drawing 父级内接管原生滚轮；
边界先同步偏移再交还 Drawing。点击保留场景焦点，键盘选择前同步尚未发布的浏览器偏移；
选择、TwoWay 绑定、禁用项、集合变化、ScrollIntoView 和回收仍使用原有 ListBox 模型。
它没有另建 HTML 选择状态，也不把每个 option 改成浏览器布局。行中编辑器、数值交互、
未知派生控件及不合格几何仍回退；模板撤换、离页时沿原有宿主生命周期清理。
完整且非虚拟化的合格内容使用有界绘制缓冲：前后各最多一个视口、上限 512 CSS px，供连续滚动时提前呈现真实内容。
缓冲只改变绘制剔除范围，原生视口仍裁剪最终输出，布局、命中与语义边界保持原范围；源裁剪确保浏览器滚动范围不被溢出包装层撑大。
虚拟化／空间视口不扩大实现范围。超过缓冲的大步跳转仍等待后续绘制提交；额外绘制节点与提交成本须单独计量。
ListBox 虚拟视口的绘制缓冲固定为 0，不把未实现的行当作完整内容；原生滚动后仍需 Drawing 生成新可见项。
完整 Gallery 滚轮、点击及回退路径已验收；真实触摸平移、惯性、多点手势和其他浏览器仍待实机验收。
可用 `UseDomRender(enableDataTemplateLayout: true, enableControlTemplateLayout: true, enableNativeScroll: false)`
独立关闭原生视口；保留 DOM 后端及原来的按钮、编辑器和模板布局能力。

编译期可为被动数据模板生成布局描述；该后端可将通过样式资格检查的
`DrawingBorder`／`DrawingGrid`／`DrawingStack`／`DrawingTextBlock` 子树交给 CSS
Grid／Flex 布局。模板仍以正常工厂创建首个真实、已套用主题的原型，未知选择器、
动态状态、动画、复杂绘制或编辑内容保留原工厂。其余条目继续通过 Drawing 外层
参与输入、选择和布局；真实 DOM 文本节点没有单独的焦点或输入所有权。
超过 4096 个节点的描述直接保留原工厂。`Auto` 文本同时使用原生 `dir="auto"`
和 `unicode-bidi: plaintext`，由各条目当前文字分别解析段落方向，避免复用英文
原型的方向；这不表示启用了整个布局树的 RTL 镜像。规则依据
[CSS Writing Modes](https://www.w3.org/TR/css-writing-modes-3/#valdef-unicode-bidi-plaintext)
及 [CSS Text 的行框方向](https://www.w3.org/TR/css-text-3/#bidi-linebox)。

相关协议与生命周期定向测试：
`node --test Source/Tests/Wasm.Render.Tests/template-layout.test.mjs Source/Tests/Wasm.Render.Tests/dom-render.test.mjs`。

颜色滤镜与像素特效：
- `DrawingColorMatrixEffect` 与 `DrawingComponentTransferEffect` 通过浏览器原生 SVG 滤镜（`<feColorMatrix>`、`<feComponentTransfer>`，`color-interpolation-filters` 对应 `sRGB`／`linearRGB`）实现，与模糊、阴影共用同一个滤镜图层；滤镜节点随图层和重绘自动复用与释放，不累积孤立节点。
- `DrawingPixelEffect` 在 DOM 模式下没有可回读的像素缓冲；与 `DrawingShaderEffect` 一致，照常绘制原始内容但不施加像素特效，不抛出异常。需要 CPU 像素特效时请使用 Canvas2D（`UseRender()`）、WebGL2（`UseNativeGPURender()`）或 CanvasKit（`UseSkiaGPURender()`）。

`UseDomRender(enableDataTemplateLayout: false)` 在注册及实际宿主两层关闭布局计划，
直接使用普通数据模板工厂，保留 DOM 按钮／编辑器呈现。没有运行期全局开关。
测试 DOM 替身不验证真实浏览器
布局、完整 Gallery 性能或 AOT 发布，最终状态以完整示例记录为准。
