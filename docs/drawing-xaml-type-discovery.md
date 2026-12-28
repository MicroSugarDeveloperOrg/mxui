# XAML 类型自动发现

编译器自动识别应用和第三方控件库中的控件、属性和值类型。普通的应用和控件库不需要准备 symbols 文件。

项目使用 `MxuiXaml`、`MxuiCss` 构建项。构建时读取当前 C# 源码、已解析的程序集引用、条件编译符号和页面生成信息。类型通过 `using:` 命名空间和程序集上的 `XmlnsDefinitionAttribute` 定位。

## 使用方式

```xml
<DrawingScene xmlns="urn:mxui:drawing"
              xmlns:local="using:MyApp"
              xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
              x:DataType="local:PageModel">
  <local:MyBadge Margin="4" />
  <DrawingTextBlock x:Name="caption" Classes="primary compact"
                    Foreground="{Binding Accent}"
                    FontFamily="{Binding Family}" />
</DrawingScene>
```

`x:DataType` 告诉编译器绑定的数据类型。它不创建也不赋值 DataContext，应用仍要自己设置。子节点可以覆盖它。绑定路径要求公共可读属性，TwoWay/OneWayToSource 要求末端有公共 setter。成员不存在或不支持时在构建时报错，不会退回运行时反射。

`Classes` 对应自绘控件的 StyleClasses 集合，重复的类名会去重。`x:Name` 生成名字引用；没有显式 StyleId 时，它也作为 CSS ID。原生控件不因此接入自绘样式。

## 哪些控件会被发现

- 公开、非泛型的顶层控件类，并且有公共无参构造函数。
- 自绘控件从 `DrawingElement` 体系发现，原生控件从 `MxObject` 体系发现。两者的容器边界不变。
- 控件的公共 `BindableProperty<TOwner,T>` 字段及对应属性会自动加入 MXAML／MXCSS 的属性目录，包括继承的字段，并保留可空性。
- Children/Content 按惯例识别，也可以用 Core 的 `ContentPropertyAttribute` 声明单元素内容属性。
- 自定义业务集合可以用 `XamlCollectionAttribute` 声明，用于属性元素。任意集合不能作为默认内容。
- 页面源码没有写基类时，使用 XAML `x:Class` 的页面基类。

## 第三方控件示例

```csharp
public class AlarmGauge : DrawingControl
{
    public static readonly BindableProperty<AlarmGauge, double> AlertLimitProperty =
        BindableProperty<AlarmGauge, double>.Create(nameof(AlertLimit), 0.8);
    public double AlertLimit
    {
        get => GetValue(AlertLimitProperty);
        set => SetValue(AlertLimitProperty, value);
    }
}
```

应用以 ProjectReference 或 PackageReference 引用控件库后就可以使用：

```xml
<lib:AlarmGauge xmlns:lib="using:MyControls"
                AlertLimit="{Binding Limit}" />
```

```css
AlarmGauge { alert-limit: 0.9; }
```

绑定仍然需要 x:DataType 作用域。

## 转换器与静态成员

转换器直接引用公共静态方法，不需要别名表：

```xml
<DrawingTextBlock Foreground="{Binding Accent, Converter=local:Converters.Accent,
    ConverterParameter={x:Null}, TargetNullValue={x:Null}}" />
```

- 转换方法接受一个值，或一个值和一个参数。
- 双向绑定按 `AccentBack` 这样的名字查找反向方法；反向方法的参数数量和类型必须匹配。
- 有歧义的重载会被拒绝。
- 输入值的可空性按方法签名处理。

`x:Static local:Palette.Accent` 自动发现公共静态字段或可读属性。

资源工厂可以从公开的静态无参 `Create()` 方法发现；当前项目中的 Styles、ControlTheme、ControlTemplate 和 ResourceDictionary 文件也会提供工厂。

## 支持的值类型

有文字写法的类型：string/double/bool/int、Color、Brush、ImageSource、FontFamily/Weight/Style、Thickness、CornerRadius、GridLength、布局、图片和文字枚举、DrawingTransform 和 IDrawingEffectChain。第三方枚举也会自动发现。

其他可访问的类、接口、委托、结构体（非 ref struct）和闭合泛型只能通过强类型的 Binding、资源和静态值传递（`bindingOnly`）。直接写文字会报错，提示需要类型化绑定或资源。编译器不会猜测或动态执行 Parse。

要让自定义类型支持文字写法，需要显式声明：

- `XamlValueAttribute`：声明结构体或引用值的文字转换。
- `XamlConstructor`：选定带参数的构造函数或静态工厂。参数可以是基础值、枚举，以及通用的 Brush、边距、圆角、GridLength、字体与 ImageSource，在构建期校验；不包括任意派生类或 Color 参数。业务规则在创建对象时执行。
- `XamlCollectionAttribute`：声明具体的 IList<T> 集合。

自定义值也可以写成 XAML 对象或参数属性元素。名称来自显式的构造入口，不区分大小写，缺失或重复会报错。它们可以用在控件属性、资源、集合元素、模板和 `Setter.Value` 中。参数内部不能使用动态表达式，也不开放任意 CLR setter 或对象图。

## CSS 变量

CSS 自定义变量支持这些值类型，例如 `brush(...)`、`image-source(...)`、`font-family(...)`、`thickness(...)`、`corner-radius(...)`、`grid-length(...)`、`transform(...)`、`effects(...)`、`custom-value(...)`，以及标量和枚举的包装。字面量使用对应属性的解析规则，不是 Web CSS 的全部语法。

变量可以保存 null，`var(--missing, null)` 可以作为可空属性的回退。值为 null 的变量与不存在的变量不同。对非空属性使用显式的 null 回退会在构建时报错；变量的最终类型是否与属性匹配，由样式在运行时检查。FontFamily、效果链和变换有非空的默认值。

## 构建行为

- 用 Roslyn 读取源码和引用程序集的元数据，不加载或执行用户程序集、构造函数或静态初始化器。Roslyn 只随构建工具分发，应用运行时只有生成的静态 C#。
- 源码、引用或条件编译上下文变化会重新生成。
- `Symbols` 和 `MxuiCompilerMetadata` 用于旧项目和显式覆盖，优先于自动发现。显式限制了属性目录的旧对象元数据，不会自动加入目录以外的 StyleId。
- 类型重名时使用明确的 `using:` 命名空间，编译器不会任选一个。
- 同名但值类型不同的属性按各自的所有者分别处理。
- 缺少 Roslyn 依赖时报告 MXUI1100，可以设置 MxuiRoslynAssembliesPath 指定目录。
- 无法恢复的引用、私有成员、错误的类型和不存在的属性都会报错。
- IDE 插件与项目的构建编译器分开交付，更新框架不会自动升级已安装的插件。

## 限制

- 不支持泛型或嵌套的控件类型。
- 不支持任意 CLR 对象图的序列化。
- `x:DataType` 的自动推导只针对 DataContext 路径。外部源、ElementName、RelativeSource 和模板绑定有各自的写法。
- 动态的 Grid 行列集合使用专门的写法，见 [Grid 行列定义](drawing-grid-declarations.md)。
