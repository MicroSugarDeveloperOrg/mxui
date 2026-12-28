# 层级表格

`DrawingTreeDataGrid` 用于显示和编辑可展开的层级数据，也可以显示普通的平面数据。

控件在 `Mxui.DrawControls.TreeDataGrid` 包里；Ant Design 外观放在可选的 `Mxui.DrawControls.TreeDataGrid.Styles`（`AntDesignTreeDataGridTheme`，使用 Ant 主题的 `antd.*` 资源，需与 Ant 主题一起注册）。控件本体不含外观，其他主题只依赖核心即可为其提供完整模板。运行库只依赖公共 DrawControls/Core 协议，不调用或继承 `DrawingDataGrid` 的行、列、选择、编辑或 presenter。

普通应用在共享 `MxuiApplication.OnConfigureApplication` 中调用 `UseAntDesignTreeDataGrid()`；已有的公共主题、字体和平台能力沿原入口注册。也可直接添加 `AntDesignTreeDataGridTheme`，或完全提供自己的主题。应用无需批次、预热、强制布局或手动释放页面。

## 数据与声明

支持普通 ViewModel、`IEnumerable`/`IList`、`INotifyCollectionChanged` 和嵌套 `INotifyPropertyChanged`。数据源借用模型和集合，不接管其生命周期。稳定源路径与可视行序号分开：排序、过滤、展开、插入和移动后，选择仍指向原来的模型出现位置；重复模型的两个出现位置彼此独立。

```xml
<DrawingTreeDataGrid ItemsSource="{Binding Records}"
                    SelectedItem="{Binding Selected, Mode=TwoWay}"
                    CanUserSortColumns="True" CanUserResizeColumns="True">
  <DrawingTreeDataGridHierarchicalExpanderColumn Header="名称" Width="280"
      x:DataType="vm:Record" ChildrenBinding="{Binding Children}"
      HasChildrenBinding="{Binding HasChildren}"
      IsExpandedBinding="{Binding Expanded, Mode=TwoWay}">
    <DrawingTreeDataGridTextColumn Binding="{Binding Name, Mode=TwoWay}" />
  </DrawingTreeDataGridHierarchicalExpanderColumn>
  <DrawingTreeDataGridTextColumn x:DataType="vm:Record" Header="金额"
      Binding="{Binding Amount, Mode=TwoWay}" StringFormat="{}{0:N2}" />
  <DrawingTreeDataGridCheckBoxColumn x:DataType="vm:Record" Header="启用"
      Binding="{Binding Enabled, Mode=TwoWay}" />
  <DrawingTreeDataGridTemplateColumn Header="操作">
    <DrawingTreeDataGridTemplateColumn.CellTemplate>
      <DataTemplate x:DataType="vm:Record">
        <DrawingButton Content="执行" Command="{Binding Execute}" />
      </DataTemplate>
    </DrawingTreeDataGridTemplateColumn.CellTemplate>
  </DrawingTreeDataGridTemplateColumn>
</DrawingTreeDataGrid>
```

示例片段省略页面的默认命名空间、`x`、`vm` 声明。完整声明、两套皮肤和普通 ViewModel 见 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 示例中的“层级表格”页。可用属性元素 `<Binding Path="…"/>`，也可显式写 `<DrawingTreeDataGrid.Columns>` 和 `<…Inner>`。列的 `Header` 可为有自己绑定的视觉内容；列的 `x:Name` 可被其他普通控件的 `ElementName` 引用。

编译期生成静态读写和路径观察，不在运行时反射业务成员。行绑定支持模式、嵌套/可空路径、索引器、转换器、FallbackValue、TargetNullValue、资源参数以及显式源；标量列属性绑定到所属控件的 ViewModel。模型类型从 `ItemsSource` 推断，或由列的 `x:DataType` 明确声明。没有静态类型的路径会报编译错误，不静默改成反射绑定。自定义值类型的文字解析可用静态 `DrawingTreeDataGridValueParser` 或转换器提供。

代码配置可用 `DrawingFlatTreeDataGridSource<T>` / `DrawingHierarchicalTreeDataGridSource<T>` 及 fluent 方法。可写列使用 `DrawingTreeDataGridBinding<T,TValue>` 的读、写委托；仅提供 `Func<T,TValue>` 为只读访问。显式 `Source` 与声明式 `ItemsSource` 互斥，避免两个数据所有者。

## 修改外观

修改外观只需 Style、ControlTheme、ControlTemplate 和 DataTemplate。控件不向视觉部件写本地颜色、边框、透明度或外观尺寸。列的对齐、模板和容器主题作为低于应用样式/模板/本地值的默认贡献；替换模板、回收、卸载时撤销旧贡献和订阅。

| 层 | 功能职责 | 皮肤能改变的内容 |
| --- | --- | --- |
| DrawingTreeDataGrid | 数据、命令、当前编辑和输入协调 | 根结构、滚动容器、列头位置、背景、边框 |
| RowsPresenter / CellsPresenter / ColumnHeadersPresenter（完整名称都以 `DrawingTreeDataGrid` 开头，下同） | 有界实现、行高索引、列宽、冻结和视口布局 | 在模板中的位置、容器主题、文字/绘制资源、网格线；复用原类即可 |
| Row / Cell / ColumnHeader | 模型、选择、展开、编辑、排序、拖动状态 | 完整模板、尺寸、间距、状态视觉、字形、编辑器 |
| CellPresenter | 按编辑状态选择应用提供的模板 | DisplayTemplate / ContentTemplate / EditingTemplate；也可在完整单元格模板中直接绑定状态 |
| 可选 `DrawingTreeDataGridIndentPresenter` / `DrawingTreeDataGridGridLinesPresenter` | 默认主题的缩进与线条装饰 | 单位、画刷、线宽，或完全省略；运行库不依赖这些装饰 |

根模板只要求 `PART_RowsPresenter`；`PART_ColumnHeadersPresenter` 和 `PART_ScrollViewer` 可选。行模板要求 `PART_CellsPresenter`。不提供 ScrollViewer 时，RowsPresenter 在有限布局预算内仍有界实现。手机等窄视口可将 `FrozenColumnCount` 设为 0 后横向滚动；示例中有可绑定的“冻结首列”开关。列头的 `PART_ResizeThumb` 可选；不使用默认装饰无需写新的 presenter。

`Columns`、`Rows`、`ElementFactory`、`Scroll` 和行/单元格状态可用于模板绑定。行的标准 CellsPresenter 声明为：

```xml
<DrawingTreeDataGridCellsPresenter x:Name="PART_CellsPresenter"
    Items="{TemplateBinding Columns}" Rows="{TemplateBinding Rows}"
    ElementFactory="{TemplateBinding ElementFactory}" ClipToBounds="True" />
```

行支持 `:selected` / `:expanded` / `:leaf`；单元格支持 `:selected` / `:editing` / `:invalid` / `:readonly`；列头支持 `:sortascending` / `:sortdescending` / `:resizable`。`nth-child`/`nth-last-child` 按完整逻辑索引匹配，虚拟滚动后不会按当前容器池重新编号。

文本列可选择 `UseDrawnCells`，非编辑时由 CellsPresenter 使用真实后端文字布局直接绘制，不为每格创建视觉控件。其画刷、padding、选中色、网格线均为样式属性；需要任意视觉结构的皮肤可用普通 Setter 将根的 `PreferCellTemplates=True`，继而替换单元格模板。编辑或无障碍查询会按需实现当前单元格；这些实现随视口和行回收，绘制资源随释放周期清理。

默认文字编辑模板绑定 `EditText` 和 `CommitEditCommand`。软键盘“完成”校验失败时保留编辑器和键盘；成功时恢复表格焦点。自定义模板可改变提交策略。IME 组合优先于表格 Enter/Tab；已提交焦点移动到所属 Popup 内不会误提交。应用无需转发键盘事件或重写 presenter。

示例中的表格皮肤和卡片皮肤使用相同的 presenter 类型；后一套替换根/行模板、将列头移到底部并更改行尺寸、边框及间距。

## 功能与限制

- 行/单元格单选、多选、范围、锚点、批量通知；`SelectedIndex` / `SelectedItem` 默认双向，选择命令遵守 `CanExecute` 和编辑校验。
- 同级稳定排序、比较器、三态排序、过滤/重新过滤；源路径不随视觉排序改变。默认排序每轮每个同级模型只读一次业务键。
- 自动/像素/星号宽度、最小/最大宽度、隐藏、冻结、列重排/缩放、RTL 和两轴有界实现；稀疏行高覆盖支持离屏修改、集合重映射及移动。
- 文本、二/三态勾选、模板、层级展开、行头列；按需创建编辑器、Tab 跳过不可编辑/隐藏列、校验错误、取消/事务回滚和自定义 CellRenderer。
- 展开/折叠/递归操作、可选异步子项加载、取消和错误；旧数据源/旧请求的结果不得覆盖当前源。真正异步完成需要 UI dispatcher 或同步上下文。源不读取尚未加载的远程子项来伪造行。
- 控件内鼠标行移动、列拖动和边缘自动滚动；移动拒绝排序/过滤后的歧义、固定/只读集合和循环。多集合修改失败会回滚，回调替换源时取消。`RowDragStarted` / `RowDragOver` / `RowDrop` 提供业务接入。跨应用数据序列化和跨集合业务 Move 删除事务不由本控件自动推断。
- 共享 TreeGrid 语义同时提供表格单元格、逻辑层级、选择、展开和滚动；虚拟行/格按需查询，源版本变化后旧格 ID 失效。
- 树投影拒绝循环、超过 1024 层或 1,000,000 个节点；非索引枚举有节点预算，持续重入有明确有界失败，避免栈溢出或无限布局。该预算是故障边界，不是远程分页或无限树协议。

本控件不替代 DataGrid 的远程分页、合并、行详情、分组或剪贴板业务能力。
