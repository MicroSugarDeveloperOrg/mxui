# DrawingDataGrid 数据表格

`DrawingDataGrid` 是自绘数据表格：显式列或自动生成列、文本/模板单元格、单列/多列排序、冻结列、过滤/分组、行/矩形单元格选择、
编辑模板与行事务、列拖拽、行头、行详情/变高、双轴虚拟化、异步分页、剪贴板和流式导出。
它不是完整的 Avalonia DataGrid API，也不包含 Ant Design Table 的全部业务能力。

## 组成

- Core：`IDrawingDataGrid`、`IDrawingDataGridCell`、非视觉列及静态值访问器；独立的分页数据源和 CSV/TSV 格式工具，native 和 drawing 控件均可使用。
- DrawControls：`DrawingDataGrid` 及其 Presenter、Row、Cell、ColumnHeader、CellPresenter。
- DrawControls.Styles：每个控件一个 ResourceDictionary，ControlTheme 内含默认模板与状态样式。

控件无内置外观，不使用 IViewHandler、原生表格窗口或每格 Surface，也不要求 Skia。专用 CellPresenter
是默认 XAML 模板的可替换部件，只省去普通文本单元格的额外 TextBlock 树，不绕过 ControlTemplate。

## 使用

```xml
<DrawingDataGrid xmlns="http://www.microsugar.com/mxui"
                 xmlns:vm="using:MyApp" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 ItemsSource="{Binding Rows}" Height="360" SelectionMode="Multiple" FrozenColumnCount="1"
                 AutomationName="业务数据表">
  <DrawingDataGrid.Columns>
    <DrawingDataGridTextColumn x:DataType="vm:Row" Header="名称" Width="2*" Binding="{Binding Name}" />
    <DrawingDataGridTextColumn x:DataType="vm:Row" Header="金额" Width="140"
                              Binding="{Binding Amount}" StringFormat="F2" />
    <DrawingDataGridTemplateColumn Header="状态" Width="Auto" CanUserSort="False">
      <DrawingDataGridTemplateColumn.CellTemplate>
        <DataTemplate x:DataType="vm:Row"><DrawingTextBlock Text="{Binding Status}" /></DataTemplate>
      </DrawingDataGridTemplateColumn.CellTemplate>
    </DrawingDataGridTemplateColumn>
  </DrawingDataGrid.Columns>
</DrawingDataGrid>
```

外层作用域声明页面模型 x:DataType；列的 x:DataType 指定行模型。编译器自发现类型，生成直接取值、
赋值和解析委托；不需要用户 symbols 文件，也没有运行时 XML/反射成员解析。单元格模板支持内联
DataTemplate 或 CellTemplate="{StaticResource key}"，列在普通页面与模板工厂内均静态生成。

列集合支持增删、替换、Move、Clear；Header、Width、MinWidth、MaxWidth、可见/只读/用户排序、缩放及重排开关可更新。
表格和列提供水平/垂直内容对齐，列的显式值作为默认贡献覆盖表格设置，例如金额列可设为 Right。默认主题通过 `:editing` 让编辑器占满格子，结束后恢复当前列/表格默认；自定义主题、样式和部件本地值保留正常优先级。生成行、格、列头和分组头的表格/列 Theme 也是可撤销默认，不覆盖应用直接赋予部件的 Theme。单元格公开只读 `OwnerGrid`，供默认主题静态绑定表格前景色；派生 CellTheme 可以改写颜色。分组缩进由 Styles 提供。

### 列属性的 MXAML 标记扩展

`Header`、`Tag`、`StringFormat` 等列属性支持与普通控件属性相同的资源引用和可发现的 `IMarkupExtension`。例如 `Header="{loc:Loc catalog:column-title}"` 随语言更新，`Tag="{DynamicResource column-metadata}"` 通过表格查找资源。`{}` 前缀保留花括号文本。未知扩展会在源属性位置报编译诊断。列上的附加属性应移到表格本身或单元格模板内的可视控件。

列属性的 `{Binding ...}` 以表格作为数据上下文与资源作用域，支持本地优先级的 `OneWay` 和 `OneTime`。列自身的 `Binding` 属性仍描述行模型，继续支持可编辑列的 `TwoWay` 行访问器。自定义扩展的目标对象是列，根对象与资源解析以表格的树为准。

动态声明随所属表格卸载而暂停，重新装载时从当前语言或资源作用域重新求值。列从集合移除或表格释放时会清理声明与订阅，静态值保留。

### 自动生成列

在模型类型上标注 `[DrawingDataGridColumns]`，构建期生成器（`Mxui.DataGrid.Generator`，随 DrawControls 包以分析器形式提供）为每个公共可读属性生成强类型列：字符串、整数、小数、双精度、日期时间、时长（含可空）为可编辑文本列，布尔为复选框列，枚举及其他可比较类型为只读文本列；`[Browsable(false)]` 或 `[Display(AutoGenerateField = false)]` 隐藏，`[Display(Name, Order)]` 指定标题与顺序；基类属性在前。生成代码在模块加载时登记到 `DrawingDataGridColumnRegistry`。网格的 `AutoGenerateColumns`（默认 false）按数据源的项类型（空集合时取 `IEnumerable<T>` 的 T）查找登记，生成列追加在声明列之后，`AutoGeneratingColumn` 可替换或取消单列；更换数据源类型时替换生成列，关闭时移除。运行时只做类型查找，不读取模型成员，适用于 NativeAOT。

### 行头

`HeadersVisibility` 含 Row 时，presenter 在主体前端显示行头条（从右到左布局时随布局镜像），宽度为 `RowHeaderWidth`（NaN 时用 `DefaultRowHeaderWidth` 32）。列宽、列头、命中测试、网格线与合并单元格仍使用主体坐标，presenter 以 `ContentWidth` 扣除行头宽度。行头内容层与行内容层同步平移，纵向滚动只做平移；只有行重新排列时才排列行头，离开窗口的行头随行池隐藏复用，行释放时一并释放。每个 `DrawingDataGridRowHeader` 显示 `DrawingDataGridRow.Header`，点击选择该行，发布 `:selected` `:current` `:editing` `:invalid`；左上角是带 `:corner` 的同类型元素。外观（背景、分隔线 `AreSeparatorsVisible`／`SeparatorBrush`、状态颜色）全部由主题 `DrawingDataGridRowHeader.mxaml` 声明。

## 表头折行、自动列宽与筛选

表头的外观由 `DrawingDataGridColumnHeader` 的主题负责。WPF 的 `DataGrid.ColumnHeaderStyle` 对应网格的 `ColumnHeaderTheme`，单列的外观可用 `HeaderTheme` 覆盖。需要某一列折行时，可在同一套表头外观内为该列提供 `HeaderTemplate`，用于展示 `Header` 数据。给表头足够的 `ColumnHeaderHeight`，并用固定或最大列宽触发折行。

```xml
<DrawingDataGrid xmlns="urn:mxui:drawing"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 xmlns:sys="using:System" ColumnHeaderHeight="56" CanUserFilterColumns="True">
  <DrawingDataGrid.Columns>
    <DrawingDataGridTextColumn Header="Inventory validation" Width="104">
      <DrawingDataGridTextColumn.HeaderTemplate>
        <DataTemplate x:DataType="sys:String">
          <DrawingTextBlock Text="{Binding}" Wrapping="Wrap" />
        </DataTemplate>
      </DrawingDataGridTextColumn.HeaderTemplate>
    </DrawingDataGridTextColumn>
  </DrawingDataGrid.Columns>
</DrawingDataGrid>
```

`Width="Auto"` 按实际表头及已实现单元格中较宽者取值，并受列 `MinWidth`／`MaxWidth` 约束。虚拟化表格滚入更多单元格时可以增长。用自定义表头模板时，其排版内容也计入自动宽度。程序仍可通过 `SetColumnFilter` 配置过滤。

默认不显示列筛选入口。需要让用户打开列筛选编辑器时，设置 `CanUserFilterColumns="True"`；单列可用 `CanUserFilter="False"` 排除。

## 选择与编辑

沿用 ListBox 的 SelectionMode、SelectedIndex/Item、SelectedIndexes/Items、Shift 范围、Ctrl/Cmd 多选。
CurrentRowIndex 与 CurrentColumnIndex 表示当前格，不把多选后的最小选中索引误作编辑位置。
方向键、Home/End、PageUp/PageDown、Ctrl/Cmd+A 可用；F2/Enter 开始编辑，Enter/Tab 提交，
Escape 取消，Tab/Shift+Tab 移动当前列。组合输入进行中不抢占 Enter/Tab。滚轮、Shift+滚轮、滚动条
及触摸平移共享场景输入。触摸松开后按惯性继续滚动，`IsScrollInertiaEnabled=False` 时立即停下。

文本编辑器仅在编辑时创建。初始编辑文本使用原始值的文化格式，不把显示用的货币前缀或复合格式
送给数值解析器。字符串、int、decimal、有限 double、bool、DateTime、TimeSpan 及相应 nullable
类型具备静态解析器；默认可写路径可编辑，Mode=OneWay 禁止回写。TwoWay 缺少 public setter、
路径经过结构体或类型没有文本解析器时给出编译诊断。代码使用泛型访问器可提供自定义 parser/comparer。

校验失败保留编辑器、EditError 与 :error 状态，不修改旧值；滚动提交失败时保持原视口。
换数据源、换当前列/选择、隐藏或删除列、模板撤换和释放取消编辑并清理输入焦点。
自定义模板列未提供 CellEditingTemplate 时只用于展示；提供该模板后进入下述草稿/提交协议。
显示格式支持 F2 一类 IFormattable 格式和 {0:F2} 一类复合格式；资源颜色保持 Brush。

## 数据与性能边界

索引 IList 不复制、不遍历：视口读取 O(可见行)，远距离选中/定位也不扫描整个源。
普通 IEnumerable 首次快照为索引集合；静默源变化调用 RefreshItems，集合通知在 UI 线程发送。
仅可见行订阅模型属性变化；嵌套路径仅可见格订阅内部节点，根节点由行统一订阅，替换/空路径及
回收时解除旧订阅。非通知模型使用 RefreshItems；不跨线程调度模型事件。

列位置缓存前缀坐标并二分定位横向视口。像素和 Star 列遵守 Min/MaxWidth；Auto 只由可见表头与
单元格的后端文字/模板尺寸逐步增宽，不扫描离屏数据来求全表最大宽度。列声明变化重新测量。
固定 RowHeight 保证 O(1) 行定位；高级行高/分组/详情布局的索引成本见下文，默认不启用。
生成量限于可见行列、每轴少量 overscan；每行最多额外保存两个无数据的隐藏单元格，Presenter
最多保留两个无数据行和两个表头，缓解视口边缘数量变化的创建/销毁抖动。所有缓存由所属控件释放。
普通文本、DataTemplate 树及控制模板复用，旧 DataContext/模型订阅不留在回收池。

显式排序一次投影排序键，稳定排序整数索引，不修改原始集合。排序后源 Add/Remove/Replace
增量映射索引，只读取新增/替换值的键；Move 重排已有键，Reset 重新投影。排序/逆索引构建需要
O(N) 存储，虚拟化不会降低排序成本。选择按源的出现位置保留，重复引用不混淆。
批量恢复一次发布，不对每个选中行重复制作全量快照；大选择差异按身份/值及出现次数线性计算，重复全选不重复工作。
模型属性变更刷新可见值，但不订阅全部离屏模型做 live sorting；需要重新排序时调用 SortBy/RefreshItems，
编辑提交会刷新当前排序。不在绘制时或每帧排序。

滚动时，行窗口不变则保留取值、格式化和嵌套订阅，只更新行位置；跨行只绑定新进入视口的行。
横向滚动时，列窗口不变只排列已有表头及单元格，窗口改变才回收与绑定进入列。
集合通知、RefreshItems、排序、列属性变化会强制刷新，模型通知和主题/字体更新不依赖滚动来生效。

控件挂载到场景后，滚轮、触摸和滚动条拖动按帧合并：输入立即更新偏移，下一帧绘制前只生成最终视口。
ScrollTo 和键盘同步更新；未挂载时全部同步处理。编辑校验失败时拒绝滚动，滚动条回到表格接受的位置。

远程页加载完成只重绑重叠的已实现行，不重建表头和整个视口。
可选的 `RenderPerformanceDiagnostics.Sink` 提供 DataGrid.Realize、DataGrid.PageLoaded 计时，默认关闭。

## 冻结列与多列排序

FrozenColumnCount 是前 N 个**可见**列的冻结数量；隐藏列不占冻结名额。冻结区和横向滚动区
分别裁剪，表头/正文保持同一几何；共享一个 DrawingContentView/Surface，不创建原生子窗口。
冻结宽度超过视口时只实现可见冻结格，横向范围归零；不会因为设置冻结 1,000 列而生成全部格。
切换冻结、列隐藏/删除/重排/缩放和窗口尺寸变化重新计算范围。ScrollIntoView 冻结列不重置
已有横向位置，非冻结列按剩余视口定位。滚动区遮挡部分不进入表格语义快照。

SortBy(column, direction) 按单列排序，SortBy(null) 恢复源顺序；SortByColumns 接受显式
DrawingDataGridSortDescription 列表，SortDescriptions 提供只读快照。普通表头点击替换排序键，
Shift+点击或 Shift+Space/Enter 追加/切换对应键；表头显示方向及多键优先级。
键优先级按列表顺序，最终按源出现位置稳定排序；重复引用选择保持、编辑提交后保持全部排序键。
删除排序列移除其键，绑定替换重新投影，源增量变更仍只读取新增/替换项的键。
重复/未声明/无访问器的键拒绝发布；应用 getter/comparer 抛出时保留上一已接受排序投影与说明。
多键显式排序需要 O(N×K) 键存储与排序比较，成本随数据量增长。

## 过滤、分组与高级行布局

SetFilter、GroupBy、ConfigureView 接受显式谓词/静态访问器，不使用反射路径。
过滤后稳定排序，随后按键首次出现顺序分组（最多 16 层）；Groups 提供父子关系、起始数据行索引、
数据行数量及 IsExpanded。分组表头不是数据行，SemanticRowCount 不计入分组表头。
SetGroupExpanded 验证组属于当前投影；SetGroupsExpanded 批量切换只重建一次高度索引。
远格定位展开相应祖先组。重建后旧组对象退役；同路径键的展开状态在刷新中恢复。
选择按源出现位置恢复；谓词/比较器失败不发布半完成配置。过滤/分组显式处理 O(N)，
分组源通知重建投影；默认不随单行数据的变化重新筛选，需要时设置 `IsLiveFiltering=True`。

RowHeightSelector 提供有限正值，配置失败保留原选择器和布局；AutoRowHeight 仅测已实现的模板/文字。
RowHeight 是未测量估值；测量后增高，减少内容或改变宽度后需要 RefreshRowHeights 重新估算，
不承诺预先知道全部离屏高度。RowDetailsTemplate 是静态工厂，只有展开且进入视口才创建，
移出/收起即释放；详情区采用显式 RowDetailsHeight，不混入单元格命中范围。
当前详情展开和已测高度按视图索引保存，数据投影/源变化会清除，不把旧坐标套给新行。

高级布局首次创建 O(N) 高度索引；前缀和与偏移查询/单行高度更新 O(log N)，视口实现仍有界。
默认固定高度、无分组/详情布局不分配该索引。行高回调必须是纯计算；远程未加载项为 null，
不要在回调或值 getter 内同步加载数据。分页与高级布局的可见页请求保持接通。

## 编辑模板与行事务

CellEditingTemplate 支持内联和 StaticResource；x:DataType 使用 DrawingDataGridEditContext，
模板 TwoWay 绑定 Text 草稿，而非立即回写 Item。模板可组合其他自绘元素，但提交仍通过列访问器的
文本解析/写入，不推断任意第三方控件协议。

```xml
<DrawingDataGridTextColumn xmlns="http://www.microsugar.com/mxui"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                          xmlns:d="using:MicroSugar.Mxui.DrawControls"
                          xmlns:vm="using:MyApp" x:DataType="vm:Row" Binding="{Binding Name}">
  <DrawingDataGridTextColumn.CellEditingTemplate>
    <DataTemplate x:DataType="d:DrawingDataGridEditContext">
      <DrawingTextBox Text="{Binding Text, Mode=TwoWay}" />
    </DataTemplate>
  </DrawingDataGridTextColumn.CellEditingTemplate>
</DrawingDataGridTextColumn>
```

BeginningEdit/CellEditEnding 可取消开始/提交，PreparingCellForEdit 提供编辑树。
回调切源/切格、递归 BeginEdit、模板工厂改变视图及准备事件抛错均不留下陈旧编辑器。
文本框组合输入期间禁止提前提交。模板替换/释放清理整个生成树。
默认 CellPresenter 子类通过命名 PART_ContentPresenter 连接内容拥有者，而非要求精确类型匹配。

BeginRowEdit 使用可写列的 IDrawingDataGridValueWriter 保存原始值；单格提交暂写模型，
CommitRowEdit 最后刷新投影，CancelRowEdit 以原类型恢复，不经过格式化/再解析。
切源或 Dispose 尝试回滚。模型拒绝恢复时返回失败/EditError；原视图仍有效则保留事务供重试。
这是控件级回滚，不等价于数据库事务或任意模型副作用撤销。

## 矩形选择、剪贴板、列拖拽和导出

SelectionUnit=Cell、SelectCells、SelectedCellRange 和 :selected 格状态支持矩形范围；
Shift+方向键/Home/End/PageUp/PageDown 扩展，跳过隐藏列；Ctrl/Cmd+C/V/A 接入共享剪贴板。
不可变的 CellSelection／SelectedCellRanges 支持 TwoWay MXAML 绑定、Ctrl/Cmd 增减、Shift 扩展及不连续区域／空洞；语义 add/remove 精确增减，不扩为包围矩形。SelectedCellRange 表示活动区域。复制保留空洞为空字段，多区域支持单值填充，矩阵粘贴需单个矩形。
视图/列集合变化清除旧坐标范围。异步粘贴验证场景、焦点、选区、当前格及数据版本租约。

TSV 支持 Unicode、嵌入换行/制表符和双引号。默认限制 100,000 格，输入解析另限制 16 MiB；
拒绝隐藏/只读/未加载目标及活动行事务。先解析整个批次再写；模型 setter 拒绝时可能已部分写入，
DrawingDataGridPasteResult 返回成功写入数和失败坐标，不承诺任意模型原子事务。
Export(TextWriter) 逐行写当前视图或选区、可选表头/分隔符/格式，取消或变更视图时终止；
不实现全表控件，不由框架决定文件路径或写磁盘。模板列没有 Binding 时导出空字段。
电子表格公式转义等业务策略由调用者决定。

完整远程查询使用 ExportAsync，通过分页源的独立查询流读取；打印使用 mxui-extensions 中的 DrawingPrintDocuments.CaptureAdvancedAsync，保留分组表头和正文合并。均不填充视口缓存或读取占位项，可选 provider 版本及严格快照校验。同步 API 拒绝远程占位项；CSV 失败可能保留已写前缀，打印不发布部分文档。

CanUserReorderColumns/列 CanUserReorder、ColumnReordering/ColumnReordered 控制重排。
表头超过拖动阈值停止点击排序，显示落点，跨表头释放仍交给捕获方收尾；列对象及当前列身份保持。
手势落点按当前可见表头定位，列拖动和范围拖选到视口边缘时自动滚动；取消、释放、离树或失焦会停止。列拖动滚动非冻结横轴，范围拖选还支持纵向滚动；程序 ReorderColumn 可定位任意声明列。
CanUserReorder=False 禁止拖动该列，不代表固定其绝对位置；需要固定位置可在事件中取消。

## 异步分页

Core 的 PagedItemsSource<T> 与 IAsyncIndexedDataSource<T> 不依赖 DrawControls。
IList 索引读取 O(1)、未加载返回 null、绝不隐式 I/O 或枚举；Count 未知时先 LoadPageAsync(0)。
页面视口通过 RequestRange 明确需求；默认每页 128、缓存最多 8 页、最多 2 个并发 provider 请求。
LRU 不淘汰当前视口；需求超出容量拒绝且保留已接受范围。全部缓存槽已被视口钉住时拒绝新的离屏
显式加载，调用者可移动/释放需求或增大容量。调用者拥有数据源，控件退订但不 Dispose 借用源。

同页共享任务，过期视口取消队列和请求，换查询/释放立即完成退役任务，忽略 provider 的迟到结果。
provider 即使忽略取消也不会突破并发上限，但会占用该槽直至完成，因此必须正确实现异步和取消，
不能在 LoadPageAsync 的同步前缀执行阻塞工作。错误可重试，LoadError/IsLoading/PageLoaded 可观察。
缓存/通知在指定 UI dispatcher 上发布；不能在后台直接修改控件或读取 UI-owned 缓存。

DataSortDescriptor/DataFilterDescriptor 是 provider 显式键，SetQuery 开启新查询；
本地排序/过滤/分组不得枚举远程占位项。不提供服务端分组协议或通用持久化写回。
ExportAsync 逐页处理捕获的查询，不填充视口缓存，复用并发限额；回调不经 UI dispatcher，
UI 进度需自行调度。Task.Run 不保证单线程 Wasm 上存在另一个物理线程，provider/写入仍不可同步
长时间阻塞；必要时使用真正的后台 worker 或异步让出。总数变化/不完整页拒绝，取消可中止；
服务端一致性快照由 provider 保证。
整表远程导出使用此入口，DrawingDataGrid.Export 不输出未加载占位项。

合并单元格与异步分页可以同时使用。不会枚举未加载数据做本地分组，也不把控件显示片段当作多份业务单元格。

## 表格语义与平台支持边界

Core 提供 IDrawingSemanticTableElement、TablePartElement、TableCellElement，声明数据行列数量、
绝对索引、当前格/选择、只读值与选择/赋值动作。行列索引从 0 开始；表头行索引为 -1。
列索引沿声明顺序，隐藏列保留索引但查询返回不可用。按索引查询远处格仅实现一个视口，
不枚举全表或隐式修改选择；选择/赋值遵守 disabled、只读、编辑校验及已有输入规则。
回收格的表格/坐标变化时更换语义 ID，旧 ID 不会操作复用后的另一行；语义缓存随场景释放。

| 平台 | 支持 | 不支持 |
| --- | --- | --- |
| WinForms UIA / WinUI | Grid/GridItem、SelectionItem、Value、表头 Invoke、逻辑层级 | Table 模式 |
| Wasm | grid/row/gridcell/columnheader、绝对 ARIA 索引/计数/选择、aria-owns、当前格 | |
| Android | 虚拟节点层级、CollectionInfo/CollectionItemInfo、选择/文本赋值动作 | |
| GTK3 / macOS | 表格/行/格/表头角色、逻辑子树与选择/激活动作 | ATK/NSAccessibility 全套索引表格协议 |
| GTK4 | 平台可用角色/选择/激活动作映射 | 完整表格索引协议 |
| iOS | 平台可用角色/选择/激活动作映射，UIAccessibility 数据表的行列数和行列范围 | |

UIA 的 [Grid](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.provider.igridprovider?view=windowsdesktop-10.0)
按数据行计数；[ARIA 行列约定](https://www.w3.org/WAI/ARIA/apg/practices/grid-and-table-properties/)
使用从 1 开始的索引并计入表头。桥接做显式转换，**不能直接使用从 0 开始的索引**。
WinForms MSAA 提供角色/选择基础映射，不等价于上述 UIA 模式。模板列可通过其子控件暴露语义，
但不把任意 DataTemplate 自动拼成可编辑文本值。

## 合并单元格

`MergedCellsSource` 声明正文的合并区域。正文合并支持分组标题、行详情及异步分页。

## 限制

- 不支持服务端分组/持久化和离屏行的精确自动高度；各平台的表格无障碍能力见上表。
- 显式全表排序和过滤会读取全表模型。

## 示例

共享示例的 DataGrid 页使用 20,000 行、32 列，包含冻结前两列、多列排序、恢复源顺序、过滤/分组和编辑。
