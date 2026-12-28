# Grid 行列定义

原生 Grid 与 DrawingGrid 使用相同的 GridLength、RowDefinition 和 ColumnDefinition。行列可以写成简写，也可以写成属性元素。

```xml
<DrawingGrid xmlns="urn:mxui:drawing" xmlns:c="using:MicroSugar.Mxui"
             RowDefinitions="Auto,32,*" ColumnSpacing="8">
  <DrawingGrid.ColumnDefinitions>
    <c:ColumnDefinition Width="120" MinWidth="80" MaxWidth="180" />
    <c:ColumnDefinition Width="2*" />
  </DrawingGrid.ColumnDefinitions>
  <DrawingButton DrawingGrid.Column="1" DrawingGrid.Row="2" Content="Cell" />
</DrawingGrid>
```

## 语法

- Auto 按内容决定尺寸；裸数字是逻辑像素，允许零；`*` 是 1*，Star 权重必须为有限正数。
- 可以设置 RowDefinition.Height/MinHeight/MaxHeight 和 ColumnDefinition.Width/MinWidth/MaxWidth。没有写尺寸的定义默认为 1*。没有任何定义时使用 Grid 的隐式轨道。
- 数字按 invariant culture 编译。不接受负像素、零或负的 Star、NaN、Infinity、溢出值和 px 单位。
- 每个轴只能声明一次，简写与属性元素不能混用。每个轴最多 4096 项。
- Min/Max 是有限非负数，零表示默认或不设上限。两者冲突时下限优先。这不是 Avalonia 的完整约束算法。

定义元素使用 `using:MicroSugar.Mxui`，或映射到该 CLR 命名空间的 XmlnsDefinition；框架的 drawing/native URI 也可以使用。`using:MicroSugar.Mxui.DrawControls` 中没有这些定义对象，不能用它声明 ColumnDefinition。

定义不是视觉子元素，不能放进 Children。

## 动态行列

在自绘 XAML 中，整个轴和单个定义都可以动态变化：

- 整轴属性支持 OneWay / OneTime 绑定，以及 StaticResource / DynamicResource / x:Static，例如 `ColumnDefinitions="{Binding Columns}"`。模型属性可以是 `IList<ColumnDefinition>`。不支持 TwoWay / OneWayToSource。
- 单个定义的尺寸和 Min/Max 支持 DataContext 的 OneWay / OneTime 绑定，以及 StaticResource / DynamicResource / x:Static。绑定不支持 Source、ElementName、RelativeSource 或双向模式。DataContext 和资源取自所属的 DrawingGrid。
- 定义不支持 x:Name。
- 每个 Grid 有自己的默认集合。Grid 借用外部集合和定义，Dispose 时不清空也不释放调用方的集合。
- 普通 `IList<T>` 可以整体替换，成员属性的变化也会更新布局，但原地增删不会通知布局。需要增删时使用 `RowDefinitionCollection` / `ColumnDefinitionCollection` 或 `ObservableCollection<T>`。
- 所有变化都要在 UI 线程上进行。

原生 Grid 的 XAML 不支持 `{Binding ...}`。用 C# 绑定时两类 Grid 都可以使用 Core 的 `TypedBinding`。也可以直接用 C# 修改 RowDefinition/ColumnDefinition，布局会更新。

## 原生 Grid 与混合页面

原生 Grid 支持同样的行列简写、属性元素以及 RowSpacing/ColumnSpacing。子对象使用 Grid.Row/Column/RowSpan/ColumnSpan。DrawingContentView 也可以作为原生 Grid 的单元格。

DrawingGrid 的单元格使用 DrawingGrid.* 附加属性，两套附加属性不能混用。原生 Grid 不接入 CSS 或自绘主题。

模板每次创建都会得到独立的 Grid 和定义集合。

## GridLength 值

自定义的 GridLength 类型 BindableProperty 可以在 XAML/CSS 中使用 Auto、像素和 Star 字面量。资源字典支持 `<c:GridLength x:Key="track">2*</c:GridLength>`。

## 限制

行列声明语法只用于内置的 Grid 和 DrawingGrid，不会自动识别第三方派生的 Grid。

## 示例

RenderSampleWindow 的布局区域用原生 Grid 保留一个原生按钮单元格，其余区域放 DrawingContentView。内部的 DrawingGrid 使用 Auto/2* 列及最小宽度。
