# 默认样式与混合 XAML 页面

`DrawControls` 中的自绘控件本身没有外观。可选工程 `DrawControls.Styles` 提供一套 Ant Design 风格的默认外观。本文说明怎样安装它，以及怎样在一个页面中混用原生控件和自绘控件。

## 安装默认样式

`AntDesignStyles.Attach(root)` 为指定的自绘子树安装 Light/Dark 资源、按钮、输入框等控件的隐式 ControlTheme，以及基础文字规则。它返回一个可撤销的租约。应用可以用根或局部资源覆盖 `antd.*` 令牌。用 `DrawingThemeSession` 切换系统或局部主题时不重建控件。原生控件不接受自绘样式。

默认值、状态规则与模板按控件写在 `DrawingButton.mxaml`、`DrawingTextBox.mxaml` 等文件中，Light/Dark Brush 令牌在 `AntDesignResources.mxaml`，都编译为静态工厂。

样式参考 Ant Design 的令牌，例如 `colorPrimary = #1677ff`、深色主色 `#1668dc`、基础字号 14、基础控件高度 32、圆角 6。它不是 Ant Design Web 组件 CSS 的逐像素移植。参考：[主题令牌](https://ant.design/docs/react/customize-theme/)、[按钮令牌](https://ant.design/components/button/)、[深色模式](https://ant.design/docs/spec/dark/)。

## 没有模板就不显示

`DrawingButton`、`DrawingTextBox` 等控件继承 `DrawingTemplatedControl`，由 `ApplyTemplate()` 生成或替换视觉树。没有模板时，即使设置了 `Background` / `Foreground` 也不会绘制。页面主题、局部模板或 `DrawControls.Styles` 必须提供视觉树。

- 模板中的 Presenter 只负责绘制，不接管命中、焦点、点击或文字输入。
- 模板根通过 `TemplateBinding` 跟随控件的 Brush、边框和圆角。
- 切换明暗令牌不重建视觉树，换用不同模板才重建。
- 本地 `Template` 可以覆盖隐式主题的模板，清除后恢复。

完整的换肤规则见[换肤与模板生命周期](drawing-controltheme-template-lifecycle.md)。

## 内容与对齐

`DrawingButton` 继承 `DrawingContentControl`。`Content` 的类型是 `object?`，可以是字符串、自绘元素或数据对象。数据对象使用 `ContentTemplate : IDrawingDataTemplate`，可以引用构建期发现的静态工厂资源，不需要准备 symbols 文件。放进 Content 的自绘元素是借用的；由文字或数据模板生成的树归呈现器所有，在替换内容、模板或释放时销毁。这里支持的是内容数据的呈现，不支持任意 CLR 对象图或完整的 DataTemplate XAML 对象语法。

- `HorizontalAlignment` / `VerticalAlignment` 决定控件在父布局中的对齐。
- `HorizontalContentAlignment` / `VerticalContentAlignment` 决定内容在扣除边框和 Padding 后的内部区域中的对齐。按钮默认双向 Center；TextBox 默认 Left / Center，也可以设为双向 Center。文字绘制、点击选字、光标、输入法定位和语义范围使用同一内部坐标。
- TextBlock 的 `TextAlignment` 单独控制文字行。

## 切换按钮、复选框和单选按钮

ToggleButton、三态 CheckBox 和分组 RadioButton 的默认模板和主题在 `DrawControls.Styles/DrawingToggleButton.mxaml`、`DrawingCheckBox.mxaml`、`DrawingRadioButton.mxaml` 中。

- CheckBox/RadioButton 的标记使用矢量路径，不依赖系统字体。
- XAML/CSS 可以使用 `:checked`、`:unchecked`、`:indeterminate`，以及 hover、disabled、focus-visible 状态。
- `IsChecked` 的 XAML 绑定默认 TwoWay，显式 Mode 可以覆盖。
- 未命名组的 RadioButton 限定在逻辑父容器内，命名组限定在整棵逻辑树内。方向键移动选择并聚焦。

`RenderSampleControlLibrary.mxaml` 是对应的示例页面，包括富内容、静态 DataTemplate 工厂、三态、Radio 分组、内外对齐、局部明暗主题与居中的 TextBox。

## 画笔

自绘控件的外观属性都是 `Brush?`：`Foreground`、`Background`、`BorderBrush`、`FocusIndicatorBrush`、`CaretBrush`、`SelectionBrush`、`PlaceholderBrush`。`Color` 可以隐式转换为纯色画笔。`DrawingImageBrush` 也继承 `Brush`，它引用已解码的 `DrawingImage`，不负责加载文件。

矩形与路径填充优先使用后端的渐变和图像能力；缺少对应能力时使用稳定的代表色，不中断绘制。文字也可以用渐变和图像画笔，后端不支持文字蒙版时同样使用代表色：渐变取首个色标，图像取源区域的中心像素，未知 Brush 取黑色。

对类型为 `Brush` 的属性，可以直接写 `Background="#1677ff"`、`Foreground="White"`，也可以使用 `<Brush x:Key="accent">#1677ff</Brush>` 配合 `{StaticResource accent}` / `{DynamicResource accent}`。`White` 等命名色来自 `Media.Colors`，编译器把颜色字面量转换为 `SolidColorBrush`。需要渐变时使用属性元素：

```xml
<d:DrawingButton Foreground="White">
  <d:DrawingButton.Background>
    <m:LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
      <m:GradientStop Offset="0" Color="#1677ff" />
      <m:GradientStop Offset="1" Color="Navy" />
    </m:LinearGradientBrush>
  </d:DrawingButton.Background>
</d:DrawingButton>
```

这里 `m` 是 `using:MicroSugar.Mxui.Media`。`SolidColorBrush`、`LinearGradientBrush`、`RadialGradientBrush` 可以内联，也可以作为普通资源或 ThemeDictionary 资源；模板资源同样接受 `<d:Brush>` 和这些 Brush 对象。渐变至少需要两个 `GradientStop`，偏移量为 0–1。XAML 的 Brush 对象只有上述三种，不兼容 WPF/Avalonia 的完整 Brush 对象模型。

CSS 和 XAML 可以混用，CSS 不是显示外观的前置条件。RenderSample 的第二个自绘按钮点击后依次展示渐变 Brush、图像 Brush 和默认样式，可以用来查看各平台的填充效果。

## 混合页面

混合页面可以使用 `using:CLR.Namespace` 或注册的 XML 命名空间。原生控件树中放一个 `DrawingContentView`，它的唯一内容是 `DrawingScene`：

```xml
<Window xmlns="using:MicroSugar.Mxui"
        xmlns:r="using:MicroSugar.Mxui.Rendering.Hosting"
        xmlns:d="using:MicroSugar.Mxui.DrawControls"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        x:Class="Example.MainWindow" Title="Demo">
  <Stack>
    <Button Content="Native" />
    <r:DrawingContentView Width="240" Height="80">
      <d:DrawingScene>
        <d:DrawingStack><d:DrawingButton Content="Drawing" /></d:DrawingStack>
      </d:DrawingScene>
    </r:DrawingContentView>
  </Stack>
</Window>
```

上例只展示原生与自绘的边界。要显示按钮外观，还需在 `DrawingScene` 上安装 `DrawControls.Styles`，或在页面中提供以类型为键的主题与模板。

规则：

- 原生页面的根只能是 `Window` 或 `UserControl`，自绘页面的根是 `DrawingUserControl`。
- 原生子节点只能是原生类型，不能直接放 `DrawingScene` 或自绘控件。
- `DrawingContentView` 的唯一子节点必须是 `DrawingScene`。平台入口必须注册 `DrawingContentView` 的 render host。
- Scene 只有一个自绘子节点时，会随 Scene 的尺寸自动排列；有多个子节点时不会自动布局，应使用一个 `DrawingStack`、`DrawingGrid` 或 `DrawingPanel` 作为布局根。
- View 与 Scene 可以分别使用 `x:Name`。生成代码先释放借用 Scene 的 View，再释放 Scene。

没有安装模板时，`DrawingContentControl` 的内容不进入可视树；安装 `AntDesignStyles` 后自动显示，并可随局部主题变化。

### 页面代码

页面由 XAML 和同名的 `partial class` 组成。编译器生成 `InitializeModule()`、`x:Name` 成员及释放逻辑，构造函数留在 `.cs` 中：

```csharp
public partial class MainPage
{
    public MainPage() => InitializeModule();
}
```

`DrawingUserControl` 要求 `x:Class` 与生成项的 `Namespace` + `ClassName` 一致，子节点只能是自绘对象。`InitializeModule()` 填充当前实例，不创建另一个页面，可以重复调用。

普通自绘页面用一个 Stack/Grid 包裹内容，不需要重写 MeasureOverride / ArrangeOverride；默认布局遇到多个根时会报错，需要特殊布局时可以重写两者。详见 [DrawingUserControl 的内容布局](drawing-user-control-layout.md)。

### 页面 CSS

页面 CSS 是可选的 `PageCss` 构建元数据：

```xml
<MxuiXaml Include="MainPage.mxaml">
  <Symbols>$(MSBuildThisFileDirectory)page.symbols.json</Symbols>
  <OutputFile>$(IntermediateOutputPath)MainPage.g.cs</OutputFile>
  <Namespace>Example</Namespace>
  <ClassName>MainPage</ClassName>
  <PageCss>$(MSBuildThisFileDirectory)MainPage.mxcss</PageCss>
</MxuiXaml>
```

不需要 CSS 时省略 `PageCss`。CSS 编译为静态样式工厂。原生页面把它分别用于本页的每个 `DrawingScene`，自绘页面用于自身子树，页面释放时自动撤销。原生控件不接受该 CSS。

原生页面的例子见 `RenderSampleUserControl.mxaml`，纯自绘页面的例子见 `RenderSampleDrawingUserControl.mxaml`。

### 在内部场景安装主题

混合页面中的 `DrawingScene` 可以用登记的 `resourceFactories` 安装主题。例如为场景声明 `xmlns:dr="urn:mxui:drawing"`，再在 `<d:DrawingScene.Resources>` 中写 `<dr:FactoryResource x:Key="{x:Type DrawingButton}" Factory="ButtonTheme" />`。`Factory` 名称必须在 symbols 表中显式登记；编译器只生成静态工厂调用，不扫描程序集。`RenderSampleWindow.mxaml` 示范了按钮和输入框，后者引用 `RenderSampleTextBoxTheme.mxaml` / `RenderSampleTextBoxTemplate.mxaml`。

## 命名空间和 symbols 表

普通类型会自动发现，不需要 symbols 文件，见 [XAML 类型自动发现](drawing-xaml-type-discovery.md)。使用显式 symbols 表时：

- `nativeObjects` 列出允许的原生类型、内容模式和标量属性；`DrawingContentView` 使用特殊的 `DrawingContent` 内容模式。`objects`/`properties` 只列自绘类型。
- 控件库可以标注程序集级 `[assembly: MicroSugar.Mxui.Markup.XmlnsDefinition("urn:example:controls", "Example.Controls")]`。使用方在 symbols 文件的 `xmlnsAssemblies` 列表登记该已编译程序集，路径相对 symbols 文件。编译器只为已登记的对象生成代码。
- 同项目中尚未编译的类型，可以在 symbols 文件用 `xmlnsDefinitions` 数组写入 `xmlNamespace`、`clrNamespace` 对。
- MSBuild 可以把这些 DLL 加入 `MxuiStyleXmlnsAssembly` 项，映射程序集更新时会重新生成 XAML。

运行时不需要反射。

## 限制

- 原生控件支持标量属性、单内容和多子元素。页面的 Resources/Styles 只作用于内部的 DrawingScene，见 [Application 资源、样式与主题](drawing-application-styles-design.md)。
- 原生控件的 Binding、控件模板及更多属性和附加属性不在 XAML 支持范围内。
- `UserControl.Content` 是单内容组合属性，不能绑定。
