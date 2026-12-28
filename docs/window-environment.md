# 窗口环境查询与通知

`window.GetWindowEnvironment()` 告诉应用一个窗口的内容范围、安全区、可见区域和软键盘遮挡，并在变化时通知。它只提供事实和坐标换算，不会改变布局。

如果只是想让内容避开底部的软键盘，用自绘控件 `DrawingInputPaneAvoidance` 包住内容即可。它不会重复扣除安全区，也不会重复扣除平台已经调整过的内容范围。

## 使用

```csharp
var environment = window.GetWindowEnvironment(); // UI 线程，按需开始观察
var snapshot = environment.Current;              // 缓存，不执行原生查询
Rect? overlap = snapshot.GetContentOcclusion();

void EnvironmentChanged(object? sender, WindowEnvironmentChangedEventArgs args)
{
    var contentOverlap = args.Current.GetContentOcclusion();
    // 根据产品策略处理；null 时不能假定“无遮挡”。不要再扣安全区。
}
environment.Changed += EnvironmentChanged;
// view/页面退出时：environment.Changed -= EnvironmentChanged;
// 明确需要重读时（UI 线程）：environment.Refresh();
```

- 调用和事件都在窗口所属的 UI 线程上。
- `Changed` 携带 `Previous` 和 `Current`。值相同时不通知，一个订阅者抛出异常不影响其他订阅者。
- `Refresh()` 查询失败时抛出异常，之后可以重试。平台自动通知失败时记录诊断，快照回到未知。
- 页面要自己退订。观察一直持续到窗口关闭、解绑或释放。
- 没有实现 `IWindowEnvironmentHost` 的自定义 `IWindow` 也可以调用，得到的快照始终是未知。

## 快照

| 字段 | 含义 |
| --- | --- |
| `WindowBounds` | 原生窗口的客户表面；桌面平台不提供 |
| `ContentBounds` | 内容的范围，已经扣除平台处理过的安全区或标题栏 |
| `SafeAreaInsets` | 平台报告的安全区，不是要再加一次的 Padding |
| `VisibleBounds` | 当前可见的区域；浏览器中会随缩放、平移、键盘变化 |
| `InputPaneOcclusion` | 软键盘与窗口重叠的矩形；零矩形表示已知没有重叠 |
| `IsInputPaneVisible` | 平台可靠报告的软键盘可见状态 |
| `InputPaneOcclusionCount`、`GetInputPaneOcclusion(i)` | 键盘分成几块时，每一块的矩形；`InputPaneOcclusion` 是它们的外框 |
| `LayoutFeatures` | 折叠屏的折痕、分隔和遮挡区域；空列表表示已知没有 |

**`null` 表示未知或不支持**，不能当成零边距或“没有键盘”。快照不接受非有限的坐标、负尺寸、负安全区和相加后溢出的坐标。

坐标都相对本窗口的客户表面，使用逻辑单位：桌面 DIP、Apple pt、Android dp、Wasm CSS px。它们不是屏幕坐标，也不是显示器的工作区。

两个换算方法：

- `GetContentOcclusion()` 把键盘遮挡换算到内容坐标，不会再扣一次安全区。平台已经缩小内容区、键盘落在它外面时，结果是零重叠。
- `GetVisibleContentBounds()` 把可见区域换算到内容坐标。

**不要把遮挡矩形的高度直接当作底部边距**。浮动键盘可能只遮住中间一块，分离键盘也不能用一个包围矩形准确表示。

框架不会根据这些值自动修改 `ClientWidth`、`ClientHeight`、`Content`、`Padding` 或滚动位置，也不会自动滚动到有焦点的元素。安全区布局仍由 iOS 和 Android 的平台桥处理。

## 平台差异

| 平台 | 提供的内容 |
| --- | --- |
| WinForms、WinUI | `ContentBounds`、尺寸变化通知和触摸键盘 |
| GTK3、GTK4、macOS | `ContentBounds` 和尺寸变化通知；安全区、`WindowBounds`、`VisibleBounds`、键盘字段未知 |
| iOS | 窗口范围、安全区和软键盘；第一次收到可靠的键盘通知之前，键盘字段未知 |
| Android | 内容范围、安全区；API 30 及以上提供软键盘，更低版本不从系统栏边距推断键盘 |
| Wasm | 布局视口、可见视口和内容范围；不把可见视口缩小当作键盘出现。浏览器提供虚拟键盘接口时报告键盘，否则键盘字段未知；安全区未知 |

- Android API 30 及以上，浮动键盘可能报告可见但底部边距为零，这时遮挡仍是未知。
- iOS 对分离键盘等无法观察的形态不保证精确的遮挡。
- 浏览器没有 `visualViewport` 时 `VisibleBounds` 未知，布局视口仍可查询。

## 生命周期

- 第一次取得窗口环境时才开始观察，不使用就没有额外的键盘或视口监听。
- 重复 `Refresh()` 不会增加订阅。平台视图更换后自动重新观察，旧的回调不再生效。
- 窗口关闭时，快照在公共 `Closed` 事件之前变为未知。取消关闭不会停止观察，窗口再次显示后重新开始。隐藏或失焦不算关闭。

## 参考

- [Android WindowInsets](https://developer.android.com/reference/android/view/WindowInsets)
- [UIKit 键盘 frame 坐标](https://developer.apple.com/documentation/uikit/uiresponder/keyboarddidchangeframenotification)
- [CSSOM View / VisualViewport](https://www.w3.org/TR/cssom-view/#the-visualviewport-interface)
