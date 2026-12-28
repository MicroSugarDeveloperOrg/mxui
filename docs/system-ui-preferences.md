# 系统 UI 偏好

应用可以查询用户在系统里设置的对比度、减少动画、文字大小和强制颜色，并在它们改变时收到通知。查询本身不会改变控件的字体、颜色或动画。深色和浅色主题是另一项服务。

要让自绘控件自动遵守这些偏好，在构建应用时调用 `UseDrawingUiPreferences`。不调用就不会改变字体、颜色和动画。

## 使用

各平台的 `Use…` 入口已经注册了对应的 Provider。需要单独注册时：

```csharp
// WinForms 入口示例；builder 为既有 ApplicationBuilder。
builder.UseSystemUiPreferences<MicroSugar.Mxui.WinForms.SystemUiPreferencesProvider>();

// IMxuiApplication 的可选统一查询；在应用运行后读取。
var preferences = app.GetSystemUiPreferences();
var snapshot = preferences.Current;
if (snapshot.ReducedMotion == true)
{
    // 应用/样式系统自行选择简化过渡的策略；未知值不当作明确关闭。
}
```

- `Current` 是最近一次观察到的值，读取时不访问系统。没有订阅事件时也会持续更新。
- `Changed` 携带 `Previous` 和 `Current`。**它可能来自后台线程**，修改控件前用 `app.Dispatcher.Invoke` 或 `InvokeAsync` 切换到 UI 线程，并确认控件仍在使用。用完后自己退订。
- `Refresh` 请求重新读取，要在 UI 线程上调用。异步的来源先返回缓存，完成后通过 `Changed` 通知。读取失败时抛出异常。
- `Capabilities` 表示能查询哪些字段，`NotificationCapabilities` 表示哪些字段能通知变化。有能力不代表当前一定读得到值。浏览器的能力在应用启动后才能确定。
- 应用启动前和停止后，或者没有注册 Provider 时，返回未知值。

## 快照

| 字段 | 值 | 说明 |
| --- | --- | --- |
| `Contrast` | `Unknown`、`NoPreference`、`More`、`Less`、`Custom` | `NoPreference` 是已知没有特别偏好，与 `Unknown` 不同 |
| `ForcedColors` | `bool?` | 强制颜色模式。Windows 高对比度会同时报告 `More` 和 `true`；Apple 的“增强对比度”不算强制颜色 |
| `ReducedMotion` | `bool?` | 是否减少动画 |
| `TextScaleFactor` | 正数或 `null` | 系统的文字倍率 |
| `TextSizeCategory` | 字符串或 `null` | iOS 动态字体的类别标识。不是显示名称，也不能换算成倍率 |

**未知不等于“关闭”“正常”或 1 倍**。框架不会用窗口 DPI、`devicePixelRatio`、浏览器缩放或 GTK 的字体 DPI 代替这些值。

- Android 的 `ReducedMotion` 依据系统的动画时长设置是否为零。省电造成的动画停用不算，也不保证覆盖厂商自己的动画开关。
- 从 Android 14 起，字体缩放不是线性的，不要直接用字号乘以 `TextScaleFactor`，应使用平台的字号 API。

## 平台差异

| 平台 | 能查询的字段 | 说明 |
| --- | --- | --- |
| WinForms | `Contrast`、`ReducedMotion`、`ForcedColors` | |
| WinUI | `Contrast`、`ReducedMotion`、`TextScaleFactor`、`ForcedColors` | Windows 10 build 19041 之前，动画设置的变化不通知 |
| Android | `TextScaleFactor`、`ReducedMotion`；API 34 起有 `Contrast` | |
| iOS | `Contrast`、`ReducedMotion`、`TextSizeCategory` | 应用激活时重新读取 |
| macOS | `Contrast`、`ReducedMotion` | 应用激活时重新读取 |
| Wasm | `Contrast`、`ReducedMotion`、`ForcedColors` | 取决于浏览器支持的媒体查询；能查询但不能监听时，`NotificationCapabilities` 不包含该字段 |
| GTK3、GTK4（Windows） | `Contrast`、`ReducedMotion`、`ForcedColors` | |
| GTK3、GTK4（Linux） | `Contrast`、`ReducedMotion` | 来自 XDG 桌面门户的设置；门户没有提供时为未知，门户重启后重新查询 |

不支持强调色、粗体文本、降低透明度和强制颜色的调色板。

## 自定义 Provider

实现 `ISystemUiPreferencesProvider`，或继承 `SystemUiPreferencesProviderBase`，它负责缓存、去重和忽略停止后的旧回调。

- 构造和 `Build` 期间不要访问原生资源，平台启动完成后才会开始观察。
- 观察持续到应用停止，与有没有订阅者无关。
- 启动到一半失败时撤销已有的监听，并保留原来的异常。停止要能重复调用，停止失败不影响其他服务。
- 原生回调中的读取异常交给 `OnCallbackError`（默认写入 Trace），保留上一个值，不要抛回原生代码。
- Provider 归注册方所有，框架不会替它调用 `Dispose`。

应用类通过可选的 `ISystemUiPreferencesHost` 提供这项服务，`MxuiApplication` 已经实现。没有实现它的 `IMxuiApplication` 也可以调用 `GetSystemUiPreferences()`，得到的都是未知值。

**在 WinUI 上不要订阅 `AccessibilitySettings.HighContrastChanged`**：没有主窗口时会抛出 `COMException (0x80070490)`。框架改用 Win32 的查询和广播监听，不依赖 XAML 窗口。WinUI 的 [ThemeSettings](https://learn.microsoft.com/en-us/windows/windows-app-sdk/api/winrt/microsoft.ui.system.themesettings?view=windows-app-sdk-1.8) 需要 `WindowId`，而这项服务在主窗口创建之前启动，所以没有使用它。

共享的实现在 `Source/Shared/ProjectGTKPlatformServicesShared` 和 `Source/Shared/ProjectWindowsUiPreferencesShared`。

## 参考

- [Win32 系统参数](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)
- [WinUI 动画通知版本](https://learn.microsoft.com/en-us/uwp/api/windows.ui.viewmanagement.uisettings.animationsenabledchanged?view=winrt-26100)
- [Android 对比度](https://developer.android.com/reference/android/app/UiModeManager)、[Android 14 非线性字体缩放](https://developer.android.com/about/versions/14/features)
- [UIKit 偏好通知](https://developer.apple.com/documentation/uikit/notification-names)
- [macOS workspace 通知](https://developer.apple.com/documentation/appkit/nsworkspace/accessibilitydisplayoptionsdidchangenotification)
- [CSS Media Queries 5](https://drafts.csswg.org/mediaqueries-5/)
