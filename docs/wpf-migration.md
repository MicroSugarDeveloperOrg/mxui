# 从 WPF 迁移到 mxaml

本文按主题对照 WPF 与 mxaml 的写法，成对给出代码，并说明行为不同的地方。WPF 片段沿用原项目的命名空间和资源；mxaml 示例中的 `Demo.EditorModel`、`Demo.Resources` 与业务资源键，请换成应用自己的类型或资源。

`Trigger`、`DataTrigger`、`Storyboard` 和 `Interaction.Triggers` 需要改写。先把 WPF 规则分成控件交互、业务数据、动画和事件命令，再按下表找到对应的入口。

| 要迁移的内容 | 看哪里 |
| --- | --- |
| 控件名、`Grid`、`Visibility`、对齐、裁剪、滚动、实际尺寸、`Name` | [控件和布局](#控件和布局) |
| `Binding`、`MultiBinding`、`RelativeSource`、`DataContext` | [绑定](#绑定) |
| `Trigger`、`DataTrigger`、隐式 `TextBlock` 样式 | [样式和触发器](#样式和触发器) |
| `Storyboard`、`VisualState` | [动画](#动画) |
| `ListBox`、`DataGrid`、`DisplayMemberPath`、`AlternationIndex`、`SelectedItems` | [列表和表格](#列表和表格) |
| `InvokeCommandAction`、`PreviewMouseDown`、拖放、右键菜单、`Dispatcher` | [命令、事件和拖放](#命令事件和拖放) |
| `ShowDialog`、Prism 对话框、`IsDefault`、抽屉、通知 | [窗口和对话框](#窗口和对话框) |
| SVG、`pack://`、`.resx`、本地化转换器 | [图标、资源和本地化](#图标资源和本地化) |
| GtkSharp 控件 | [GTK3 原生控件](#gtk3-原生控件) |

## 控件和布局

### 控件和属性对照

| WPF | mxaml | 改写位置 |
| --- | --- | --- |
| `Grid`、`Grid.Row`、`Grid.Column` | `DrawingGrid`、`DrawingGrid.Row`、`DrawingGrid.Column` | 行列可直接写 `RowDefinitions="Auto,*"`、`ColumnDefinitions="*,Auto"` |
| `StackPanel` | `DrawingStack` | `Orientation` 设置方向，`Spacing` 设置项间距 |
| `Border`、`Button`、`TextBox` | `DrawingBorder`、`DrawingButton`、`DrawingTextBox` | 命令仍绑定 `Command` 和 `CommandParameter` |
| `TextBox.CharacterCasing` | `TextBox.CharacterCasing`、`DrawingTextBox.CharacterCasing` | `Normal`、`Lower`、`Upper` 只作用于新提交的用户输入，密码、代码赋值和组字原文保持不变 |
| `TextBlock.TextWrapping`、`TextBlock.TextTrimming` | `DrawingTextBlock.Wrapping`、`DrawingTextBlock.Trimming` | 例如 `Wrap`、`CharacterEllipsis`，可用 `MaxLines` 限制行数 |
| `Visibility` 加 `BooleanToVisibilityConverter` | `IsVisible="{Binding IsReady}"` | `false` 对应折叠。要保留布局空间，可组合 `Opacity="0"` 与 `IsHitTestVisible="False"`，焦点策略另行处理 |
| `ListBox`、`DataGrid` | `DrawingListBox`、`DrawingDataGrid` | 保留 `ItemsSource`，列与模板按目标控件的属性重新声明 |
| `ActualWidth`、`ActualHeight` | `Bounds.Width`、`Bounds.Height` | `Bounds`（或 `LayoutRect`）是在父元素坐标中排列后的矩形，测量结果读 `DesiredSize` |
| 字符串路径绑定给 `Path.Data` | 绑定 `DrawingGeometry` | 从 ViewModel 暴露 `DrawingGeometry`，或用转换器调用 `DrawingGeometry.Parse`。字符串字面量可直接写在 mxaml 的 `Data` 里 |
| 用 `TextBlock.Text` 读取 `Inlines` 拼合后的文字 | 在 ViewModel 保留完整文案 | `DrawingTextBlock.Inlines` 只作为富文本的显示来源。逐段展示时给各 `DrawingRun` 提供数据 |

**WPF**

```xml
<Grid>
  <Grid.RowDefinitions><RowDefinition Height="Auto" /></Grid.RowDefinitions>
  <StackPanel Grid.Row="0">
    <TextBlock Text="{Binding Caption}" TextWrapping="Wrap"
               TextTrimming="CharacterEllipsis"
               Visibility="{Binding IsReady, Converter={StaticResource BoolToVisibility}}" />
  </StackPanel>
</Grid>
```

**mxaml**

```xml
<DrawingGrid xmlns="http://www.microsugar.com/mxui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:vm="using:Demo" x:DataType="vm:EditorModel" RowDefinitions="Auto">
  <DrawingStack DrawingGrid.Row="0">
    <DrawingTextBlock Text="{Binding Caption}" Wrapping="Wrap" MaxLines="2"
                      Trimming="CharacterEllipsis" IsVisible="{Binding IsReady}" />
  </DrawingStack>
</DrawingGrid>
```

### 固定尺寸元素的默认对齐

与 WPF、Avalonia 相同：`HorizontalAlignment`／`VerticalAlignment` 为默认 `Stretch` 的元素，若被 `Width`、`Height` 或 `MaxWidth`、`MaxHeight` 限制得小于布局槽，在槽内居中；若 `MinWidth`、`MinHeight` 使它大于布局槽，从起始侧开始（从右到左时为右侧）。只限制一个方向时只在该方向居中。

需要贴在起始侧时，显式写 `HorizontalAlignment="Left"`、`VerticalAlignment="Top"`。

原生控件（`View` 派生的 `Button`、`Grid`、`Stack` 等）按同一规则排布。原生视图没有从右到左的布局方向，大于布局槽时从左上开始。

### 内容超出布局槽时不自动裁剪

WPF 的元素排列尺寸小于期望尺寸时，会自动按布局槽裁剪（`UIElement.GetLayoutClip`）。Mxui 与 Avalonia 一致：超出的部分照常绘制，也照常参与命中测试；只有设置了 `ClipToBounds="True"` 才按元素自己的矩形裁剪。

依赖这种裁剪的地方要显式设置 `ClipToBounds`。常见的是窄列中的横向列表，例如标题栏中的导航项：窗口变窄后，WPF 在列边缘截断，Mxui 则会画到右侧的标签和标题栏按钮上。

```xml
<DrawingItemsControl DrawingGrid.Column="1" ItemsSource="{Binding Nav}" ClipToBounds="True">
  <DrawingItemsControl.ItemsPanel><ItemsPanelTemplate><DrawingStack Orientation="Horizontal" /></ItemsPanelTemplate></DrawingItemsControl.ItemsPanel>
</DrawingItemsControl>
```

### 一次添加很多子元素

往已经显示的页面一次添加很多子元素时，放在 `using (DrawingStyles.BeginUpdate())` 里还能更快，样式只在结束时计算一次；也可以先在页面外建好，再一次放进去。在这个范围结束之前不要读取样式的结果或测量大小。

### 滚动视口

与 WPF 一致，`DrawingScrollViewer` 横向默认 `Disabled`，纵向为 `Auto`。普通内容在禁用滚动的轴上按视口测量，在 `Auto`、`Visible`、`Hidden` 轴上按无限约束测量。`Hidden` 只隐藏滚动条。

需要横向滚动的宽表格、无折行日志或代码区请显式写 `HorizontalScrollBarVisibility="Auto"`，需要正文随视口折行时保留默认值。

让内容铺满视口，并保留最小宽度：

```xml
<DrawingScrollViewer HorizontalScrollBarVisibility="Auto">
  <DrawingBorder MinWidth="856"
      Width="{Binding ViewportWidth, RelativeSource={RelativeSource AncestorType=DrawingScrollViewer}}" />
</DrawingScrollViewer>
```

可用宽度达到 856 DIP 时内容铺满，横向可滚距离为零。更窄时内容保留 856 DIP，滚到 `ScrollableWidth` 即可看到右边。

用单向绑定读取 `ViewportWidth/Height`、`ExtentWidth/Height`、`ScrollableWidth/Height`、`HorizontalOffset` 和 `VerticalOffset`，改位置调用 `ScrollTo`。

### 元素名称

mxaml 里的 `Name` 和 `x:Name` 都会登记到名称域，生成的元素也公开该名称。

在代码中设置 `DrawingElement.Name` 后，与 WPF 一样要显式登记：

- 用元素的 `RegisterName(name, element)` 登记到最近的名称域，用 `FindName(name)` 查询。需要改名时先 `UnregisterName`，再设置新名称并登记；绑定会随名称域的变更通知重新解析。
- 纯代码树先用 `DrawingTree.SetNameScope(root, new DrawingNameScope())` 建立名称域，否则登记会抛出 `InvalidOperationException`。
- 也可以用 `DrawingNameScope.Register(name, element)` 登记，用 `DrawingTree.FindName(fromElement, name)` 查询。
- 模板实例各自持有名称域，实例上的 `FindName` 只查询最近的域。

派生控件如果已定义自己的 `Name` 成员，建议改成能体现业务含义的名称，以免隐藏框架的名称属性。

## 绑定

### Binding

单个绑定既可写作 `Text="{Binding Title}"`，也可在属性元素里写 `<Binding Path="Title"/>`。

- 页面和模板允许 `Mode="TwoWay"`，Setter 不写回源。
- 派生类可以直接绑定到基类或接口。向下转换会在运行时检查，值不兼容时报告 Conversion 验证错误，显示 FallbackValue 或恢复较低优先级的值，源恢复后清除错误。
- 单向数值加宽可直接绑定。需要反向转换、数值收窄或自定义转换时，显式提供转换器。

### 切换 DataContext

绑定路径按 `x:DataType` 编译。在一个元素上切换 `DataContext` 时，同时声明新上下文的 `x:DataType`，其后的路径用这个类型编译。命令仍属于外层模型时，通过祖先、命名元素或另一个静态源读取。[右键菜单](#右键菜单命令)的例子同时用到了这两种写法。

- `StringFormat` 可以写本地化标记，例如 `StringFormat={loc:Loc app:Marked.Count}`，切换语言时一起更新。资源里的占位符写 `{0}`。
- `Source={x:Reference 名称}` 与 `ElementName=名称` 相同。表格的列可以直接写 `ElementName`，不需要 WPF 的 `x:Reference` 写法。
- 源属性类型是 `object`（例如 `Tag`）、值是字符串时，会转换成目标的枚举、布尔或数字；其他类型仍要转换器。

### RelativeSource 和祖先查找

`FindAncestor` 和省略模式的 `RelativeSource AncestorType=…` 默认从视觉树查找，采用 WPF 的弹出层边界。显式写 `Tree=Logical` 时按逻辑树查找。

菜单的逻辑子项在未显示时仍可找到所属的菜单，独立呈现的子菜单也保留该逻辑归属。要访问菜单外的控件，使用 `PlacementTarget` 或显式的源。弹出层打开后，找不到匹配祖先的绑定发出一次 Trace 警告。

### MultiBinding

在页面、ControlTemplate、DataTemplate、Style 和 ControlTheme 的 Setter 中，使用 `MultiBinding` 汇总多个单向来源。下面的模板在预编辑文字和已提交文字都为空时显示提示。

```xml
<d:DrawingBorder.IsVisible>
  <MultiBinding Converter="{x:Static BoolConverters.And}">
    <Binding ElementName="PART_TextPresenter" Path="PreeditText"
             Converter="{x:Static StringConverters.IsNullOrEmpty}" />
    <Binding RelativeSource="{RelativeSource TemplatedParent}" Path="Text"
             Converter="{x:Static StringConverters.IsNullOrEmpty}" />
  </MultiBinding>
</d:DrawingBorder.IsVisible>
```

- 子绑定可用 DataContext、ElementName、RelativeSource 或显式 Source，Self 指目标元素。子绑定不能嵌套 MultiBinding。
- 任一来源尚无值时，不会像 WPF 那样向转换器传递 UnsetValue，而是直接采用回退值或撤回。
- 公开静态字段或属性提供的转换器可用 `x:Static` 引用。单值转换器实现 `IValueConverter`，多值转换器实现 `IMultiValueConverter`。
- 模板与样式保持各自优先级，本地值优先。

## 样式和触发器

`ControlTemplate` 可以直接写在元素的 `Template` 里，也可以放进带 `x:Key` 的资源，两种结果相同。直接写时 `TargetType` 可以省略。

### Trigger 与 MultiTrigger

| WPF 属性条件 | mxaml 选择器 |
| --- | --- |
| `IsMouseOver=True` | `:pointerover` |
| `IsPressed=True` | `:pressed` |
| `IsEnabled=False` | `:disabled` |
| `IsKeyboardFocused=True` 用于显示键盘焦点轮廓 | `:focus-visible` |
| 三态 `IsChecked` | `:checked`、`:unchecked`、`:indeterminate` |
| `IsSelected=True` | `:selected` |
| 其他可匹配属性，如 `IsLoading=True` | `^[IsLoading=true]`（类样式可写 `DrawingButton.save[IsLoading=true]`） |
| 条件同时成立 | 串接选择器，例如 `:pointerover:focus-visible` |
| 模板内 `Setter TargetName` | `/template/ #Name`，需要时加目标类型 |

`:focus-visible` 表示该显示焦点提示的输入状态。如果旧规则要求观察任意来源造成的焦点，选择 `:focus`。属性选择器读取控件自身的可匹配属性，数据上下文条件见下一节。

**WPF**

```xml
<Style TargetType="Button">
  <Style.Triggers>
    <Trigger Property="IsMouseOver" Value="True">
      <Setter Property="Background" Value="#E6F4FF" />
    </Trigger>
    <MultiTrigger>
      <MultiTrigger.Conditions>
        <Condition Property="IsMouseOver" Value="True" />
        <Condition Property="IsKeyboardFocused" Value="True" />
      </MultiTrigger.Conditions>
      <Setter Property="BorderBrush" Value="#1677FF" />
    </MultiTrigger>
  </Style.Triggers>
</Style>
```

**mxaml，Ant 主题**

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui"
              xmlns:a="using:MicroSugar.Mxui.DrawControls.Styles.Assists">
  <DrawingStack.Styles>
    <Style Selector="DrawingButton.save">
      <Setter Property="a:ControlAssist.PointerOverBackground" Value="#E6F4FF" />
      <Setter Property="a:ControlAssist.PointerOverForeground" Value="#0958D9" />
      <Setter Property="a:ControlAssist.PressedBackground" Value="#BAE0FF" />
      <Setter Property="a:ControlAssist.DisabledBackground" Value="#F5F5F5" />
    </Style>
    <Style Selector="DrawingButton.save:pointerover:focus-visible">
      <Setter Property="a:ControlAssist.PointerOverBorderBrush" Value="#1677FF" />
    </Style>
    <Style Selector="DrawingButton.save[IsLoading=true]">
      <Setter Property="Opacity" Value="0.7" />
    </Style>
  </DrawingStack.Styles>
  <DrawingButton Classes="save" Content="保存" />
</DrawingStack>
```

Ant 主题将悬停、按下和禁用时的 `Background`、`BorderBrush`、`Foreground` 从 `ControlAssist.PointerOver*`、`Pressed*`、`Disabled*` 传入模板。用这些附加属性控制状态色。`DrawingButton.Background` 用于常态填充，在悬停时会被模板状态色盖过。

**WPF，模板中的目标**

```xml
<ControlTemplate TargetType="Button">
  <Border x:Name="Chrome"><ContentPresenter /></Border>
  <ControlTemplate.Triggers>
    <Trigger Property="IsPressed" Value="True">
      <Setter TargetName="Chrome" Property="Opacity" Value="0.8" />
    </Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>
```

**mxaml，用命名部件限定规则**

```xml
<ResourceDictionary xmlns="urn:mxui:drawing-resources"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                    xmlns:d="using:MicroSugar.Mxui.DrawControls">
  <ControlTheme x:Key="CompactButtonTheme" TargetType="{x:Type d:DrawingButton}">
    <Setter Property="Template">
      <ControlTemplate>
        <d:DrawingBorder x:Name="Chrome">
          <d:DrawingContentPresenter x:Name="PART_ContentPresenter"
                                     Content="{TemplateBinding Content}" />
        </d:DrawingBorder>
      </ControlTemplate>
    </Setter>
    <Style Selector="^:pressed /template/ d|DrawingBorder#Chrome">
      <Setter Property="Opacity" Value="0.8" />
    </Style>
  </ControlTheme>
</ResourceDictionary>
```

把资源字典合并到应用或页面，再让按钮使用 `Theme="{StaticResource CompactButtonTheme}"`。`#Chrome` 只命中这套模板里指定的部件。改造现有 Ant 主题时，先核对实际的模板部件名及主题的优先级。背景类状态色优先使用上面的 `ControlAssist` 接口。

### DataTrigger 与 MultiDataTrigger

**WPF**

```xml
<Style TargetType="Ellipse">
  <Style.Triggers>
    <DataTrigger Binding="{Binding IsRunning}" Value="True">
      <Setter Property="Fill" Value="Gold" />
    </DataTrigger>
    <MultiDataTrigger>
      <MultiDataTrigger.Conditions>
        <Condition Binding="{Binding IsRunning}" Value="True" />
        <Condition Binding="{Binding IsConnected}" Value="True" />
      </MultiDataTrigger.Conditions>
      <Setter Property="Fill" Value="LimeGreen" />
    </MultiDataTrigger>
  </Style.Triggers>
</Style>
```

**mxaml，布尔值各自贡献一个类，枚举值映射一个类**

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              xmlns:vm="using:Demo" x:DataType="vm:EditorModel">
  <DrawingStack.Styles>
    <Style Selector="DrawingEllipse.lamp.running">
      <Setter Property="Fill" Value="Gold" />
    </Style>
    <Style Selector="DrawingEllipse.lamp.running.connected">
      <Setter Property="Fill" Value="LimeGreen" />
    </Style>
    <Style Selector="DrawingEllipse.lamp.state-InProcess">
      <Setter Property="Fill" Value="Gold" />
    </Style>
  </DrawingStack.Styles>
  <DrawingEllipse Classes="lamp" Width="20" Height="20"
                  Classes.running="{Binding IsRunning}"
                  Classes.connected="{Binding IsConnected}" />
  <DrawingEllipse Classes="lamp" Width="20" Height="20"
                  StyleClass.Prefix="state-" StyleClass.Value="{Binding Stage}" />
</DrawingStack>
```

- 业务状态变化用 `INotifyPropertyChanged` 通知。数据模板应声明行类型的 `x:DataType`，回收后会按新行重新求值。
- `Classes.名称` 绑定布尔值；非布尔来源要提供返回 `bool` 的转换器。
- `StyleClass.Value` 为字符串或枚举时，由 `Prefix + Value` 得到类名。布尔值 `true` 使用前缀本身，`false` 或 `null` 撤回这个类。布尔值更适合用 `Classes.名称`。
- 类名区分大小写。避开 `primary`、`text`、`link`、`error` 等 Ant 变体名，否则编译器给出警告 `MXUI2002`。

与 Avalonia `Classes` 相同，条件类直接写进控件的 `StyleClasses`，`Contains`、`Count`、枚举、选择器和诊断面板看到的是同样的内容，集合通知只在成员实际变化时发出：

- 条件变为真时加入（已有同名类则不重复），变为假时移除同名类，**包括静态声明或手工 `StyleClasses.Add` 加入的同名类**。手工类与条件类需要各自独立时，请用不同的类名。
- `StyleClasses.Remove` 可以移除条件加入的类，不写回绑定源；条件下一次由假变真时重新加入。
- `StyleClass.Value` 映射的类改名时，先移除旧类，再加入新类。

### 用转换器计算一个属性值

只计算一个属性值时，保留 `Setter` 绑定即可。例如用金额计算表格行背景。

**WPF**

```xml
<Style TargetType="DataGridRow">
  <Setter Property="Background" Value="{Binding Amount, Converter={StaticResource AmountToBrush}}" />
</Style>
```

**mxaml**

```xml
<DrawingDataGrid xmlns="http://www.microsugar.com/mxui"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 xmlns:vm="using:Demo" x:DataType="vm:EditorModel"
                 ItemsSource="{Binding Rows}">
  <DrawingDataGrid.Styles>
    <Style Selector="DrawingDataGridRow" x:DataType="vm:Invoice">
      <Setter Property="Background" Value="{Binding Amount, Converter=vm:InvoiceFormat.AmountToBrush}" />
    </Style>
  </DrawingDataGrid.Styles>
</DrawingDataGrid>
```

这里 `InvoiceFormat.AmountToBrush(double amount)` 是应用的公共静态转换方法，返回 `Brush`。编译器生成 `DrawingStyleBinding.DataContext`，按每行数据求值。表格或祖先的样式作用域覆盖生成的行。

### 全局文字样式与控件内的文字

按钮、DataGrid 表头等控件里的文字，是由控件模板生成的 `DrawingTextBlock`（或 `DrawingAccessText`）。它们的字号、字体、字重默认继承所在控件：按钮的 `FontSize` 会传给内容文字。Ant 主题的默认字号是中号、小号按钮 14，大号按钮 16。

类型选择器 `DrawingTextBlock` 匹配所有文字块，包括控件模板里的。所以一条全局的 `DrawingTextBlock { FontSize: 16 }` 也会作用到按钮内容和表头文字，按钮自身设置的 `FontSize` 因此失效。这和 WPF 中写在 `App.xaml` 的隐式 `TextBlock` 样式一致，也和 Avalonia 一致。但 WPF 中写在窗口或页面资源里的隐式 `TextBlock` 样式不会进入控件模板，**迁移这类样式时要缩小选择范围**。

| 想要的效果 | mxaml 写法 |
| --- | --- |
| 只改页面上直接写的文字，不影响控件内部 | `Selector="DrawingTextBlock:not(:template)"`，`:template` 匹配控件模板内的元素 |
| 只改指定的文字 | 给文字加样式类，例如 `Classes="body"`，选择器写 `DrawingTextBlock.body` |
| 改某个按钮的文字 | 直接设置按钮的 `FontSize`、`FontFamily`、`FontWeight` |
| 有意统一所有文字，包括控件内部 | 保留 `DrawingTextBlock` 类型选择器。此时按钮的 `FontSize` 不再影响内容文字 |

**WPF**

```xml
<Window.Resources>
  <Style TargetType="TextBlock"><Setter Property="FontSize" Value="16" /></Style>
</Window.Resources>
<StackPanel>
  <TextBlock Text="页面正文" />
  <Button Content="开始" FontSize="20" />
</StackPanel>
```

**mxaml**

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui">
  <DrawingStack.Styles>
    <Style Selector="DrawingTextBlock:not(:template)"><Setter Property="FontSize" Value="16" /></Style>
  </DrawingStack.Styles>
  <DrawingTextBlock Text="页面正文" />
  <DrawingButton Content="开始" FontSize="20" />
</DrawingStack>
```

页面正文为 16，按钮文字为 20；不设按钮 `FontSize` 时为主题默认的 14。

### Ant 按钮的高度

Ant 主题给小号、中号、大号按钮 24／32／40 DIP 的默认最小高度，自然高度包含内容和 `Padding`。触摸设备上的下限更大。需要指定尺寸时设置自己的 `Height`，应用的显式约束照常参与布局。

## 动画

WPF 状态灯常在 `DataTrigger.EnterActions` 中启动 Storyboard，退出时移除。mxaml 可以在条件样式里写 `Style.Animations`，也可以配合 mxcss 的 `@keyframes`。选择器匹配时启动动画，失配时撤回动画贡献。

属性间的平滑过渡可使用 transition，固定多步的时间线使用关键帧。简单的 `VisualState` 组可拆成伪类或业务状态类，公共设置留在基准规则。

**WPF**

```xml
<DataTrigger Binding="{Binding IsRunning}" Value="True">
  <DataTrigger.EnterActions>
    <BeginStoryboard Name="Pulse">
      <Storyboard RepeatBehavior="Forever" AutoReverse="True">
        <DoubleAnimation Storyboard.TargetProperty="Opacity"
                         From="1" To="0.35" Duration="0:0:0.8" />
      </Storyboard>
    </BeginStoryboard>
  </DataTrigger.EnterActions>
  <DataTrigger.ExitActions><RemoveStoryboard BeginStoryboardName="Pulse" /></DataTrigger.ExitActions>
</DataTrigger>
```

**mxaml**

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              xmlns:vm="using:Demo" x:DataType="vm:EditorModel">
  <DrawingStack.Styles>
    <Style Selector="DrawingEllipse.lamp.running">
      <Style.Animations>
        <Animation Duration="0:0:0.8" IterationCount="Forever" PlaybackDirection="Alternate">
          <KeyFrame Cue="0%"><Setter Property="Opacity" Value="1" /></KeyFrame>
          <KeyFrame Cue="100%"><Setter Property="Opacity" Value="0.35" /></KeyFrame>
        </Animation>
      </Style.Animations>
    </Style>
  </DrawingStack.Styles>
  <DrawingEllipse Classes="lamp" Classes.running="{Binding IsRunning}"
                  Width="20" Height="20" Fill="Gold" />
</DrawingStack>
```

**WPF，以视觉状态设置变换**

```xml
<VisualState x:Name="Running">
  <Storyboard RepeatBehavior="Forever" AutoReverse="True">
    <DoubleAnimation Storyboard.TargetName="Ring" Duration="0:0:0.8"
                     Storyboard.TargetProperty="(UIElement.RenderTransform).(ScaleTransform.ScaleX)"
                     From="1" To="1.2" />
    <DoubleAnimation Storyboard.TargetName="Ring" Duration="0:0:0.8"
                     Storyboard.TargetProperty="(UIElement.RenderTransform).(ScaleTransform.ScaleY)"
                     From="1" To="1.2" />
  </Storyboard>
</VisualState>
```

**mxcss，沿用 [DataTrigger](#datatrigger-与-multidatatrigger) 一节的 `StyleClass.Value` 状态**

```css
@keyframes lamp-pulse {
  from { transform: scale(1); }
  to { transform: scale(1.2); }
}

DrawingEllipse.lamp.state-InProcess {
  transform-origin: center;
  animation: lamp-pulse 0.8s ease-in-out infinite alternate;
}
```

在应用或页面样式作用域挂入这份 mxcss。默认变换原点是左上角，环从中心缩放时显式写 `transform-origin: center`。元素上的本地 `Opacity`、`RenderTransform` 可能遮住相应样式或动画贡献，排查时同时检查本地赋值和绑定。把备用外观设在基础样式中，失配后就可回到基础值。

## 列表和表格

### 列表项高度与留白

WPF 虚拟化列表中固定高度的条目，在 `DrawingListBox` 上用 `ItemExtent` 设置，例如 `<DrawingListBox ItemExtent="48" … />`。默认虚拟化面板使用固定行高，`ItemExtent` 默认 32 DIP。数据模板根上的 `Height` 只影响该根的内容布局，列表的行位置和滚动范围仍按 `ItemExtent` 计算。

需要随内容变化的行高时，在默认纵向虚拟化列表上设置 `<DrawingListBox AutoEstimateItemExtent="True" ItemExtent="32" … />`。未实现的行先按 `ItemExtent` 估算，进入视口后按模板实际高度更新位置和滚动范围，容器仍按需创建。希望滚动范围从初始布局起保持固定时，继续使用默认的固定行高。普通面板按自身规则排版，横向列表按宽度估计，虚拟化 WrapPanel 使用单元格尺寸。自定义 Presenter 可从呈现上下文的 `Scope` 读取该选项，并决定是否支持。

使用 Ant Design 时，两种设置分别控制外框与项内留白：

- 列表外框是列表的 `BorderThickness`，默认 1 DIP，设为 0 可去掉。
- 行的内边距是 `DrawingListBoxItem.Padding`，默认水平每侧 12 DIP、垂直每侧 5 DIP。在局部样式中设为 0，或用该列表的 `ItemContainerTheme` 覆盖容器主题。

### DisplayMemberPath

WPF 的 `DisplayMemberPath="Child.Caption"` 和 Avalonia 的 `DisplayMemberBinding="{Binding Child.Caption}"` 都可以使用，编译为只读的项路径。以下示例假定 `Catalog.Entries` 为 `Entry[]`，每个 `Entry` 都有 `Child.Caption`。

```xml
<DrawingListBox xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:vm="using:Example" x:DataType="vm:Catalog"
                ItemsSource="{Binding Entries}"
                DisplayMemberPath="Child.Caption" AlternationCount="3"/>
```

若无法从源路径唯一推断项类型，在列表上声明 `x:ItemType="vm:Entry"`。成员不存在或同时设置两种拼写时编译器报错。空的 `DisplayMemberPath` 保留默认显示。

有显示绑定时不能再指定 `ItemTemplate`，编译器能识别的冲突直接报告，运行时动态设置也会拒绝冲突。需要自定义布局时只用模板，在模板上声明项的 `x:DataType`。

C# 中通过静态 getter 描述同一条路径，普通对象初始化器和 C# Markup 都可用。运行时不用反射解析字符串。

```csharp
var display = DrawingStyleBinding.DataContext(null,
    new DrawingBindingPathSegment(typeof(Entry), static o => ((Entry)o).Child, nameof(Entry.Child)),
    new DrawingBindingPathSegment(typeof(Entry), static o => ((Entry)o).Caption, nameof(Entry.Caption)));
var list = new DrawingListBox { DisplayMemberBinding = display, AlternationCount = 3 };
var fluent = new DrawingListBox()
    .Set(DrawingListBox.DisplayMemberBindingProperty, display)
    .Set(DrawingListBox.AlternationCountProperty, 3);
```

`DrawingItemsControl`、`DrawingListBox`、`DrawingTreeView` 和列表派生的 `DrawingComboBox`、`DrawingAutoCompleteBox` 保留原始项身份。项实现 `INotifyPropertyChanged` 后，显示文本随中间对象替换和叶属性变化更新。编辑和建议筛选先用搜索文本和 `TextSelector`，再取显示绑定。显式树节点仍可自带标题模板。

### 交替行样式

`AlternationCount` 默认 0，关闭交替。启用时，容器的只读附加属性 `DrawingItemsControl.AlternationIndex` 从 0 开始，按数据索引对周期取余。滚动复用时按新位置计算，树中每组兄弟从 0 重新计数。

- 主题中用 `<Style Selector="^[DrawingItemsControl.AlternationIndex=1]">` 匹配第二种外观。
- 代码用 `DrawingItemsControl.GetAlternationIndex(container)` 读取。
- 位置选择器 `:nth-child()` 从 1 计数，虚拟化项宿主按完整序列定位，未知总数时不匹配倒数位置。

普通 `DrawingItemsControl` 把交替序号放在外层生成的 `DrawingItemContainer` 上。以下样式把第二、四等偶数行的模板根设成浅色。相同选择器也可以写在 mxcss 中。

```xml
<DrawingItemsControl ItemsSource="{Binding Rows}" AlternationCount="2">
  <DrawingItemsControl.Styles>
    <Style Selector="DrawingItemContainer[DrawingItemsControl.AlternationIndex=1] DrawingBorder.row">
      <Setter Property="Background" Value="#FAFBFC"/>
    </Style>
  </DrawingItemsControl.Styles>
  <DrawingItemsControl.ItemTemplate>
    <DataTemplate x:DataType="app:Row">
      <DrawingBorder Classes="row"><DrawingTextBlock Text="{Binding Caption}"/></DrawingBorder>
    </DataTemplate>
  </DrawingItemsControl.ItemTemplate>
</DrawingItemsControl>
```

也可以去掉上面的样式，在模板根使用以下单向绑定。将 `app` 映射到应用命名空间，在公开静态类 `RowColors` 中提供 `public static Brush? Alternate(int index)`，按序号返回背景画刷。附加属性路径要带括号。

```xml
<DrawingBorder Background="{Binding (DrawingItemsControl.AlternationIndex), RelativeSource={RelativeSource AncestorType=DrawingItemContainer}, Converter=app:RowColors.Alternate}">
  <DrawingTextBlock Text="{Binding Caption}"/>
</DrawingBorder>
```

### 多选集合 SelectedItems

`DrawingListBox.SelectedItems`（`DrawingDataGrid` 同样适用）与 WPF `ListBox.SelectedItems` 一样是可写集合：`Add`、`Remove`、`Clear`、索引赋值直接改变选择，每次写入只发一次 `SelectionChanged`，`SelectedIndex`、`SelectedItem` 随之同步。集合在控件生命周期内是同一实例，可直接绑定（例如 `ItemsSource="{Binding SelectedItems, ElementName=List}"`），选择变化时发出集合通知。

与 WPF 的差别：

- 集合按**项的顺序**排列，不按选择先后；`SelectedItem` 为顺序最前的选中项。
- 加入列表中没有的项会被忽略；同一对象出现多次时，`Add` 选中第一个尚未选中的位置，`Remove` 取消第一个已选中的位置。
- 单选模式下加入第二项抛 `InvalidOperationException`（WPF 相同），请改设 `SelectedItem`。

### DataGrid 的布局和筛选

**WPF**

```xml
<Grid>
  <Grid.RowDefinitions><RowDefinition /><RowDefinition Height="Auto" /></Grid.RowDefinitions>
  <DataGrid Grid.Row="0" ItemsSource="{Binding Rows}" />
  <StackPanel Grid.Row="1" Orientation="Horizontal">
    <Button Content="确定" IsDefault="True" Command="{Binding ConfirmCommand}" />
    <Button Content="取消" IsCancel="True" Command="{Binding CancelCommand}" />
  </StackPanel>
</Grid>
```

**mxaml**

```xml
<DrawingGrid xmlns="http://www.microsugar.com/mxui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:vm="using:Demo" x:DataType="vm:EditorModel" RowDefinitions="*,Auto">
  <DrawingDataGrid DrawingGrid.Row="0" Height="Auto" ItemsSource="{Binding Rows}" />
  <DrawingStack DrawingGrid.Row="1" Orientation="Horizontal">
    <DrawingButton Content="确定" IsDefault="True" Command="{Binding ConfirmCommand}" />
    <DrawingButton Content="取消" IsCancel="True" Command="{Binding CancelCommand}" />
  </DrawingStack>
</DrawingGrid>
```

- 父网格需提供有界的星号行，表格才能铺满剩余空间并在自己的视口内滚动。`Height="Auto"` 用来覆盖主题或样式设置的固定高度。
- 自动列宽兼顾表头与已测单元格，Auto 列宽和自动表头高度按文字实际显示的字体计算，表头不会被截断。固定宽度表头的折行由标题模板表达。
- 用户筛选默认关闭。需要时设 `CanUserFilterColumns="True"`，单列可再设 `CanUserFilter="False"`。
- `IsDefault`、`IsCancel` 见[默认按钮和取消按钮](#默认按钮和取消按钮)。

### 自动补全

`DrawingAutoCompleteBox` 对应 Avalonia `AutoCompleteBox`。只有键盘输入会打开建议列表；代码或绑定设置 `Text` 只更新查询，列表已打开时随之刷新，未打开时不自行弹出（可编辑 `DrawingComboBox` 相同）。需要显示建议时，设 `IsDropDownOpen="True"`，列表按当前 `Text` 筛选。

| Avalonia | Mxui |
|---|---|
| `FilterMode` | `FilterMode`，与 `TextSearchMode` 是同一属性 |
| `MinimumPrefixLength`（默认 1） | 相同 |
| `ItemFilter`、`TextFilter`、`AsyncPopulator`、`ItemSelector`、`IsTextCompletionEnabled` | 相同 |
| 无 | `ShowDropDownButton`（默认 `False`）：尾部箭头列出本地 `ItemsSource` 的全部项，不受前缀长度和筛选限制，不改 `Text`、文字选区与 `SelectedItem`；再按一次关闭，下一次输入恢复筛选 |
| 无 | `MaxSuggestionCount`（默认不限，须为正数）：本地匹配、异步结果和箭头列出的全部项都只取前 N 条，保持来源顺序 |

```xml
<DrawingAutoCompleteBox ItemsSource="{Binding Cities}" ShowDropDownButton="True" MaxSuggestionCount="20" FilterMode="Contains" />
```

## 命令、事件和拖放

### 命令是否可用

继续通过 `ICommand.CanExecute` 管理业务可用性，可执行条件变化后发送 `CanExecuteChanged`。按钮的 `IsEnabled` 只表示显式的启用设置；最终是否可用读取 `IsEffectivelyEnabled`，它涵盖命令和祖先。

`ApplicationCommands.Cut` 这类路由命令可以直接写在 `DrawingMenuItem`、`DrawingButton` 和原生 `Button` 的 `Command` 上，目标的规则与 WPF 相同：右键菜单作用于打开菜单前有焦点的元素，菜单栏和工具栏作用于最近有焦点的元素，普通按钮从自己向外找 `CommandBindings`。`ApplicationCommands` 里的命令不用写 `Header`，文字随语言切换；快捷键不会自动显示。

```xml
<DrawingContextMenu>
  <DrawingMenuItem Command="{x:Static ApplicationCommands.Cut}" />
  <DrawingMenuItem Command="{x:Static ApplicationCommands.Copy}" />
</DrawingContextMenu>
```

用 Ant 主题时，`DrawingTextBox` 默认就有剪切、复制、粘贴、全选的右键菜单，可选择文字的 `DrawingTextBlock` 有复制和全选。设 `ContextMenu` 换成自己的，设 `ContextMenu="{x:Null}"` 关掉。

### 事件触发命令

**WPF，Microsoft.Xaml.Behaviors**

```xml
<TextBox x:Name="UserName">
  <i:Interaction.Triggers>
    <i:EventTrigger EventName="TextChanged">
      <i:InvokeCommandAction Command="{Binding RefreshCommand}"
                             CommandParameter="{Binding Text, ElementName=UserName}" />
    </i:EventTrigger>
  </i:Interaction.Triggers>
</TextBox>
```

**mxaml，`Mxui.Interactivity` 包**

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              xmlns:i="using:MicroSugar.Mxui.Interactivity"
              xmlns:vm="using:Demo" x:DataType="vm:EditorModel"
              i:EventCommands.Loaded="{Binding LoadedCommand}">
  <DrawingTextBox x:Name="UserName" i:EventCommands.TextChanged="{Binding RefreshCommand}"
                  i:EventCommands.Parameter="{Binding Text, ElementName=UserName}" />
</DrawingStack>
```

同一元素的事件命令共用该元素的 `Parameter`。需要不同参数、多个动作或自定义行为时，使用 C# 的完整模型。

```csharp
using MicroSugar.Mxui.Interactivity;

Interaction.GetTriggers(view).Add(new EventTrigger("Loaded")
{
    Actions = { new InvokeCommandAction { Command = model.LoadedCommand } }
});
```

WPF 的 `MouseBinding` 对应 `PointerBinding`，与 `KeyBinding` 写在一起，手势写成 `LeftClick`、`LeftDoubleClick`、`Primary+LeftClick`、`Wheel` 等。原生视图不支持。

```xml
<DrawingBorder.InputBindings>
  <PointerBinding Gesture="LeftClick" Command="{Binding OpenCommand}" />
</DrawingBorder.InputBindings>
```

### Preview 隧道事件

指针的按下、移动、释放、滚轮、取消，键盘的按下、抬起，以及文字输入，都先从根隧道到目标，再冒泡回根，与 Avalonia 相同。没有单独的 Preview 事件，改用同一事件的 `Tunnel` 阶段。

| WPF | Mxui 写法 |
|---|---|
| `PreviewMouseDown`、`PreviewMouseLeftButtonDown`、`PreviewMouseRightButtonDown` | `PointerPressed` 的 `Tunnel` 阶段；需要区分按键时判断 `e.Pointer.Button` |
| `PreviewMouseMove`、`PreviewMouseUp` | `PointerMoved`、`PointerReleased` 的 `Tunnel` 阶段 |
| `PreviewKeyDown`、`PreviewKeyUp` | `KeyDown`、`KeyUp` 的 `Tunnel` 阶段 |

**WPF**

```xml
<ListBox.ItemContainerStyle>
  <Style TargetType="ListBoxItem">
    <EventSetter Event="PreviewMouseDown" Handler="OnItemPreviewMouseDown" />
  </Style>
</ListBox.ItemContainerStyle>
```

**Mxui**

```csharp
using MicroSugar.Mxui.DrawControls;

// 挂在列表上一次，由事件源找出被按下的条目（WPF 的 EventSetter 挂在每个条目上）。
IDisposable subscription = DrawingTree.AddHandler(TestList, DrawingInputRoutedEvents.PointerPressed,
    (_, e) => SelectBlockOf(e.OriginalSource), DrawingRoutingStrategy.Tunnel, handledEventsToo: true);
```

- **时机**：隧道阶段在目标元素之前执行，也在场景的默认处理之前执行，包括弹层关闭、数据拖动、指针捕获和按钮激活。所以在这里可以先选中条目、再让按钮照常响应。
- **`e.Handled = true`**：目标元素和之后的阶段都不再收到这个事件。
- **`handledEventsToo: true`**：别处已经把事件标记为已处理时，这个处理程序仍然收到。
- **位置**：`e.GetPosition(element)` 返回相对于该元素的位置。
  - 只接受这次事件路径上的元素，也就是从事件源到根的某一个，传其他元素会抛 `ArgumentException`。
  - 指针没有坐标时返回 `null`。
- **取消订阅**：`AddHandler` 返回的 `IDisposable` 用于取消订阅。

捕获指针后在另一处放开，仍处理 `PointerReleased`；捕获被中断时走 `PointerCancelled`。

控件的默认按键和拖动可以改键、接管或禁用，见[常规控件的默认手势和命令](control-gestures.md)。

### 列表项拖动

**WPF，GongSolutions**

```xml
<ListBox ItemsSource="{Binding Steps}" dd:DragDrop.IsDragSource="True"
         dd:DragDrop.IsDropTarget="True" dd:DragDrop.DropHandler="{Binding}" />
```

**mxaml，`Mxui.Interactivity` 包**

```xml
<DrawingListBox xmlns="http://www.microsugar.com/mxui"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                xmlns:dd="using:MicroSugar.Mxui.Interactivity.Dragging"
                xmlns:vm="using:Demo" x:DataType="vm:EditorModel"
                ItemsSource="{Binding Steps}"
                dd:ItemDragDrop.IsDragSource="True"
                dd:ItemDragDrop.IsDropTarget="True"
                dd:ItemDragDrop.UseDefaultDragAdorner="True"
                dd:ItemDragDrop.DropHandler="{Binding StepDrop}" />
```

该组件用于列表中的单项拖动和同窗口投放。在触摸设备上长按进入拖动，直接滑动用于滚动。移动或重排由业务模型实现，`DragOver` 拒绝时保留 `Effects=None`。

如果 `x:DataType` 声明的模型实现了拖动接口 `IDropTarget`，可直接写 `dd:ItemDragDrop.DropHandler="{Binding}"`。模型与目标类型不兼容时，请提供转换器。若项目同时引用 `MicroSugar.Mxui.Input`，给拖动库的 `IDropTarget` 加别名。

拖放的来源和目标不一定是列表。`IDropInfo.VisualTarget` 和 `IDragInfo.VisualSource` 返回 `DrawingElement`，需要列表语义时分支处理，其他容器按应用规则接收或拒绝，不要强制转换：

```csharp
if (dropInfo.VisualTarget is DrawingListBox target)
    HandleListDrop(target);
if (dragInfo.VisualSource is DrawingListBox source)
    BeginListDrag(source);
```

自己实现这两个接口时，属性类型也要声明为 `DrawingElement`；声明成 `DrawingListBox` 会报 CS0738。

### 右键菜单命令

在触发控件的 `ContextMenu` 属性中使用 `DrawingContextMenu`。该属性在菜单关闭时也提供默认 `PlacementTarget`。菜单项可从自己的菜单访问触发控件，`PlacementTarget`、触发控件的 `DataContext` 与 `Tag` 变化均会更新绑定。把同一个菜单实例移到下一控件前，先解除前一个控件的 `ContextMenu` 引用。

| WPF | mxaml |
|---|---|
| `{Binding PlacementTarget.DataContext.CopyCommand, RelativeSource={RelativeSource AncestorType=ContextMenu}}` | `{Binding PlacementTarget.DataContext.CopyCommand, RelativeSource={RelativeSource AncestorType=DrawingContextMenu}}` |
| `{Binding PlacementTarget.Tag.LoadImageCommand, RelativeSource={RelativeSource AncestorType=ContextMenu}}` | `{Binding PlacementTarget.Tag.LoadImageCommand, RelativeSource={RelativeSource AncestorType=DrawingContextMenu}}` |
| 菜单 `DataContext="{Binding PlacementTarget.Tag, RelativeSource={RelativeSource Self}}"`，菜单项 `Command="{Binding DeleteCommand}"` | 使用同样的两个表达式，元素类型改用 `DrawingContextMenu` 与 `DrawingMenuItem` |

使用 `x:DataType` 给 mxaml 编译器指定业务类型。编译器从触发控件的作用域解析 `PlacementTarget.DataContext` 的后续属性，从菜单的作用域解析 `PlacementTarget.Tag` 的后续属性。若 `Tag` 持有不同类型，在菜单上声明对应的 `x:DataType`。命令参数也可使用同类路径。

```xml
<DrawingButton Content="{Binding Name}" Tag="{Binding Actions}"
               x:DataType="vm:Step">
  <DrawingButton.ContextMenu>
    <DrawingContextMenu x:DataType="vm:StepActions"
        DataContext="{Binding PlacementTarget.Tag, RelativeSource={RelativeSource Self}}">
      <DrawingMenuItem Header="Copy"
          Command="{Binding PlacementTarget.DataContext.CopyCommand, RelativeSource={RelativeSource AncestorType=DrawingContextMenu}}"
          CommandParameter="{Binding PlacementTarget.DataContext.Name, RelativeSource={RelativeSource AncestorType=DrawingContextMenu}}" />
      <DrawingMenuItem Header="Delete" Command="{Binding DeleteCommand}"
                       CommandParameter="{Binding StepName}" />
    </DrawingContextMenu>
  </DrawingButton.ContextMenu>
</DrawingButton>
```

### UI 调度

后台线程可以通过 `INotifyPropertyChanged` 通知单个属性变化。自绘绑定在界面线程读取最新值，连续通知不保证逐个显示中间值。界面线程发出的通知仍同步处理。绑定集合的增删、移动和重置不支持跨线程操作，请在界面线程修改 `ObservableCollection<T>`。

跨线程调用并等待完成用 `await dispatcher.InvokeAsync(...)`。在 UI 线程上 `Invoke` 和 `InvokeAsync` 可能立即内联执行，不能代替 WPF 的 `Dispatcher.BeginInvoke`。如果必须推迟到当前回调之后，在 UI 线程获取平台的 `SynchronizationContext.Current`，用其 `Post` 排队。

## 窗口和对话框

| WPF | Mxui |
|---|---|
| `ShutdownMode.OnLastWindowClose`（WPF 默认） | `AppExitMode.OnLastWindowClosed` |
| `ShutdownMode.OnMainWindowClose` | `AppExitMode.OnMainWindowClosed`（Mxui 默认） |
| `ShutdownMode.OnExplicitShutdown` | `AppExitMode.Never` |
| `Application.Shutdown()` | `MxuiApplication.Shutdown()`，退出码可提前设置 `Environment.ExitCode` |

需要允许窗口取消退出时，在界面线程调用 `TryShutdown()`。自建前台线程通常会延迟 .NET 退出，后台线程和线程池不会。可设置 `IsBackground = true`，或在 `OnStopping` 通知线程停止并等待。macOS 原生退出可能不会等待前台线程，详见[主动退出](window-management.md#主动退出)。

### 选择对话框的写法

| 需要 | 写法 |
| --- | --- |
| 等待对话框结果，所有平台都能用 | `Mxui.Composition` 的 `await dialogService.ShowDialogAsync(...)` |
| 把自己的窗口作为对话框打开 | `await window.ShowDialogAsync(owner)`，用 `Close(result)` 设置结果。只有一个窗口的平台抛出 `NotSupportedException` |
| 必须保留同步写法 | `dialogService.ShowDialogBlocking(...)`，关闭回调先于方法返回。iOS、Android 和 Wasm 抛出 `NotSupportedException` |
| WinForms 原生模态窗口 | `MicroSugar.Mxui.WinForms.WindowExtensions.ShowDialog`，调用 `Form.ShowDialog`，返回 `bool?`。关闭后才返回，期间消息循环继续运行 |

### Prism 对话框

[mxui-compositions](https://github.com/MicroSugarDeveloperOrg/mxui-compositions) 提供与 Prism 同形的对话框、区域导航和模块，对话框在命名空间 `MicroSugar.Mxui.Composition.Services.Dialogs`。

默认的对话框是当前窗口内的覆盖层，`ShowDialog` 会立即返回，此时对话框可能仍打开。依赖“`ShowDialog` 返回时回调已执行”的 WPF 代码，改为在异步命令中等待关闭：

**WPF**

```csharp
var accepted = false;
dialogService.ShowDialog("Confirm", new DialogParameters(),
    result => accepted = result.Result == ButtonResult.OK);
if (accepted) ApplyChanges();
```

**Mxui**

```csharp
var result = await dialogService.ShowDialogAsync("Confirm", new DialogParameters());
if (result.Result == ButtonResult.OK) ApplyChanges();
```

**不要在 UI 线程上使用 `.Wait()`、`.Result` 或 `GetAwaiter().GetResult()`**，它们会阻塞处理对话框所需的调度。

窗口名用 `DialogWindowNames.Native` 时，对话框是独立的原生窗口。在桌面平台上，`ShowDialog` 等它关闭后才返回，与 WPF 和 Prism 相同，不需要注册平台包。iOS、Android 和 Wasm 只有一个窗口，回退到覆盖层。

关闭和离开前的确认：

- 实现 `IDialogAwareAsync.CanCloseDialogAsync`，返回 `true` 后才关闭对话框。
- 实现 `IConfirmNavigationRequest.ConfirmNavigationRequest`，回调传 `false` 时保留当前页面。

### 默认按钮和取消按钮

`IsDefault` 和 `IsCancel` 分别在 Enter 或 Escape 未被当前控件及弹层处理时触发按钮命令，写法见 [DataGrid 的布局和筛选](#datagrid-的布局和筛选)中的例子。对话框的结果与关闭规则由该命令或对话框服务处理。

### 抽屉拖拽调宽

Ursa `Drawer` 的 `CanResize` 对应 `DrawingDrawer.CanResize`（默认关闭，关闭时外观不变）。拖动抽屉内侧边沿改变 `Extent`，范围由 `MinExtent`、`MaxExtent` 和视口共同限定；`Extent` 默认双向绑定，拖动结果写回数据源。拖动中按 Esc 恢复原尺寸；手柄可聚焦，方向键按 `ResizeKeyboardIncrement`（默认 10）调整，辅助技术把它当作滑块。

```xml
<DrawingDrawer Title="详情" CanResize="True" MinExtent="280" MaxExtent="720" Extent="{Binding PanelWidth}" />
```

### 通知的堆叠

用 Ant Design 主题时，`DrawingNotification` 默认启用堆叠，同组超过三条时折叠。希望相同位置每条都展开时，为该组设 `IsStackingEnabled="False"`。没有主题时默认值为 `False`。

## 图标、资源和本地化

### SVG 和资源名

| WPF | mxaml |
| --- | --- |
| `SvgViewbox Source="pack://application:,,,/Demo;component/Assets/Icons/edit.svg"` | `<svg:DrawingSvg Source="resource://Demo/Demo.Assets.Icons.edit.svg" />` |

```xml
<svg:DrawingSvg xmlns:svg="using:MicroSugar.Mxui.Svg"
                Width="24" Height="24"
                Source="resource://Demo/Demo.Assets.Icons.edit.svg" />
```

引用 `Mxui.DrawingSvg`。例中 `Demo` 为程序集名，`Demo.Assets.Icons.edit.svg` 为 `EmbeddedResource` 清单名，两者都按实际构建结果填写。可用 `LogicalName` 固定清单名。资源若通过资源读取器按资产名访问，使用 `assets/icons/edit.svg` 这类相对名称。

**以文化名称结尾的文件名会被 MSBuild 当作卫星程序集的资源。** 普通嵌入 XML 资源可用 `Strings-en.xml` 这样的名字，或显式设 `WithCulture=false` 和匹配的 `LogicalName`。.resx 本地化表使用标准的 `Strings.resx` 与 `Strings.zh-CN.resx` 卫星机制。

### 本地化与复合格式

| WPF | mxaml |
| --- | --- |
| `<Button Content="{loc:Tr Save}" />` | `<DrawingButton Content="{loc:Loc strings:Save}" />` |

```xml
<DrawingStack xmlns="http://www.microsugar.com/mxui"
              xmlns:loc="using:MicroSugar.Mxui.Localization.Markups">
  <DrawingButton Content="{loc:Loc strings:Save}" />
</DrawingStack>
```

引用 `Mxui.Localization` 和 `Mxui.Localization.Markups`。把注册放入共享应用的 `OnConfigureApplication`：

```csharp
builder.UseLocalization(options =>
{
    options.Catalogs.Add(new("strings", CultureInfo.InvariantCulture,
        new ResxCatalogProvider("strings",
            new ResourceManager("Demo.Resources.Strings", typeof(EditorModel).Assembly)))
    {
        MessageSyntax = LocalizationMessageSyntax.Composite
    });
});

var summary = localization.Get(new LocalizationKey("strings", "Summary"),
    new Dictionary<string, object?> { ["0"] = 1200, ["1"] = new DateTime(2026, 12, 5) });
```

- `MessageSyntax` 为 `Composite` 时，`{0:#,0}`、`{1:yyyy-MM-dd}`、对齐和转义规则按 .NET 复合格式处理。参数键写 `"0"`、`"1"`，格式文化取当前快照的 `FormattingCulture`。
- `localization` 取自应用的 `GetLocalization()`，其 `Get` 返回该次格式化的快照值。需要界面随语言切换更新时使用 `Loc` 或 `LocalizationBinding`。
- 目录中的非法消息逐键回退到默认文化的同一个键，默认文化也非法时显示原文。可设置 `ReportInvalidMessage` 获得目录、语言和键。

完整用法见[应用服务的本地化章节](application-services.md)。

### 本地化绑定的值

引用 `Mxui.Localization.Drawing`，用 `LocalizedValueConverter` 把绑定的值当作键来翻译。默认按原值的字符串精确查找，区分大小写并保留空格。

业务值不能直接作键时，有三种办法：

- 在视图模型公开规范的状态码，例如 `StatusKey` 把 “In Progress” 映射到 “InProgress”，并在状态改变时通知该属性，然后绑定它。
- 重写 `LocalizedValueConverter.GetKey(object? value, object? parameter)`。需要沿用选择器时调用 `base.GetKey`。
- 在资源里配置 `KeySelector`，它是实现 `MicroSugar.Mxui.Data.IValueConverter` 的公开无参转换器：

```xml
<ResourceDictionary xmlns="urn:mxui:drawing-resources"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:l="using:MicroSugar.Mxui.Localization" xmlns:app="using:Demo">
  <l:LocalizedValueConverter x:Key="statusText">
    <l:LocalizedValueConverter.KeySelector>
      <app:StatusKeyConverter />
    </l:LocalizedValueConverter.KeySelector>
  </l:LocalizedValueConverter>
</ResourceDictionary>
```

使用 `Text="{Binding Status, Converter={StaticResource statusText}, ConverterParameter=app:Status}"`。选择器接收原值和相同参数，返回字符串后缀 `InProgress`，完整键为 `app:Status.InProgress`。返回空后缀会直接显示原值。

缺译时保留原显示值，每个转换器实例对同一目录、键和界面语言的组合只输出一次 Trace 警告，切换语言仍重新查询。只用于单向显示。

## GTK3 原生控件

GTK3 的强类型平台视图与非泛型 `IPlatformView.View` 返回 `MicroSugar.Mxui.GTK.Native` 下的框架自有对象，不是 GtkSharp 类型。GTK4 使用 Gir.Core。

从 GtkSharp 迁移扩展代码：

- 使用 `using N = MicroSugar.Mxui.GTK.Native;`，把 `Gtk.Widget` 改写为 `N.Gtk.Widget`，Gdk、Cairo、WebKit 同样加前缀。窗口转为 `N.Gtk.Window`，通过 `Handle` 与同一原生窗口交互。
- 自定义 Handler 在基类、Mapper、CreatePlatformElement、ConnectHandler 和 DisconnectHandler 中使用一致的闭合泛型。例如自定义窗口的视图参数为 `PlatformView<N.Gtk.Window>`，解绑时用传入的旧视图。
- GTK3 的 `MediaViewHandler` 使用 `PlatformView<N.Gtk.Box>`，`WebViewHandler` 使用 `PlatformView<N.WebKit.WebView>`。
- 进程先探测 WebKit2GTK 4.1，再探测 4.0，所有 JavaScriptCore 调用使用同一版本。框架 WebView 的 `EvaluateScriptAsync` 返回 JSON 文本，脚本出错时返回 `null`。
- `IGtkCairoFeature.Context` 的类型是 `N.Cairo.Context`，其 `Handle` 只在当前 Render 回调内有效，**不可缓存或释放**。

### 接入 GtkSharp 创建的控件

在已初始化的 GTK3 UI 线程，从工厂返回借用包装。应用保留自己的原引用。

```csharp
var lease = N.Gtk.Widget.FromHandle(widget.Handle, N.NativeOwnership.Borrowed);
```

- 已有的 WebKit 视图用 `N.WebKit.WebView.FromHandle(handle, N.NativeOwnership.Borrowed)`。
- 只传有效的、同一 GTK3 运行时的 GtkWidget 指针。
- `Borrowed` 会增加一个引用。在卸载钩子中释放借用的包装，不能在工厂返回前释放。
- 交出一个自有原生引用时用 `Transfer`，成功后调用者不再释放该引用。**不得对 GtkSharp 仍负责释放的引用使用 `Transfer`。**
- 浮动引用只能通过 `Transfer` 接入并下沉。`Borrowed` 会抛出 `ArgumentException`，并保留调用方的浮动标记。
- 包装必须在 GTK UI 线程 Dispose，重复释放是安全的。
