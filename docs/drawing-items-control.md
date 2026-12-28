# 自绘列表控件

`DrawingItemsControl` 把数据集合显示为自绘元素，`DrawingVirtualizingItemsControl` 只生成可见范围内的项目，`DrawingScrollViewer` 负责滚动。

## 数据与容器

Core 定义 `IDrawingDataTemplate` 与 `IDrawingItemsControl`；DrawControls 提供委托构造的 `DrawingDataTemplate`、`DrawingItemsControl` 和生成的 `DrawingItemContainer`。它们独立于 Native 的 `DataTemplate`/`IVirtualView`。

`ItemsSource` 借用可枚举数据，不 Dispose 数据项；实现 `INotifyCollectionChanged` 时自动刷新。没有通知的来源可调用 `RefreshItems()`。`ItemTemplate` 每次为数据项生成新的、未挂载的自绘根节点，容器的 `DataContext` 为该数据项。ItemsControl 拥有容器及模板生成树，移除、更换模板或释放控件时 Dispose 它们。模板不得直接返回借用的 `IDrawingElement` 数据项作为生成视觉根。

默认使用 `DrawingStack` 排列容器。带有效索引的 `Add`、`Remove`、`Replace` 和范围 `Move` 通知会增量更新，未受影响容器保留身份；范围移动仅重排已有容器，不重建模板。新容器在改动可见集合前构造，工厂失败时旧容器保持可用。`Reset` 与未知索引回退整批重建。显式 `RefreshItems()` 也会整批重建。

祖先或 `DataTemplates` 声明变化时，重新检查已实现项目实际选中的模板与工厂作用域；两者均未改变则保留容器和生成树，不因无关声明或普通重挂接销毁项目状态。继承、资源和实时绑定仍照常接收树变化。显式模板若不匹配，仍参与隐式模板回退；模板顺序、匹配结果或工厂作用域变化会整批重建。检查匹配时发生的来源重入改动会在检查结束后处理。模板观察器仅退订离开的作用域集合，保留共同作用域的订阅；目标释放后全部退订。

## 虚拟化

`SetRealizationWindow(start, count)` 可由宿主指定需要生成的项目索引范围，默认窗口覆盖全部项目。窗口移动时保留同一数据项对应的重叠容器，只构造进入窗口的新项，并按回收配置处理离开的容器；未进入窗口的惰性来源元素不会被完整物化。`IList` 来源用索引直接读取窗口；其它 `IEnumerable` 来源须从起点跳过，深位置读取成本随索引增长。窗口启用期间，源集合通知以窗口内整批刷新处理。这个低层 API 不计算滚动总高度，也不自动监听 viewport；需要滚动时由 `DrawingVirtualizingItemsControl` 或宿主提供索引与位置的映射。

`DrawingVirtualizingItemsControl` 提供固定项目高度的纵向 viewport 路径。`SetViewport(verticalOffset, viewportHeight, itemExtent, overscan)` 根据滚动位置计算实现窗口，并将容器排列到相对 viewport 的位置；`TotalExtent` 提供宿主滚动条所需的完整内容高度，`VerticalOffset` 为钳制后的有效偏移。`ItemsSource` 必须实现 `ICollection`，避免为取得数量遍历惰性或无限序列。更换来源或可观察集合变化时自动重算 viewport。无通知来源改变后，需先调用 `RefreshItems()`，再调用 `RefreshViewport()`。

项目高度不同时使用 `SetVariableViewport(offset, height, extentForIndex, overscan)`。高度回调按索引提供正的有限值；控件在配置或刷新时建立前缀偏移索引，用二分定位可见区间，`GetItemOffset(index)` 同时表示未生成项目的范围占位。索引建立需要 O(N) 时间和空间；单纯滚动复用索引，不枚举或生成窗口外数据项。集合通知后重新建立索引；无通知的高度变化调用 `RefreshViewport()`。无效高度或生成工厂异常不会提交新 viewport 状态。

超大列表可用 `SetSparseViewport(offset, height, estimatedItemExtent, itemExtentOverrides, overscan)`：绝大多数项目使用正的估计高度，只为已知例外项保存真实高度。索引占用 O(K) 空间、构建 O(K log K) 时间，其中 K 是例外项数；定位可见范围依赖二分查找，不遍历全部数据项。估计值影响未测量项目的滚动位置；取得真实高度后更新例外字典并调用 `RefreshViewport()`。例外字典的键是当前数据源索引；集合插入、删除或重排时调用方须同步调整这些键，越界键会被拒绝。如果每项高度都必须先精确已知，使用 `SetVariableViewport`。

`AutoEstimateItemExtent` 用已生成项目的真实高度逐步纠正纵向项目的估计高度。`DrawingSpatialItemsControl` 提供横向、二维和换行视口与空间键盘导航，`DrawingVirtualizingWrapPanel` 提供固定单元格的换行布局。

## DrawingScrollViewer

`DrawingScrollViewer` 是纯自绘滚动宿主，可通过互斥的 `Content` 接一个借用的普通自绘节点，或通过 `Items` 接一个借用的 `DrawingVirtualizingItemsControl`。它按自身布局区域配置 viewport，裁剪越界内容，处理未被子节点消费的冒泡滚轮事件，并提供 `VerticalOffset`、`ExtentHeight`、`ScrollableExtent` 和 `ScrollChanged`；普通内容还支持横向滚动。`ItemExtentProvider` 选择完整可变高度索引；`SparseItemExtents` 选择稀疏索引，`ItemExtent` 在该模式下是未测量项目的估计高度。设置一个模式会清除另一个。宿主释放或换子项不会 Dispose 借用的内容/列表；调用方仍拥有它们。`IDrawingScrollViewer` 仅描述自绘树内的滚动状态，不是 Native 控件的映射接口。

### 焦点恢复与滚动位置

宿主失焦时，`DrawingScene` 清除实际焦点、悬停与指针捕获，但通过焦点范围弱记忆保留最近的焦点节点。宿主重新获焦时，优先恢复仍在树内、可见、可交互且可聚焦的节点；无有效记忆时选择首个可聚焦节点。两者都不自动调用 `BringIntoView`，因此不会因窗口激活或原生/自绘区域间的焦点往返撤销用户的滚动位置。首次宿主获焦同样不滚动，避免虚拟列表 overscan 中的节点挤动视口。

显式 `Focus()`（包括已聚焦节点）、`DrawingFocus.RestoreFocus()`、Tab 导航、指针选择以及显式 `BringIntoView` 会把目标滚动到可见位置。宿主获焦前已经请求的焦点不会被弱记忆覆盖。滚动容器不为焦点恢复另存一份偏移，也不阻止内容大小变化造成的正常偏移钳制。

### 与 Native ScrollViewer 的关系

Native `ScrollViewer` 由 `Controls.ScrollViewer` / `IScrollViewer` 与各平台 `ScrollViewerHandler` 映射。若宿主把承载 `DrawingScene` 的原生视图放入 Native `ScrollViewer`，Native 容器负责移动与裁剪该视图，`DrawingScene` 只负责绘图；自绘控件无需因此依赖 Native 滚动接口。只有启用窗口化虚拟列表、确实需要根据可见范围生成项目时，宿主才按需把原生偏移与视口大小传给列表，并负责内容高度的组合；不要给 `IDrawingScrollViewer` 直接接平台 `VScrollBar`、`Gtk.Adjustment` 或 WinUI `ScrollBar`，这会绕开 `ViewHandler`。要把自绘内容放进原生布局，用 `DrawingContentView` 包装它。

## 容器回收

`ContainerRecycleLimit` 默认 0，容器离开窗口时立即 Dispose。设置正数后，可将清洁、已摘树的容器壳放入有界回收队列；旧数据模板生成树和订阅在入队前被销毁，下一次使用时重新生成。存在额外本地属性、绑定、样式贡献或 StyleClasses 的容器不回收，以免把一个项目的状态带给另一个项目。数据项始终借用，绝不随容器一起 Dispose。启用回收时，调用方不应把外部事件处理器长期挂在生成容器上；需要按项目生命周期管理这类订阅。
