# 框架指南

跨平台使用时最容易遇到差异的几项功能：画刷、窗口、渲染表面、网页视图、系统主题和全局指针。先读[开始使用](getting-started.md)。

两条约定适用于整个框架：

- **先问能不能做，再用**。平台不支持某项功能时，框架按能力接口或 `Is…Supported` 查询降级，不抛异常，所以应用不需要写“如果是某平台”。
- **`null` 表示这一刻读不出来**，不是一个默认值。要默认值时，在使用的地方自己补。

各平台的服务（屏幕、系统主题、全局指针等）由平台入口注册，例如 `UseWinForms()`、`UseGTK()`、`UseAndroid()`，应用不用再逐个注册。

## 画刷

### 纯色和渐变

| 画刷 | 说明 |
|---|---|
| `SolidColorBrush` | 纯色 |
| `LinearGradientBrush` | 线性渐变，起止点是相对坐标，色标按位置稳定排序 |
| `RadialGradientBrush` | 径向渐变，圆心、椭圆半径和焦点都是相对坐标 |

原生控件的画刷按平台能力选择实现：

| 做法 | 平台 | 说明 |
|---|---|---|
| 原生渐变 | WinUI、iOS、macOS | 直接交给系统的渐变接口 |
| CSS | GTK 3、GTK 4、浏览器 | `linear-gradient`、`radial-gradient`；角度与宽高比有关，改变大小时重新计算 |
| 自己绘制 | WinForms、Android | GDI+，Android 的渐变着色器 |

径向渐变的焦点在 CSS 和 WinUI 上是精确的。Android、iOS、macOS 把焦点当作圆心；WinForms 用近似值。

鸿蒙（预览）的原生控件目前只支持纯色画刷，渐变请用自绘控件。

原生 `TextBlock` 在 GTK 3 和 GTK 4 上使用 Pango 1.50 或更高版本时，`LineHeight` 同时用于测量和显示。较早的 Pango 在两处都使用字体的自然行高。鸿蒙的 ArkUI Native Text 节点没有单独设置排版语言的属性，`Language` 不会改变该节点的原生文字排版。

### 图片画刷

`ImageBrush` 有四种缩放方式：`None`、`Fill`、`Uniform`、`UniformToFill`。除鸿蒙外，容器和窗口的背景都能用。

| 做法 | 平台 | 说明 |
|---|---|---|
| 原生 | WinUI、iOS、macOS | 系统的图片画刷，或图层的内容 |
| CSS | GTK 3、GTK 4、浏览器 | `background-image` 及其大小、位置和重复方式 |
| 自己绘制 | WinForms、Android | GDI+，Android 的位图绘制 |

图片可以来自路径、字节或流：

| 来源 | 怎么用 |
|---|---|
| 路径 | 直接交给平台 |
| 字节、流 | iOS、macOS、Android、WinForms 直接使用内存；GTK 3、GTK 4、WinUI 写成临时文件；浏览器写成 `data:` 地址 |

- **路径的含义随平台不同**：浏览器里是站点内的相对地址或 http(s) 地址；Android 的相对路径指应用包的 `assets`；其他平台是文件系统路径。
- **不要自己删临时文件**：GTK 加载不到背景图时不报错，只是不画，看起来和路径写错一样。框架在进程退出时才清理。

## 窗口

- `Background` 是所有视图共有的属性。
- `Backdrop` 选择窗口材质：`Solid`、`Transparent`、`Mica`、`MicaAlt`、`Acrylic`、`AcrylicThin`，用 `IsBackdropSupported` 查询是否支持。
- `Opacity` 是整个窗口的不透明度，`IsInputTransparent` 让鼠标穿过窗口。

更多内容见[窗口管理](window-management.md)和[窗口环境](window-environment.md)。

### Android 的安全区

Android 15 起，应用总是延伸到系统栏下面。框架这样处理：

- 布局空间等于屏幕减去四边的系统栏。
- 内容的起点移到可用区域的左上角。

内容因此既不会被状态栏挡住，也不会伸到导航条下面。

## 渲染表面

`Mxui.Render` 不依赖具体的绘图引擎，提供 2D 绘制和 3D 视口的宿主接口：

- `DrawingSurface`、`Viewport3D`：布局里的叶子视图。
- `IRenderSurface`：不可变的尺寸快照、资源的代次，以及可选的平台能力。
- `IRenderSurfaceRenderer`：挂接、改变大小、绘制、分离。谁创建绘制器，谁负责释放。
- `RenderSurfaceController`：管理生命周期，合并绘制请求，隐藏或尺寸为零时暂停，出错后由应用显式重试。

每个平台都有对应的宿主。细节见 [`Source/Core/Render/README.md`](../Source/Core/Render/README.md)，应用怎样注册见 [Render 注册](render-registration.md)。

## 网页视图

`WebView` 是可以放进布局的控件，由系统的浏览器引擎显示。它在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 的单独包里，平台的主包因此不依赖浏览器引擎。应用引用对应平台的包并注册一次：

```csharp
builder.UseViewHandler(() => new WebViewHandlerProvider());
```

```csharp
var web = new WebView { Source = "https://example.com" };
grid.Children.Add(web);

if (await web.WaitForInitializedAsync() && web.IsScriptEvaluationSupported)
{
    var title = await web.EvaluateScriptAsync("document.title"); // 结果是 JSON 文本
}
```

- `WaitForInitializedAsync` 在引擎就绪后返回 `true`，引擎起不来时返回 `false`。要等控件放进窗口后引擎才会启动；在引擎就绪前释放控件，等待也会结束并返回 `false`。
- 导航用 `web.GoBack()`、`GoForward()`、`Reload()`、`Stop()`。它们只发出命令，不等导航完成。
- `CanGoBack`、`Title`、`IsLoading`、`LoadProgress` 等是只读状态，由平台更新。

三种能力不是每个平台都有，先查询：

| 能力 | 结果 | 不支持时 |
|---|---|---|
| 执行脚本 | JSON 文本 | `null` |
| 截图 | PNG 字节 | `null` |
| 等待导航完成 | `WebNavigatedEventArgs` | 结局为 `Unsupported` |

| 平台 | 引擎 | 脚本 | 截图 | 等待导航 |
|---|---|:-:|:-:|:-:|
| WinForms、WinUI | WebView2 | 是 | 是 | 是 |
| GTK 3 | WebKit2GTK | 是 | 是 | 是 |
| GTK 4 | WebKitGTK 6.0 | 是 | 否 | 是 |
| iOS、macOS | `WKWebView` | 是 | 是 | 是 |
| Android | `android.webkit.WebView` | 是 | 是 | 是 |
| 鸿蒙（预览） | ArkWeb | 是 | 是 | 是 |
| 浏览器 | `<iframe>` | 否 | 否 | 否 |

平台差异：

- **`BaseUrl`**：WebView2 没有带基准地址加载 HTML 的接口，WinForms 和 WinUI 会忽略它，浏览器里也不起作用。可以在 HTML 里写 `<base href>`。
- **`Title`**：浏览器里只有同源或内联的页面能读到标题。
- **`LoadProgress`**：平台报不出进度时是 `null`。
- **浏览器**：后退、刷新和停止只对同源页面有效。跨域页面读不到状态。
- **鸿蒙**：还要在项目里设置 `<MxuiHarmonyOSWebView>true</MxuiHarmonyOSWebView>`。

设计细节见[网页视图的设计](https://github.com/MicroSugarDeveloperOrg/mxui-extensions/blob/main/docs/webview-design.md)。

### Linux 需要的运行库

| 平台 | Ubuntu 的包 |
|---|---|
| GTK 3，优先使用 4.1 | `libwebkit2gtk-4.1-0`，例如 Ubuntu 24.04 |
| GTK 3，没有 4.1 时使用 4.0 | `libwebkit2gtk-4.0-37`，例如 Ubuntu 22.04 |
| GTK 4 | `libwebkitgtk-6.0-4` |

```bash
sudo apt install libwebkit2gtk-4.1-0
```

不需要给 4.0 建兼容链接。

Ubuntu 24.04 限制普通程序创建用户命名空间。如果内核审计日志显示 `bwrap` 的请求被拒绝，给应用自己的可执行文件添加带 `userns,` 的 AppArmor 规则，把应用装在由管理员管理的固定路径，并用普通用户启动。见 [Ubuntu 的说明](https://documentation.ubuntu.com/release-notes/24.04/#unprivileged-user-namespace-restrictions)。

## 系统主题

读取系统现在是深色还是浅色，并在它改变时收到通知：

```csharp
var app = MxuiApplication.SharedApplication;
var theme = app.SystemTheme.GetCurrentTheme() ?? SystemTheme.Light;
app.SystemTheme.Changed += (_, e) => Apply(e.NewTheme);
```

- **每次都向系统读取，不缓存**。想知道什么时候变，订阅 `Changed`。
- **只有 `Light` 和 `Dark`**。系统没有设置时算 `Light`；读不出来时是 `null`。
- **不用自己开始或停止监听**：有人订阅才监听，最后一个取消订阅就停止。
- **`Changed` 可能来自任何线程**，更新界面要通过 `IMxuiDispatcher`。

| 平台 | 读取 | 通知 |
|---|---|---|
| WinForms、WinUI，以及 Windows 上的 GTK | 注册表 `AppsUseLightTheme` | 系统的设置变化广播 |
| 浏览器 | `prefers-color-scheme` 媒体查询 | 同一查询的 `change` 事件 |
| Linux 上的 GTK 3、GTK 4 | XDG 桌面门户的 `color-scheme`；读不到时看桌面的 GTK 主题 | 门户的 `SettingChanged` 信号，或 GTK 主题的变化 |
| Android | `Configuration.UiMode` | 应用的配置变化回调，自动注册 |
| iOS | 当前的 `UserInterfaceStyle` | 特征变化，回到前台时再查一次 |
| macOS | `NSApplication.EffectiveAppearance` | 系统的主题通知，回到前台时再查一次 |
| 鸿蒙（预览） | 系统的颜色模式 | 宿主的配置变化 |

需要留意的平台：

- **macOS** 读到的是最后生效的值。应用自己设置过 `NSApplication.Appearance` 之后，读到的是应用的选择，不是系统偏好。Mxui 的 `RequestedThemeVariant` 只改窗口，不影响这里。

各平台的完整对比见[系统主题能力对比](theme-capability-matrix.md)。应用自己的浅色和深色资源见 [ThemeDictionaries](drawing-resource-includes-and-theme-dictionaries.md)。

## 全局指针

读取鼠标在整个屏幕上的位置和按键，不限于应用自己的窗口：

```csharp
var app = MxuiApplication.SharedApplication;
var now = app.PointerMonitor.Poll();                    // 读一次；读不到时是 null
app.PointerMonitor.Changed += (_, e) => Use(e.State);   // 持续监控，订阅后自动开始
```

`Changed` 可能来自任何线程。指针数据有两个来源，看 `PointerState.Source`：

| 来源 | 范围 | 坐标 |
|---|---|---|
| `Event` | 应用窗口内，每个平台都有 | 视图内的坐标 |
| `Poll` | 整个系统，取决于平台 | 屏幕坐标；浏览器里是视口坐标 |

`Current` 取两者中较新的一份。平台能做到什么，看 `Mode`：

| 平台 | `Mode` | 说明 |
|---|---|---|
| WinForms、WinUI、macOS | `Poll` | 每 33 毫秒读一次。不使用低级鼠标钩子，避免被安全软件误判 |
| GTK 3 | `Poll` 或 `None` | X11 上可用；Wayland 不提供窗口外的位置，是 `None` |
| 浏览器 | `GlobalEvent` | 只限页面内 |
| GTK 4、Android、iOS、鸿蒙 | `None` | 没有屏幕坐标；应用窗口内的指针事件不受影响 |

- **不要保存 GTK 3 的 `Mode`**：界面工具包启动之前是 `None`，之后才变成 `Poll`，需要时再读。
- **GTK 3 在 Windows 上**：位置是全局的，按键只在点击应用自己的窗口时读得到。Linux 的 X11 没有这个限制。

### 按键、视图内位置和命中测试

```csharp
// 某个键现在是否按着。不要用 Poll().Buttons 判断：同时按多个键时，它只给出一个。
if (app.PointerMonitor.IsPointerDown(MouseButton.Left)) { }

// 指针在这个视图里的位置，逻辑像素；读不到时是 null。
if (myCanvas.GetCurrentPosition() is { } local) DrawCrosshair(local.X, local.Y);

// 屏幕上的一点落在哪个视图上。
var hit = window.HitTestScreenPoint(screenX, screenY);
if (ReferenceEquals(hit, myButton)) { }
```

- 容器本身也能被命中。点在容器的空白处，返回的是容器，所以要比较是不是同一个对象，不能只看是不是 `null`。
- 命中测试只用已经算好的布局，不需要真的发生指针事件。
- `GetCurrentPosition` 和 `HitTestScreenPoint` 需要屏幕坐标，只在 `Mode` 不是 `None` 的平台上有结果。已经有视图内的坐标时，用 `HitTest`，每个平台都能用。

各平台的依据见[全局指针能力对比](pointer-monitor-capability-matrix.md)。
