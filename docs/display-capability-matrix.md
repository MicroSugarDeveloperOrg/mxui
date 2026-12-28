# 显示器的平台能力对比

本文说明如何查询显示器、如何知道窗口换到了另一块屏，以及各平台的差别。

## 1. 两组 API

| 范围 | 成员 | 回答的问题 |
| --- | --- | --- |
| 整个应用 | `IMxuiApplication.Displays`（`IDisplayProvider`） | 有几块屏，某个坐标在哪块屏上，显示器配置有没有变化 |
| 一个窗口 | `IWindow.GetCurrentDisplay()`、`IWindow.CurrentDisplayChanged` | 这个窗口在哪块屏上，有没有换屏 |

显示器属于操作系统，与应用有没有窗口无关。多个窗口可以在不同的屏上，所以换屏是每个窗口自己的事件。

```csharp
if (app.Displays is { IsSupported: true } displays)
{
    foreach (var display in displays.GetAllDisplays())
        Console.WriteLine($"{display.Id} {display.Bounds} {display.Density}");
}

window.CurrentDisplayChanged += (_, e) =>
    Console.WriteLine($"{e.Previous.Id} -> {e.Display.Id}");
```

平台注册方法（例如 `UseWinForms()`）已经注册显示器服务。单独注册时使用 `UseDisplays<T>()`。

### `IDisplayProvider`

| 成员 | 说明 |
| --- | --- |
| `IsSupported` | 是否注册了平台实现。为 `false` 时列表总是空的，不表示没有显示器 |
| `GetAllDisplays()` | 所有显示器。主屏不一定排第一，用 `Display.IsPrimary` 判断。每次都查询系统，**不要缓存结果** |
| `FromPoint(x, y)` | 逻辑坐标所在的屏。包含左边和上边，不包含右边和下边。没有命中时返回 `null` |
| `Changed` | 显示器配置变了。收到后重新调用 `GetAllDisplays()`，**不要按 `DisplayChangeKind` 决定逻辑**，因为各平台给出的信息不同 |
| `StartWatching()`、`StopWatching()` | 有人订阅 `Changed` 时框架自动调用，应用不用调用 |

### `Display`

| 成员 | 说明 |
| --- | --- |
| `Id` | 用来比较和去重的字符串，见[第 4 节](#4-display-的标识) |
| `IsPrimary` | 是否主屏。平台没有主屏信息时，所有屏都是 `false` |
| `Bounds` | 整块屏的矩形，逻辑像素（DIP） |
| `WorkArea` | 扣除任务栏等之后的矩形。平台不提供时为 `null` |
| `EffectiveWorkArea` | `WorkArea`，没有时使用 `Bounds` |
| `Density` | 系统缩放，150% 时为 1.5 |
| `Name`、`RefreshRateHz` | 名称和刷新率，平台不提供时为 `null` |

`Display` 是查询那一刻的快照，不会自己更新。

## 2. 换屏不是配置变化

把窗口拖到另一块屏时，显示器配置没有变，所以 `Displays.Changed` **不会触发**。要知道窗口换屏，订阅 `IWindow.CurrentDisplayChanged`。

框架在窗口位置变化时重新查询所在的屏，并按以下规则决定是否触发事件：

1. 查不到当前屏时不触发，也不改变记录。
2. 第一次查到时只记录，不触发。
3. `Display.Id` 相同时不触发，所以在同一块屏内拖动没有事件。
4. 原来的屏已经不存在时不触发。这种情况由 `Displays.Changed` 通知。

所以事件中的 `Display` 和 `Previous` 都不是 `null`。`GetCurrentDisplay()` 在平台查不到时返回 `null`。

`IWindow` 没有 `OnCurrentDisplayChanged` 方法。平台处理器只调用 `OnLocationChanged`，由框架判断是否换屏。

## 3. 平台支持

### 显示器列表和配置变化

| 平台 | 主屏 | 工作区 | 配置变化的来源 | `DisplayChangeKind` |
| --- | --- | --- | --- | --- |
| WinForms | 有 | 有 | `SystemEvents.DisplaySettingsChanged` | `Unknown` |
| WinUI | 有 | 有 | `DisplayArea.CreateWatcher()` | `Added`、`Removed`、`Configuration`，带显示器 ID |
| GTK3 | 有 | 有 | `Gdk.Display` 和 `Gdk.Screen` 的显示器信号 | `Added`、`Removed`、`Unknown` |
| GTK4 | 只有 Windows | 只有 Windows | 显示器列表的 `items-changed` 和每块屏的属性变化 | `Added`、`Removed`、`Configuration`、`Unknown` |
| macOS | 有 | 有 | `NSApplication.DidChangeScreenParametersNotification` | `Unknown` |
| iOS | 有 | 无 | `UIScreen` 的连接、断开和模式变化通知 | `Unknown` |
| Android | 有 | 无 | `DisplayManager.RegisterDisplayListener` | `Added`、`Removed`、`Configuration`，带显示器 ID |
| Wasm | 当前屏 | 有 | `matchMedia` | `Unknown` |
| HarmonyOS | 默认屏 | 与整块屏相同 | 没有通知 | 不触发 |

Wasm 和 HarmonyOS 只返回一块屏。平台不能监听变化时，`Changed` 不触发，也不抛出异常，查询仍然可用。

iOS 和 Android 的可用区域属于窗口，不属于屏幕，所以没有 `WorkArea`。

### 窗口所在的屏

| 平台 | 查询方法 | 换屏通知 |
| --- | --- | --- |
| WinForms | `Screen.FromControl` | 窗口的 `LocationChanged` |
| WinUI | `DisplayArea.GetFromWindowId` | `AppWindow.Changed` 的位置变化 |
| GTK3 | `GetMonitorAtWindow` | X11 使用 `configure-event`，Windows 使用 GDK 消息过滤器 |
| GTK4 | `Gdk.Display.GetMonitorAtSurface` | `Gdk.Surface` 的 `enter-monitor`、`leave-monitor`、布局和缩放变化 |
| macOS | `NSWindow.Screen` | 窗口移动通知 |
| iOS、Android、Wasm、HarmonyOS | 当前屏或默认屏 | 不触发 |

移动端和浏览器没有把窗口拖到另一块屏的操作，所以没有换屏通知。

## 4. `Display` 的标识

`Id` 只保证在同一次运行中可以比较。**不要保存到配置文件，也不要解析它的内容**。

| 平台 | `Id` 的内容 |
| --- | --- |
| WinForms | 设备名，例如 `\\.\DISPLAY1` |
| WinUI | `DisplayArea` 的 ID |
| GTK3 | 枚举序号，插拔显示器后可能对应另一块屏 |
| GTK4 | 接口名（connector），没有时使用 `gdk:` 加对象标识 |
| macOS | `NSScreenNumber`，没有时使用序号 |
| iOS | 序号 |
| Android | `DisplayId` |
| Wasm | `0` |
| HarmonyOS | 列表中是 `ohos-default`；`GetCurrentDisplay()` 返回 `ohos-window-` 加窗口 ID，两者不能互相比较 |

## 5. 坐标和缩放

所有坐标和尺寸都是逻辑像素（DIP）。物理像素等于逻辑像素乘以 `Density`。

每块屏的逻辑坐标按**它自己**的缩放换算。几块屏的缩放不同时，它们的逻辑矩形可能重叠，也可能有空隙。例如副屏的物理左边界是 2560，缩放为 175%，逻辑左边界就是 1462.86。所以：

- 在窗口所在的那块屏内计算位置是准确的，例如居中或避开任务栏。
- 不要用逻辑矩形拼出整个虚拟桌面。

iOS、macOS 和 Wasm 的原生坐标就是逻辑单位。WinForms、WinUI、Android 和 HarmonyOS 由平台处理器从物理像素换算。

GTK 报告的显示器几何是“应用像素”，与 DIP 还差一层换算，两步都不能省：

```text
DIP = 应用像素 × GTK 缩放 ÷ 系统缩放
```

`Density` 是系统缩放，不是 GTK 的整数 `scale-factor`。

## 6. GTK 的限制

### GTK3

GTK3 在 Windows 上移动窗口时不发送 `configure-event`。处理器用 GDK 过滤器接收 `WM_MOVE`、`WM_WINDOWPOSCHANGED`、`WM_EXITSIZEMOVE` 和 `WM_DPICHANGED`，再用 `Gtk.Window.GetPosition()` 查询位置。不要读取消息中的 `WINDOWPOS`，它是物理像素，而处理器其他部分使用应用像素。

Wayland 没有窗口在屏幕上的位置，所以不会因为移动窗口而触发换屏通知。

### GTK4

- 没有公开的窗口位置 API，设置 `IWindow.X` 和 `IWindow.Y` 没有效果。`Gtk.Window.GetBounds` 是无障碍接口的方法，返回的不是窗口位置。
- GDK 没有通用的主屏和工作区 API。Windows 上由处理器查询 Win32，其他系统上 `IsPrimary` 为 `false`，`WorkArea` 为 `null`。
- Windows 上使用系统缩放，不按显示器分别缩放，所以每块屏的 `Density` 都相同。其他系统使用 GDK 的坐标。
