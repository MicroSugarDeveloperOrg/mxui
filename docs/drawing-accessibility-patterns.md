# 自绘控件的无障碍语义

自绘控件通过一组可选的语义接口，向读屏器等辅助技术提供数值、选择、展开和层级信息。本文列出每种控件提供的语义、各平台的映射，以及应用需要做的事。

## 应用需要做什么

- 自定义模板使用图片或复杂标题时，请设置可绑定的 `AutomationName`。
- 列表和树的复杂业务项用 `SemanticItemNameSelector` 提供名称，控件不会调用任意模型的 ToString。
- 日期和菜单中的复杂标题或内容，由应用模板提供可读名称。

## 控件与模板的职责

Core 定义可选的 `IDrawingSemanticRangeElement`、`IDrawingSemanticSelectionElement`、`IDrawingSemanticSelectionItemElement`、`IDrawingSemanticHierarchyElement` 和 `IDrawingSemanticExpandCollapseElement`。控件维护数值、选择与展开状态，模板负责显示。平台桥只投影状态和回送操作，不保存第二份选择或展开状态。

| 控件 | 角色与操作 |
| --- | --- |
| Slider、ScrollBar | 范围最小／最大／当前值、大小步进、设置值 |
| NumericUpDown | SpinButton、可空数值、只读状态；空值不冒充零 |
| ProgressBar | 只读范围；不确定进度不导出虚构的当前值 |
| ListBox／ListBoxItem | List／ListItem、单／多选、必选约束、逻辑索引和所属列表 |
| TreeView／TreeViewRow | Tree／TreeItem、选择与展开分别操作；叶节点不导出展开操作；层级、同级位置、同级总数与父行 |
| TabControl／TabHeader | Tab／TabItem、单选与必选；关闭按钮等独立输入仍有自身语义 |
| Expander（Collapse） | Expander、Expanded／Collapsed；展开状态不表示为 Checked |
| ComboBox／TreeSelect／Cascader、DatePicker／TimePicker | ComboBox 角色与显式展开／折叠；沿用控件的弹出状态与只读限制 |
| MenuItem | 子菜单显式展开／折叠；无子项为 Leaf |
| ScrollViewer | 百分比、视口比例、双轴大小步进；无可滚动轴为 -1 百分比 |

- 默认树模板的内部列表和包装项不会作为独立列表重复播报，树行的展开标记也不会重复成为语义节点或 Tab 停靠点。第三方模板中的独立输入不会被无条件隐藏。
- 操作会拒绝失效的 ID、禁用的祖先、只读范围、非有限或越界的数值、不可展开的叶节点，以及违反必选和单选约束的请求。
- 回收的容器更换所属项后，旧的语义 ID 失效。更换皮肤不改变控件状态。
- 数值接口使用 double。NumericUpDown 的 decimal 精度以控件模型为准，**不要把原生无障碍数值接口当作无损的 decimal 传输。**

## 平台映射

| 平台 | 范围值 | 选择 | 展开与树结构 |
| --- | --- | --- | --- |
| WinForms | UIA RangeValue、MSAA 角色／Value；空值或不确定进度不发布有效的 RangeValue Pattern | UIA Selection／SelectionItem；MSAA Selectable／Selected | UIA ExpandCollapse；MSAA Expanded／Collapsed；原生父子关系与 PositionInSet／SizeOfSet |
| WinUI | UIA RangeValue | UIA Selection／SelectionItem | UIA ExpandCollapse、Level／PositionInSet／SizeOfSet |
| GTK3 | ATK Value；拒绝只读写入 | ATK Selection、选中状态和 selection-changed | Expandable／Expanded、独立的 select／expand action、父子节点 |
| GTK4 | 原生 Range／ProgressBar，语义范围属性 | selected／multiselectable 与原生动作回送 | 原生 Expander、expanded／level／pos-in-set／set-size；GTK 4.10+ 更新 Accessible parent |
| Android | RangeInfo；SetProgress／前后步进；受原生 float 精度限制 | CollectionInfo／CollectionItemInfo、Select／ClearSelection | Expand／Collapse action、状态描述及虚拟父子节点 |
| macOS | NSAccessibility 数值、min／max、increment／decrement | Selected／SelectedChildren、原生选择动作 | Expanded、DisclosureLevel、Index 与父子元素 |
| iOS | Adjustable trait 与 increment／decrement | Selected trait、自定义选中／取消动作 | 自定义展开／折叠动作、状态值与层级提示 |
| Wasm | input range／number；进度与滚动条 ARIA range 属性 | listbox／option、tree／treeitem、tablist／tab；selected、multiselectable、active-descendant | expanded、level、posinset／setsize；键盘／原生 input 回调至同一语义桥 |

软件、原生 GPU 和 Skia GPU 宿主使用所属平台的同一套语义，不因绘制模式产生第二份控件状态。

## 模态弹层

最上层打开的模态弹层会把辅助导航限制在自己及其锚定的子 Popup 内，契约为可选的 `IDrawingSemanticScope`。背景、父模态及已开始关闭的 Popup 会被排除，但不会修改应用的可见性或属性值。模态关闭后恢复业务控件。

这个范围只针对自绘树，不阻止读屏器浏览窗口边框或切换到其他应用，也不包括独立的 native 窗口和原生嵌入控件。

## 虚拟化列表与树

`IDrawingSemanticVirtualSelection` 把逻辑项与可视容器分开，辅助技术可以查询尚未创建容器的项。

- ListBox 和 TabControl 可以查询任意已有的项，树可以查询已加载但处于折叠状态的子树。查询不会滚动、创建模板或发起远程加载。
- `GetVirtualSelectionItem`、`FindItem`、`GetSelection`、`SetSelectionAll` 使用逻辑项。`GetChildCount`／`GetChild` 按索引查询，`GetChildren`／`GetParent` 供需要子项 ID 数组的平台使用。
- 只有显式的 `Realize` 才会展开祖先并滚动到该项。
- 数据源结构变化后，旧的项 ID 失效。普通滚动和选择不会使 ID 失效。查询途中结构发生变化时，不发布旧的子项数组。
- 可以查询禁用的项，但不能写入禁用祖先下的项，也不能违反必选和单选约束。

| 平台 | 离屏项的查询方式 |
| --- | --- |
| WinForms／WinUI | UIA ItemContainer／VirtualizedItem |
| GTK3 | 按索引延迟创建子节点，支持完整的 Selection／SelectAll／ClearSelection |
| GTK4 | 4.10 及以上支持 first-child/next-sibling/parent 延迟查询。低于 4.10 时只提供可见项 |
| macOS | SelectedChildren 可以返回离屏的选中项 |
| iOS | UIAccessibilityContainer 的 count/index/element 查询 |
| Android | 逻辑离屏节点和子项 ID，有数量上限的文字搜索。AccessibilityFocus 与业务选择、键盘焦点分开，ShowOnScreen 调用 Realize |
| Wasm | 通过“Read next items”动作分页读取，不会为整张表生成 DOM |

## 平台限制

- 滚动：WinForms／WinUI 提供 UIA Scroll Pattern。GTK3、Apple 和 Android 映射滚动动作。Wasm 的 region 用 PageUp／PageDown 步进。GTK4 的 region 角色不等于完整的原生 Scroll Pattern。
- Wasm：普通 ARIA div 没有通用的“设置任意值”回调，滚动条通过键盘操作设置值。ComboBox 用 ArrowDown／Escape 展开和收起。被模态弹层排除的节点标记为 inert／aria-hidden。
- iOS 使用嵌套的 accessibility container 和层级提示表示树。
- 动态或远程树只查询已加载的数据。

文本框的无障碍语义见 [DrawingTextBox](drawing-text-box-design.md#辅助功能)。

平台 API 说明见 [GTK Accessible state 更新](https://docs.gtk.org/gtk4/method.Accessible.update_state_value.html)、[GTK 无障碍设计](https://docs.gtk.org/gtk4/section-accessibility.html)和 [NSAccessibilityProtocol](https://developer.apple.com/documentation/appkit/nsaccessibilityprotocol)。
