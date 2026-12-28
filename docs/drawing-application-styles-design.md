# Application 资源、样式与主题

应用可以在 Application 上统一安装主题、共享资源和样式，所有窗口中的自绘控件都会使用它们。用法与 Avalonia 相似，CSS 是可选的编写方式。原生控件保持平台外观，应用样式只对自绘控件生效。

## 声明

```xml
<Application xmlns="urn:mxui:application"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:themes="using:MicroSugar.Mxui.DrawControls.Styles"
             x:Class="Example.App" RequestedThemeVariant="Default">
  <Application.Resources>
    <ResourceDictionary>
      <ResourceDictionary.MergedDictionaries>
        <ResourceInclude Source="/Resources/Brushes.mxaml" />
      </ResourceDictionary.MergedDictionaries>
    </ResourceDictionary>
  </Application.Resources>
  <Application.Styles>
    <themes:AntDesignTheme />
    <StyleInclude Source="/Styles/Common.mxaml" />
  </Application.Styles>
</Application>
```

代码类是 partial 的 MxuiApplication 派生类，在构造函数中调用生成的 InitializeModule。工程中使用 MxuiXaml 构建项，Namespace/ClassName 与 x:Class 一致。构建期生成静态工厂，运行时不解析 XML；重复初始化不会重复安装。

- `ResourceInclude` 引用 ResourceDictionary，支持标量、Brush、ThemeDictionary、主题、模板和显式工厂资源。详见 [ResourceInclude 与 ThemeDictionaries](drawing-resource-includes-and-theme-dictionaries.md)。
- `StyleInclude` 引用 Styles/Style/StyleSheet 或 `.mxcss`。
- 包含可以递归，循环在构建期报错。`/` 路径相对 App XAML 所在目录，其他路径相对包含它的文件。其他程序集的资源使用 `mxuires://Assembly/Path`。
- 项目内的 mxaml 自动参与增量构建。包含的 CSS 文件和项目外的输入要登记为 DrawingStyleIncludeInput，否则修改后可能不会重新生成。
- 主题包必须实现 IDrawingStyle。

示例见 RenderSampleApp.mxaml。只想在局部安装主题时，可以使用 `AntDesignStyles.Attach`。

## 代码入口

`MxuiApplication` / `IMxuiApplication` 提供 `Resources`、有序的 `Styles`、`RequestedThemeVariant`、`ActualThemeVariant` 和 `TryFindResource`。应用 Styles 可以在运行时增删、替换和重排。

- `DrawingScene()` 在应用已初始化时自动使用当前应用。
- `new DrawingScene(application)` 可以在 Build 之前使用。
- `new DrawingScene(null)` 创建不受应用样式影响的场景。

独立创建的场景由调用方管理生命周期，Dispose 时撤销应用样式的影响。

## 明暗主题

应用的 `ThemeVariant.Default` 跟随系统，Light/Dark 是标准变体，也可以在 C# 中使用命名变体。应用的请求影响所有场景；控件的 `RequestedThemeVariant` 覆盖局部子树，Default 恢复继承。DynamicResource 使用当前有效的变体，并随主题和资源更新。旧的字符串 ThemeVariant 仍可使用。

## 页面作用域

原生 `View`（包括 Window/UserControl）也提供 `Resources`、`Styles` 和 `RequestedThemeVariant`，只作用于内部的自绘场景，不改变原生控件的外观。混合 XAML 可以写 `Window.Resources` / `Window.Styles`、`UserControl.Resources` / `UserControl.Styles` 和主题请求属性。

原生控件运行时更换父级时，作用域自动更新。原生节点不会进入自绘的逻辑树或视觉树，借用的 Scene 仍归原所有者。

**资源** 由近到远查找：自绘局部和场景资源（含合并字典）→ 内层原生页面 → 外层原生页面 → Application。同一层中，显式 Resources 优先于 Styles 包带来的资源。

**样式** 优先级相同时，按 Application → 外层页面 → 内层页面 → 自绘局部的顺序排列，后者优先。本地值始终优先于样式。

**主题请求**：页面设为 Default 时恢复外层的请求，自绘子树的显式请求仍可以覆盖。

## 内联主题和模板

Application、原生页面、DrawingScene、DrawingUserControl、ResourceInclude 引用的文件和独立 ResourceDictionary 都可以直接声明 ControlTheme / ControlTemplate：

```xml
<ControlTheme x:Key="{x:Type DrawingButton}" TargetType="DrawingButton"
              BasedOn="{StaticResource PageButtonBase}">
  <Setter Property="CornerRadius" Value="6" />
  <Setter Property="Template">
    <ControlTemplate>
      <d:DrawingButtonPresenter Background="{TemplateBinding Background}" />
    </ControlTemplate>
  </Setter>
</ControlTheme>
```

`d` 是已登记的 DrawControls 命名空间。Template Setter 也可以写 `Value="{StaticResource TemplateKey}"`；类型键和 TargetType 支持 `{x:Type ...}`。状态 Style 可以写 `^:pointerover`。

BasedOn 和共享模板在创建时解析，合并字典先创建。被引用的资源要先声明，不支持前向引用或循环的 BasedOn。

RenderSampleUserControl 展示页面样式、合并字典中的基主题、内联模板与可更新资源；RenderSampleWindow 展示共享模板资源。ControlTheme 的规则见[自绘控件的 ControlTheme](drawing-controltheme-design.md)和[换肤与模板生命周期](drawing-controltheme-template-lifecycle.md)。

## 自定义 IDrawingStyle

自定义的 IDrawingStyle 要在 Attach 中把 scopeDepth 传给内部的样式会话：Application 为 0，原生页面由外到内递增。返回的租约在 Dispose 时撤销它的全部影响。

## CSS 的定位

CSS 让 HTML/CSS 开发者沿用熟悉的写法：标准属性名、简写与长属性、逐层背景、选择器、级联、相对单位和动效声明。CSS 在构建期转换为同一套类型化样式与绘制能力，不替换 C#、MXAML、MVVM、模板或主题。

客户端属性保持统一。背景通过 `Background` 接收不同的 Brush；尺寸、间距、圆角、变换和阴影使用原有属性。控件不会因为 CSS 把声明拆成多个长属性，就公开重复的图像、颜色或相对长度属性。

- 需要定位、平铺或区域裁剪时，可以选用不可变的 `DrawingLayoutBrush` 和 `DrawingBrushOptions`。普通画笔直接赋给 `Background`、`Foreground`、`BorderBrush`，不需要包装。
- 可以使用 Core 的 `SolidColorBrush`、`LinearGradientBrush`、`RadialGradientBrush`、`ImageBrush`。自绘专用的画笔以 `Drawing` 开头。
- 本地值和绑定保留原始 Brush。优先级较低的 CSS 背景分项不会改变本地 Brush。
- 文字和复杂描边可以使用完整的画笔填充，前提是绘制后端支持。

语法见[自绘控件的 CSS](drawing-css-design.md)。

## 更新行为

样式、资源、绑定、属性和焦点事件都是同步的。场景的重绘、命中校验和宿主同步会合并，因此一次操作改变多个部件时，不会反复刷新整个场景。选择器、位置、资源和继承变化会自动重新匹配，不需要手动刷新。

## 限制

没有实现完整的 Avalonia 选择器和对象模型。
