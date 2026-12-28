# 全局指针能力对比

全局指针服务读取鼠标在屏幕上的位置和按键，不限于应用自己的窗口。各平台能给出的范围、坐标和线程不同，本文逐项对比，并说明原因。基本用法见[框架指南](framework-guide.md#全局指针)。

这项服务只读取状态，不模拟点击或移动，也不记录键盘输入。

## 两个数据来源

`IMxuiApplication.PointerState.Current` 是最近一次的指针快照，`PointerState.Source` 说明它来自哪里：

| | `PointerSource.Event` | `PointerSource.Poll` |
|---|---|---|
| 范围 | 应用窗口内 | 整个系统，取决于平台 |
| 坐标 | 收到事件的视图内的坐标 | 屏幕坐标；浏览器里是视口坐标 |
| 可用平台 | 全部 | `Mode` 不是 `None` 的平台 |
| 来源 | 平台派发的指针事件 | `IMxuiApplication.PointerMonitor` |

- 两个来源互补，不是一好一坏。用坐标之前先看 `Source`，否则分不清是视图内的坐标还是屏幕坐标。
- `Current` 取后到的一份。它可能是几秒前的数据，例如指针离开窗口之后不再有事件。
- `Poll` 这个名字包括定时读取和系统推送两种方式，具体是哪种看 `PointerMonitorMode`。
- `PointerState.HasGlobalReading` 表示是否真的收到过全局读数。平台声明能做（`Mode`）不等于已经收到数据，两者不一致时可以用来排查问题。

## 各平台的能力

`Mode` 有三个值：`None`（做不到）、`Poll`（定时读取）、`GlobalEvent`（系统推送事件）。

| 平台 | `Mode` | 范围 | 坐标 | 读取方式 |
|---|---|---|---|---|
| WinForms | `Poll` | 整个系统 | 物理像素，左上原点 | `Cursor.Position`、`Control.MouseButtons`、`Control.ModifierKeys` |
| WinUI | `Poll` | 整个系统 | 物理像素，左上原点 | Win32 `GetCursorPos`、`GetAsyncKeyState` |
| macOS | `Poll` | 整个系统 | 点，**左下原点，Y 向上** | `NSEvent.CurrentMouseLocation`、`CurrentPressedMouseButtons`、`CurrentModifierFlags` |
| GTK 3（X11、Quartz） | `Poll` | 整个系统 | 应用像素，左上原点 | `gdk_device_get_position`、`gdk_device_get_state` |
| GTK 3（Windows） | `Poll` | 位置是整个系统，按键只限应用自己的窗口 | 应用像素，左上原点 | 同上 |
| GTK 3（Wayland） | `None` | — | — | — |
| 浏览器 | `GlobalEvent` | 页面内 | CSS 像素，视口左上原点 | `document` 上的 `mousemove`、`pointerdown`、`pointerup` |
| GTK 4 | `None` | — | — | — |
| Android | `None` | — | — | — |
| iOS | `None` | — | — | — |
| 鸿蒙（预览） | `None` | — | — | — |

`Mode` 是 `None` 时，`Poll()` 返回 `null`，`IsPointerDown` 返回 `false`，`Changed` 不触发。应用窗口内的指针事件不受影响。

`IsSupported` 和 `Mode` 回答不同的问题：

| `IsSupported` | `Mode` | 含义 |
|---|---|---|
| `false` | `None` | 没有注册实现。平台入口（如 `UseWinForms()`）会自动注册，自己组装应用时用 `UsePointerMonitor<T>()` |
| `true` | `None` | 平台做不到，或者当前会话做不到（GTK 3） |
| `true` | `Poll`、`GlobalEvent` | 可用 |

### 为什么桌面平台用定时读取

Windows 上只有低级鼠标钩子（`SetWindowsHookEx` 加 `WH_MOUSE_LL`）能得到全局的鼠标事件流。框架不用它：

- 安全软件重点检查这类钩子，应用可能被报成可疑程序。
- 钩子回调必须很快返回，卡住会拖慢整个系统的输入。

macOS 可以监听全局鼠标事件，而且不需要辅助功能授权，但也用定时读取，让桌面平台的行为一致。GDK 3 只能查询，不能订阅。

代价是两次读取之间的移动会合并成一次跳变。

### 浏览器

浏览器没有同步读取鼠标的接口，只能监听事件并保存最近一次的数据：

- **先开始监控，`Poll()` 和 `IsPointerDown` 才有结果**。订阅 `Changed` 或调用 `StartWatching()` 都可以。没有监控，或者还没有发生过鼠标事件时，`Poll()` 返回 `null`，`IsPointerDown` 返回 `false`。停止监控会清掉保存的数据。
- 范围是整个页面，包括所有 DOM 元素上方。页面之外读不到。
- 按下和抬起只认鼠标，不包括触摸和笔。

### GTK 3

- **`Mode` 会变，不要保存**。界面工具包启动之前是 `None`，启动之后变成 `Poll`，不会再变回去。换一个会话也可能不同：同一个程序在 X11 上是 `Poll`，在 Wayland 上是 `None`。不要把它写进配置文件。
- Wayland 由环境变量判断：设置了 `GDK_BACKEND` 时看它的值是否包含 `wayland`，否则看有没有 `WAYLAND_DISPLAY`。
- 在 Wayland 桌面上通过 XWayland 运行时，读数不可靠。XWayland 只在指针位于 X 窗口上方时知道位置，指针移到原生 Wayland 窗口上之后，读数就停在旧值。
- 在 Windows 上，GDK 用 `GetKeyboardState` 读取按键，它只反映当前线程已经取走的消息。点击落在别的应用、桌面或任务栏上时，按键是 `None`。Shift、Ctrl、Alt 也一样。位置来自 `GetCursorPos`，不受影响。

### GTK 4

GTK 4 的公开接口给不出屏幕坐标：

- `gdk_device_get_position` 在 GDK 4 里已经没有了。`gdk_device_get_surface_at_position` 返回相对某个表面的坐标，指针在别的应用上方时没有表面，坐标是 `-1`。
- Wayland 有意不向应用提供窗口外的指针位置。桌面门户的 `InputCapture` 面向远程控制软件：它只有事件流，不能查询当前位置，需要用户授权，应用也不能自己启动捕获。
- X11 上可以绕开 GDK，用 `XOpenDisplay` 和 `XQueryPointer` 读取。框架没有采用：没有现成的绑定，只对原生 X11 会话有效，在 XWayland 下不可靠。GDK 自己的 `gdk_x11_display_get_xdisplay` 从 GTK 4.18 起已弃用。

### Android、iOS、鸿蒙

- **Android** 把输入事件投递给当前窗口，没有查询全局指针的接口，普通权限也不能打开它。无障碍服务从 Android 14 起能收到系统级的动作事件，框架不使用：用户必须在系统设置里手动开启它，而这类权限常被恶意程序滥用，用户无法分辨用途。
- **iOS** 没有系统级的指针。`UIPointerInteraction` 和 `UIHoverGestureRecognizer` 只对单个视图有效，触控板和鼠标的输入也只投递给当前应用。
- **鸿蒙** 的应用只收到发给自己的指针事件。

## 持续监控

有人订阅 `Changed`，或者应用调用了 `StartWatching()`，监控就运行。两个条件都不成立时才停止，所以有订阅者时调用 `StopWatching()` 不会停止监控。

- 只在数据有变化时触发 `Changed`，指针静止时没有事件。浏览器是例外，每次鼠标事件都会通知，移动时每帧最多一次。
- `Poll()` 只读一次，不触发 `Changed`，但会更新 `PointerState.Current`。
- 按“可能来自任何线程”处理 `Changed`，更新界面要通过 `IMxuiDispatcher`。

| 平台 | 方式 | 间隔 | `Changed` 所在线程 |
|---|---|---|---|
| WinForms | `System.Windows.Forms.Timer` | 33 毫秒 | 界面线程 |
| WinUI | `System.Timers.Timer` | 33 毫秒 | 线程池 |
| macOS | `System.Timers.Timer`，在主队列上读取 | 33 毫秒 | 界面线程 |
| GTK 3 | GLib 主循环的定时器 | 33 毫秒 | 界面线程 |
| 浏览器 | 事件监听 | 移动时每帧最多一次，按下和抬起立即通知 | 界面线程 |

在 macOS 和 GTK 3 上，从其他线程调用 `Poll()` 或 `IsPointerDown` 会转到界面线程读取，并等待结果。

## 按键查询

`PointerState.Buttons` 只有一个值。同时按下多个键时，它按左、右、中、X1、X2 的顺序给出第一个。要判断某个键是否按着，用 `PointerMonitor.IsPointerDown(MouseButton)`，它逐个判断。

| 平台 | 能查询的键 |
|---|---|
| WinForms、WinUI | 左、右、中、X1、X2 |
| 浏览器 | 左、右、中、X1、X2；要先开始监控 |
| macOS | 左、右、中 |
| GTK 3 | 左、右、中；在 Windows 上只限应用自己的窗口 |
| GTK 4、Android、iOS、鸿蒙 | 都返回 `false` |

- 范围和 `Mode` 一致。返回 `false` 可能是没有按下，也可能是查不到，用 `IsSupported` 和 `Mode` 区分。
- 传入 `MouseButton.None` 返回 `false`，不抛异常。
- 这个方法不更新 `PointerState.Current`。
- WinUI 把 Windows 键报成 `ModifierKeys.Cmd`，WinForms 不报告 Windows 键。

## 屏幕坐标转成视图内坐标

`view.GetCurrentPosition()` 读取一次全局位置，换算成这个视图内的坐标。`view.ToLocal(screenX, screenY)` 换算已有的坐标。结果是逻辑像素，左上原点，Y 向下。

- `ToLocal` 的参数必须是同一平台上 `Poll()` 给出的坐标，不能换成其他来源的坐标。
- 换算不出来时返回 `null`，例如窗口还没有创建，或者 `Mode` 是 `None`。
- **不要自己用 `IWindow.X`、`IWindow.Y` 换算**。它们是窗口外框的位置，和内容区差一个标题栏和边框；macOS 的 Y 方向相反；`Poll()` 的单位在多数桌面平台上也不是逻辑像素。
- `Popup` 里的视图也得到 `null`。弹出层是独立的原生窗口，没有实现这种换算。

在 macOS 上自己把 `Poll()` 的坐标翻转成左上原点时，用主屏的高度，也就是 `NSScreen.Screens` 中 `Frame.Origin` 为 (0,0) 的那一块。不要用 `NSScreen.MainScreen`：它是当前接收键盘输入的窗口所在的屏幕，多屏时会算错。

## 命中测试

命中测试回答“这个坐标落在哪个视图上”：

```csharp
var hit = window.HitTestScreenPoint(screenX, screenY);
bool onMyButton = ReferenceEquals(hit, myButton);
```

- `HitTest(x, y)` 接受视图内的坐标，每个平台都能用。`HitTestScreenPoint(screenX, screenY)` 先换算屏幕坐标，只在 `Mode` 不是 `None` 的平台上有结果。
- 从最上层的子视图开始找。后添加的子视图在上层。
- 容器本身也能被命中，点在容器的空白处返回容器。`Window` 不是指针目标，点在没有内容的客户区返回 `null`。所以要比较是不是同一个对象，不能只看是不是 `null`。
- 边界包括左边和上边，不包括右边和下边，相邻的视图不会同时命中。
- `Margin` 留出的空白不属于视图。滚动容器会计入滚动偏移，滚出可见区的内容不会被命中。

结果只按布局计算，不等于系统会把事件发给谁。它不考虑：

| 不考虑 | 说明 |
|---|---|
| `ClipToBounds` | 各平台的裁剪和命中本来就不一致：iOS 上超出父视图边界的内容看得见但点不到，WinUI 上被裁的区域不能命中 |
| `IsEnabled` | 禁用只影响有没有响应，不影响点在哪里 |
| `IWindow.IsInputTransparent`、`IWindow.Shape` | 由平台决定怎样派发输入 |
| 指针捕获 | 捕获期间事件发给捕获者，与位置无关 |

有两类内容不在查找范围内，需要对它们自己的内容调用 `HitTest`：

- `Popup`：不在窗口的视觉树里。
- `IWindow.TitleBarContent`：它的坐标相对标题栏，和客户区不是同一个坐标系。

## 给平台实现者

实现 `IPointerMonitorProvider`：

- 读不到时返回 `null`，不要用 (0,0) 或近似值代替，也不要抛异常。
- 只在数据变化时触发 `Changed`。不用填写 `PointerState.Source`，由 Core 填写。
- `Mode` 要反映现在能不能读到。GTK 3 在工具包启动之前会加载不到库，或者得到空的 display，这种结果不能缓存，否则 `Mode` 会一直是 `None`。
- `IsPointerDown` 用平台的按键位判断，不要用 `Buttons` 推算。

实现 `IScreenCoordinateMapper`（把屏幕坐标换算成本视图的坐标）：

- 参数和 `Poll()` 用同一个坐标系，返回值是逻辑像素。
- 在窗口这一层实现一次就够。Core 沿 `Parent` 向上找到最近的实现者，再减去中间各层的 `LayoutRect`。最近的实现者返回 `null` 时不再向上找。
- 不要从窗口外框的位置推算内容区。现有实现用的是：

| 平台 | 换算方式 |
|---|---|
| WinForms | `Form.PointToClient`，再换成逻辑像素 |
| WinUI | Win32 `ScreenToClient`，再除以缩放比例。`AppWindow.Position` 是外框位置 |
| macOS | `NSWindow.ConvertPointFromScreen`，再 `NSView.ConvertPointFromView`，最后按 `IsFlipped` 决定是否翻转 Y。点就是逻辑像素，不用缩放 |
| GTK 3 | 减去 `gdk_window_get_origin`，再换成逻辑像素。`gtk_window_get_position` 是外框位置 |
| 浏览器 | 减去 `getViewportRect` 的原点。`getAnchorRect` 加了页面滚动量，是文档坐标，不能用在这里 |

`Mode` 是 `None` 的平台没有屏幕坐标，不需要实现它。平台事件的坐标已经在表面内，直接用 `HitTest`。

其他容易出错的地方：

- **macOS**：`NSEvent` 的三个静态属性都必须在主线程读取，否则抛出 `AppKitThreadAccessException`。`System.Timers.Timer` 会吞掉回调里的异常，表现为读数不再变化，也没有错误信息。
- **GTK 3**：GDK 不是线程安全的，要在界面线程读取。在 Windows 上，系统读不到光标时（例如进程不在用户当前的桌面会话里），GDK 会给出未初始化的坐标，而且可能只有 X 明显不对。框架把超出 ±2²⁴ 的坐标当作读不到。
- **GTK 3 的坐标**：指针位置和 `gdk_window_get_origin` 用同一套坐标，可以直接相减。窗口销毁后，`gdk_window_get_origin` 给出 (0,0) 而不报错，所以先确认窗口已经 realize。设备要用 `gdk_seat_get_pointer` 取得；换成从属设备或键盘设备，输出参数可能没有初始化。
- **GTK 3 的按键位**：第 2 键是中键，第 3 键是右键，与 Win32 的 `VK_RBUTTON`（0x02）、`VK_MBUTTON`（0x04）顺序相反。`GetAsyncKeyState` 要用 `0x8000` 判断是否按下，最低位表示上次调用之后按过。
- **浏览器**：按下和抬起必须立即上报。只监听 `mousemove` 时，点击而不移动，按键状态不会更新。
- **自绘宿主**：一个表面承载多个视图时，系统只报告指针进入了表面。宿主要比较前后两次命中的结果，自己产生各个视图的进入和离开事件。
- `View` 显式实现 `IHitTest`，算法只在 `PointerHitTest` 里。不要在 `View` 上添加公开的 `HitTest` 方法，否则同一个调用会随变量的声明类型走不同的路径。
