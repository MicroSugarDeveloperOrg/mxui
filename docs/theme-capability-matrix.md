# 系统主题能力对比

系统主题服务告诉应用：操作系统现在是浅色还是深色，什么时候改变。本文对比各平台怎样读取、怎样通知，以及原生控件怎样跟随。基本用法见[框架指南](framework-guide.md#系统主题)。

三件事要分清，它们不能互相代替：

- **系统主题**：操作系统的设置，由 `IMxuiApplication.SystemTheme` 读取。
- **应用主题**：应用自己的选择，由 `IMxuiApplication.RequestedThemeVariant` 设置。值是 `Default` 时跟随系统，`ActualThemeVariant` 是最后生效的值。
- **原生控件的外观**：由平台的界面工具包绘制，见[原生控件怎样跟随](#原生控件怎样跟随)。

## 值

`SystemTheme` 只有 `Light` 和 `Dark`。系统没有设置时的结果：

| 平台 | 没有设置的情形 | 结果 |
|---|---|---|
| WinForms、WinUI | 注册表里没有这个值 | `Light` |
| 浏览器 | `no-preference` | `Light` |
| Android | `UI_MODE_NIGHT_UNDEFINED` | `Light` |
| iOS | `UIUserInterfaceStyle.Unspecified` | `Light` |
| GTK（Linux） | 桌面门户的值是“无偏好”，或者没有门户 | 按桌面的 GTK 主题判断；GTK 启动之前是 `null` |

`GetCurrentTheme()` 返回 `null` 表示这一刻读不出来，不等于浅色。需要确定的值时写 `?? SystemTheme.Light`。`ActualThemeVariant` 在这种情况下是浅色。

## 读取和通知

| 平台 | 读取 | 通知 |
|---|---|---|
| WinForms、WinUI | 注册表 `AppsUseLightTheme` | 隐藏窗口接收 `WM_SETTINGCHANGE` 和 `WM_THEMECHANGED` |
| 浏览器 | `matchMedia('(prefers-color-scheme: dark)')` | 同一查询的 `change` 事件 |
| GTK 3、GTK 4（Linux） | XDG 桌面门户的 `color-scheme`，没有时看 GTK 主题 | 门户的 `SettingChanged` 信号，GTK 设置的变化 |
| GTK 3、GTK 4（Windows） | 与 WinForms、WinUI 相同 | 与 WinForms、WinUI 相同 |
| Android | `Configuration.UiMode` | `Application` 的配置变化回调 |
| iOS | 主屏幕的 `UserInterfaceStyle` | 根视图控制器的特征变化，回到前台时再查一次 |
| macOS | `NSApplication.EffectiveAppearance` | `AppleInterfaceThemeChangedNotification`，回到前台时再查一次 |
| 鸿蒙（预览） | 系统的颜色模式 | 宿主的配置变化 |

GTK 在 Linux 和 Windows 之外的系统上没有实现，`IsSupported` 是 `false`。

共同的规则：

- 每次读取都问系统，不缓存。
- 有人订阅 `Changed` 才监听，最后一个取消订阅就停止。
- 通知属于整个进程，与窗口数量无关，可能来自任何线程。更新界面要通过 `IMxuiDispatcher`。
- iOS 和 macOS 回到前台时总会通知一次，`NewTheme` 可能和之前相同。

### Windows

读到的是系统设置，不受应用的 `RequestedThemeVariant`、窗口的 `ActualTheme` 影响，创建窗口之前也能读取。读取注册表失败时返回 `null`。

### GTK

- GTK 没有直接给出系统的颜色方案。`gtk-application-prefer-dark-theme` 是应用自己的设置，不能当作系统主题读取。
- Linux 上读取桌面门户 `org.freedesktop.portal.Settings` 的 `org.freedesktop.appearance` / `color-scheme`：0 是无偏好，1 是深色，2 是浅色。
- 无偏好，或者没有会话总线、没有门户时，按桌面设置的 GTK 主题判断：主题名里有 `dark`，或者打开了深色偏好，就是 `Dark`。取的是框架修改 GTK 设置之前的值。这些情况都不影响应用启动。
- 读取门户最多等待 250 毫秒，超时按没有门户处理，避免没有响应的门户卡住界面线程。

### Android

框架通过 `Application.RegisterComponentCallbacks` 接收变化，应用不用转发。`android:configChanges="uiMode"` 只决定系统切换主题时是否重建 Activity，不影响这项通知。已经调用 `AndroidThemeNotifications.OnConfigurationChanged` 的应用可以保留它，不会重复通知。

### iOS

读取的是主屏幕的特征，应用改变自己的外观不影响结果。窗口还没有准备好时，框架在应用回到前台时补上监听。

### macOS

读到的是 `NSApplication` 最后生效的外观。如果应用自己设置了 `NSApplication.Appearance`，读到的就是应用的选择。Mxui 只设置窗口、弹出层和消息框的外观，所以 `RequestedThemeVariant` 不影响读数。

### 鸿蒙

应用设置了自己的主题之后，系统会把这个选择当作应用的颜色模式报告，框架会把两者分开。在 API 24 之前，应用使用自己的主题期间收不到系统的变化，读到的可能是之前的系统主题。

## 原生控件怎样跟随

`RequestedThemeVariant` 是 `Default` 时，原生控件跟随系统。设为 `Light` 或 `Dark` 时：

| 平台 | 做法 | 限制 |
|---|---|---|
| WinForms | 用 .NET 的 `Application.SetColorMode` 在深色和经典模式之间切换 | 深色需要 Windows 11，高对比度下不生效；效果取决于 Win32 控件本身 |
| WinUI | 设置窗口内容根元素的 `RequestedTheme` | 回到 `Default` 时恢复根元素原来的值 |
| 浏览器 | 设置文档根元素的 CSS `color-scheme`，`Default` 时是 `light dark` | 不改变应用写死的颜色，保留局部的 CSS 设置；应用停止时恢复原值 |
| GTK 3、GTK 4 | 选择对应的浅色或深色 GTK 主题，并设置颜色偏好 | Linux 上没有安装对应的主题时用 GTK 自带的 Adwaita |
| Android | 更新窗口、按钮、文本和输入框的默认外观 | 不包括第三方控件、自定义宿主主题、ActionBar 和系统栏，见 [Android 原生主题同步](android-native-theme-sync.md) |
| iOS | 设置窗口内容、弹出层和消息框的界面样式 | 只有使用系统语义颜色的内容会变 |
| macOS | 设置窗口、弹出层和消息框的外观 | 窗口背景是纯色或渐变时，按背景的明暗决定窗口的外观，优先于应用主题 |
| 鸿蒙（预览） | 设置标题栏、消息框等系统绘制的部分，以及文本和输入框的默认颜色 | 应用跟随系统时，`resources/dark` 下没有任何资源，系统绘制的部分就一直是浅色 |

- 应用明确设置的颜色优先，不会被主题覆盖。
- 视图也有 `RequestedThemeVariant`，可以只改变一个区域，它优先于应用的设置。
- WinForms 的 `SystemColorMode.System` 不会在运行中跟随系统变化，框架在每次变化时重新设置明确的模式。限制见 [Microsoft 的说明](https://learn.microsoft.com/dotnet/api/system.windows.forms.application.setcolormode?view=windowsdesktop-10.0)。
- 环境变量 `GTK_THEME` 会强制 GTK 使用指定的主题。检查应用的浅色和深色切换时要去掉它。
- WinForms 的 GDI+ 渲染后端只能画单色的 emoji，浅色和深色主题都一样。需要彩色 emoji 时，使用 Direct2D 或 Skia GPU。

### 原生控件和自绘控件

自绘控件的模板使用动态资源时，会随应用主题更新；写死的颜色不会改变。资源的写法见 [ThemeDictionaries](drawing-resource-includes-and-theme-dictionaries.md)。

原生控件保留平台的外观，只跟随浅色和深色。自绘控件的样式、模板和配色（例如 Ant Design 主题）不作用于原生控件。原生视图上的 `Resources` 和 `Styles` 用来查找资源，不会改变原生控件的样子。

## 不提供的能力

| 能力 | 原因 |
|---|---|
| 高对比度作为一种主题值 | 它不是深浅的一种。对比度偏好用 `app.GetSystemUiPreferences()` 读取 |
| 系统强调色 | 各平台的形式完全不同，没有共同的含义 |
| 区分“没有偏好”和“选了浅色” | 应用没有办法根据这个区别做不同的事 |

## 给平台实现者

```csharp
public interface ISystemThemeProvider
{
    bool IsSupported { get; }
    SystemTheme? GetCurrentTheme();   // null = 读不出来，不抛异常
    void StartWatching();
    void StopWatching();              // 可以重复调用
    event EventHandler<ThemeChangedEventArgs>? Changed;
}
```

- 用 `UseSystemTheme<T>()` 注册。平台入口（如 `UseGTK()`）已经注册了自己的实现。没有注册时 `IsSupported` 是 `false`，`GetCurrentTheme()` 返回 `null`。
- `StartWatching` 和 `StopWatching` 由 Core 按订阅情况调用。没有通知能力的平台用空方法。
- **不要缓存上一次的结果**。没有人订阅时不监听，缓存会一直给出过期的值。
- GTK 应用注册 `MicroSugar.Mxui.GTK` 或 `MicroSugar.Mxui.GTK4` 里的 `SystemThemeProvider`，不要直接注册 `MicroSugar.Mxui.PortalTheme` 里的那一个：它只读取桌面门户，不处理 Windows，也不参考 GTK 主题。它在 `Mxui.Dbus.SystemTheme` 工程里，使用支持 NativeAOT 的 `Tmds.DBus.Protocol`。
- Windows 的监听必须在应用线程上开始和停止，并且晚于 DPI 初始化。
- 浏览器的 `prefers-color-scheme` 查询可以一直保留。用来监视屏幕缩放的 `resolution` 查询不同，每次变化后都要换一个新的。
- iOS 没有全局的主题通知，只能由视图控制器的 `TraitCollectionDidChange` 得知。框架在根视图控制器下加了一个空的子控制器来接收它。iOS 17 的 `UITraitChangeObservable` 高于框架支持的最低系统版本，所以没有使用。
- macOS 用 `FindBestMatch` 判断深浅，不要直接比较外观的名称：打开高对比度之后，名称会不同。
