# 从 0.1.0-preview.7 升级到 1.0.0-rc.1

rc.1 之后公开接口冻结，所以在这一版清理。下面的旧写法都不能再编译，没有保留别名。

自行实现 `IMxuiApplication` 的应用需要补齐 [Shutdown() 和 TryShutdown()](window-management.md#主动退出)。

## 包的版本

所有 Mxui 的包要一起升级，不要和更早的预览版混用。

| 包 | 版本 |
|---|---|
| 基座的包，包括 `Mxui.Sdk`、模板和样式编译器 | `1.0.0-rc.1` |
| `Mxui.HarmonyOS…` | `0.1.0-preview.8` |
| 扩展包（Skia、Vulkan、媒体、打印等） | `0.1.0-preview.9` |

用 `Mxui.Sdk` 的工程只改 SDK 的版本，它会选对其余的包。要单独换扩展包的版本，设 `MxuiExtensionsVersion`。

原生对话框的平台包 `Mxui.Composition.WinForms`、`.WinUI`、`.GTK`、`.GTK4`、`.macOS` 不再提供，去掉引用和 `Use…NativeDialogs()` 调用即可。

## 过时的成员已删除

以前编译时会提示，现在直接用新写法。

| 类型 | 旧写法 | 新写法 |
|---|---|---|
| `ApplicationBuilder` | `Before()`、`After()` | `UseInitialization(...)` |
| `IDrawingElement`、`DrawingElement` | `Parent` | `VisualParent` |
| `DrawingTree` | `GetParent(element)` | `GetVisualParent(element)` |
| `DrawingElement` | `BorderColor`、`BorderColorProperty` | `BorderBrush`、`BorderBrushProperty` |
| `DrawingButton` | `FocusIndicatorColor`、`FocusIndicatorColorProperty` | `FocusIndicatorBrush`、`FocusIndicatorBrushProperty` |
| `DrawingTextBox` | `CaretColor`、`SelectionColor`、`PlaceholderColor` 和对应的 `…Property` | `CaretBrush`、`SelectionBrush`、`PlaceholderBrush` 和对应的 `…Property` |
| `DrawingScrollViewer` | `TotalExtent` | `ExtentHeight` |

颜色改成画刷时，`x.CaretColor = color` 写成 `x.CaretBrush = new SolidColorBrush(color)`。

自己实现 `IDrawingScrollViewer` 的类型：接口成员 `TotalExtent` 改名为 `ExtentHeight`，含义不变。

## 默认主题的工厂类已删除

`AntDesignToggleButton`、`CheckBox`、`CheckIndicator`、`RadioButton`、`TextBlock`、`TextBox`、`Content`、`ListBox`、`ListBoxItem` 的 `…Theme` 和 `…Template` 共 16 个类删除，改从控件的资源字典取。`AntDesignButtonTheme`、`AntDesignButtonTemplate` 保留。

```csharp
// 旧
var theme = AntDesignListBoxTheme.Create();
var template = AntDesignTextBoxTemplate.Create();

// 新
var theme = (DrawingControlTheme)DrawingListBoxResources.Create()[typeof(DrawingListBox)]!;

var resources = DrawingTextBoxResources.Create();
var template = ((DrawingControlTemplate)((DrawingControlTheme)resources[typeof(DrawingTextBox)]!).Template!).WithResources(resources);
```

- 单独使用模板时要加 `WithResources(resources)`，否则模板里用到的资源在应用没有加载默认主题时找不到。`AntDesignTextBoxTemplate` 以前自己做了这一步。
- `AntDesignContentTheme` 对应 `DrawingContentControlResources` 和 `DrawingContentControl`。

标记里的工厂名（`Factory="AntDesignListBoxTheme"` 等）同样不能再用：

```xml
<!-- 旧 -->
<FactoryResource x:Key="{x:Type DrawingListBox}" Factory="AntDesignListBoxTheme" />
<!-- 新：加载默认主题后按类型引用 -->
<DrawingListBox Theme="{StaticResource {x:Type DrawingListBox}}" />
```

## 苹果平台的类型改名

| 旧名 | 新名 |
|---|---|
| `iOSContext` | `IOSContext` |
| `iOSTrayNotifications` | `IOSTrayNotifications` |
| `IosClipboardPlatform` | `IOSClipboardPlatform` |
| `IosDrawingAssetLoader` | `IOSDrawingAssetLoader` |
| `MacClipboardPlatform` | `MacOSClipboardPlatform` |
| `MacMetalSurfaceHost` | `MacOSMetalSurfaceHost` |
| `MacOsDrawingAssetLoader` | `MacOSDrawingAssetLoader` |

## 不再公开的类型

都是框架内部用的，没有发现应用或扩展包在用。

| 包 | 类型 | 需要时改用 |
|---|---|---|
| `Mxui.Core` | `BindablePropertyContext` | 没有替代，是属性系统的内部存储 |
| `Mxui.Core` | `MxuiDispatcherService` | `IMxuiDispatcher`，从 `application.Dispatcher` 取 |
| `Mxui.Core` | `IPropertyMapperView`（已删除） | 自己的处理器传入自己的 `PropertyMapper` |
| `Mxui.DrawControls` | `IDrawingDataTemplateLayoutFeature`、`IDrawingControlTemplateLayoutFeature`、`IDrawingDataTemplateLayout…` 共 8 个接口 | 没有替代，只供浏览器 DOM 绘制 |
| `Mxui.DrawControls.Styles` | `AntDesignResourceMapper` | `AntDesignTheme` 的主题设置 |
| `Mxui.WinUI` | `WinRTInterops`、`WinRTObjectExtensions`（包括 `Window.Dpi`、`IWinRTObject.Handle`） | `XamlRoot.RasterizationScale`；句柄用 `WinRT.Interop.WindowNative.GetWindowHandle(window)` |
| `Mxui.Android` | `AndroidNativeMenu`、`BackgroundPainter` | `Window.NativeMenu`；控件的 `Background` |
| `Mxui.iOS` | `iOSNativeMenu` | `Window.NativeMenu` |

## 编译器生成的样式类改为内部

- 样式和模板编译出来的 `…_ApplicationAsset103_Template` 一类的名字，现在是内部类型，应用自己的程序集也一样。这些名字每次改样式都会变，不要引用。
- 不变：页面和控件自己的类（`x:Class`）、资源字典的入口类（如 `DrawingButtonResources`）、页面样式 `<页面名>_PageStyle`。

## 编辑器里不再提示的类型

`DrawingCss…` 等由编译器写到应用代码里的类型仍然公开，已有代码照常编译，只是不再出现在编辑器的提示里。

## 行为的变化

- **Android**：没有设 `SystemBarColor` 时，状态栏图标的颜色跟随界面明暗。
- **iOS**：窗口没有设背景时，安全区的底色和状态栏文字跟随界面明暗。
- **iOS、macOS**：设了 `RequestedThemeVariant` 时，原生输入框、文字和 iOS 键盘一起变。
- **动画**：`DrawingComposition.AnimationMode` 设为 `Auto` 时，0.3 秒以内的动画用普通播放。默认值没有变，仍是 `Shared`。
