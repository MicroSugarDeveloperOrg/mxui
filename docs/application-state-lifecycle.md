# 应用前后台、激活与挂起恢复

应用可以查询并监听自己是否可见、是否处于激活状态、是否被挂起。各平台能提供的信息不同，
使用前先看 `Capabilities`，或查下面的平台矩阵。

## 使用入口和语义

```csharp
var state = app.GetApplicationState(); // IMxuiApplication 也可用
var capabilities = state.Capabilities;
var current = state.Current;
state.Changed += OnStateChanged;
// 使用者结束监听时：state.Changed -= OnStateChanged;
```

`MxuiApplication.ApplicationState` 返回同一个对象。自定义的 `IMxuiApplication` 没有实现可选的
`IApplicationStateHost` 时，扩展方法返回 None/Unknown，不启动 native 监听。
它不替代应用启停、窗口登记、退出策略和窗口的 Activated/Deactivated 事件。

三个维度独立，不能用一个布尔值互相推导：

| 维度 | 状态 | 含义 |
| --- | --- | --- |
| Visibility | Unknown / Foreground / Background | OS/宿主观察到的应用可见性，不是某个窗口的焦点 |
| Activity | Unknown / Active / Inactive | 应用是否处于可交互激活状态；桌面窗口切换不等于进入后台 |
| Execution | Unknown / Running / Suspended | 有确切运行/挂起通知的宿主状态；移动端进入后台不能直接标成 Suspended |

`ApplicationStateCapabilities` 的位分别为 Visibility、Activity、Suspension。
不支持的维度与运行租期外的 Current 均为 Unknown。None 不等于 Inactive，Unknown 不等于退出。
Current 是当前租期内最后观察值，不是在调用时轮询所有 OS 状态。Changed 含 Previous/Current，
缓存去重；启用后取得的首个非 Unknown 基线也可以触发事件。停止将缓存恢复 Unknown，但不再
发送状态事件。能力表示通知类型可用，不保证每次 OS 变化或最终退出都会有回调。

## 分层与监听租期

- 平台通过可选的 `IApplicationStateLifeCycle.ApplicationStateSource` 提供状态；没有另外的
  ApplicationBuilder 状态 Provider，应用入口也不需要转发平台专属事件。
- `IApplicationStateSource` 是桥/宿主接入面，不是应用使用面的第二个监听入口；应用应订阅
  `app.ApplicationState`，不要直接启停 LifeCycle 的源，避免与 Core 所有的租期冲突。
- 构造及 Build 不启动 native 监听。平台 OnStarting 成功后、app.OnStarting 前开启；该服务
  在整个 Run 租期持续跟踪，即使没有订阅者也保留准确的 Current。它不同于剪贴板/显示器等
  按订阅或显式需求启动的服务，不能简单套用其“无订阅停止”规则。
- 启动拒绝、创建失败、异常、blocking 关闭及 hosted 关闭入口同步退订；失败清理不覆盖启动
  原异常。Core 不 Dispose 借用的 Source，平台只释放这次租期自己取得的观察者/回调/句柄钩子。
- Source 和门面的启停、装配、事件遵循平台 UI 线程；没有给任意工作线程增加访问 UI 的权利。
  租期版本拒绝过期回调；去重不阻止真实恢复通知。运行中不能替换 LifeCycle。
- 应用订阅者分别调用；异常交 app.OnError，不能穿过 JNI/ObjC/JS/WndProc 边界。直接误订阅
  Source 的异常由基类隔离并写 Trace，不代替 app.OnError。
- Source 的 StartCore 应先完成 native 注册，最后发布初始快照；初始事件允许同步停止，发布后
  不能继续取得资源。StopCore 必须清理部分启动取得的资源；基类缓存/版本门禁不能替平台解绑。
- Background/Inactive/Suspended 不触发应用关闭，也不自动停用 Clipboard/Displays/Render
  时钟。需要在后台暂停渲染时，由应用根据状态自行处理。

## 平台矩阵

| 平台 | 可见性 | 应用激活 | 执行/挂起 | 事实来源及限制 |
| --- | --- | --- | --- | --- |
| Android | 支持 | 支持 | Unknown | 注册 Application.ActivityLifecycleCallbacks，按所有观察到的 started/resumed Activity 实例聚合，不靠单个 MainActivity.OnPause；同一 UI 消息轮次合并切换，非固定延时轮询 |
| iOS | 支持 | 支持 | Unknown | UIApplication.ApplicationState 初始查询与 UIApplication 四个应用级通知，汇总 scene 状态；没有将后台通知冒充真正挂起 |
| macOS | Unknown | 支持 | Unknown | NSApplication.Active 与应用级激活/失活通知，不用某个 NSWindow 的 key 状态替代应用状态 |
| WinForms | Unknown | 支持 | Unknown | 主宿主句柄的 WM_ACTIVATEAPP；起始前台 HWND 所属进程查询；NativeWindow 钩子处理句柄重建且保留原 WndProc/DPI 路径，不用 Form.LostFocus |
| Wasm | 支持 | 支持 | 支持但有范围 | document.visibilityState、窗口 focus/blur；BFCache persisted pagehide/pageshow，以及支持引擎的 freeze/resume；页面隐藏仍可为 Running，网页级而非全 OS 应用状态 |
| GTK3 | Unknown | 支持 | Unknown | 聚合所有 GTK 顶级窗口的 is-active，含原生对话框；map/destroy/焦点通知在主循环边界合并，不使用最近激活窗口作为事实 |
| GTK4 | Unknown | 支持 | Unknown | 同样聚合顶级窗口；另监听 toplevel GListModel 的 items-changed（GTK4 没有 Widget::destroy）；不改变 DPI 模式 |
| WinUI | Unknown | 支持 | Unknown | 主宿主 HWND 的 WM_ACTIVATEAPP，起始按前台 HWND 的进程查询；subclass 保留原消息处理；不以 LostFocus/最小化冒充后台或挂起 |
| HarmonyOS | 支持 | 支持 | Unknown | UIAbility 的前台/后台通知；任一窗口有焦点即为 Active |

Android 在 OnCreate 启动的入口自动注册，不需修改每个 Activity；初次 OnStart 前 Current
可以是 Unknown。若自定义宿主晚注册，不能倒推已经发生的所有 Activity 状态，直到后续回调
才有观察值；聚合只覆盖当前注册租期观察到的 Activity，不是系统进程重要性/CPU 暂停查询。
一个 UI 消息轮次合并只能去掉同轮次抖动，不保证任意跨轮次 Activity 切换无中间状态。
Android handler 队列属于这次租期，退出时移除排队工作并拒绝旧回调。

Wasm Suspended 表示文档的 BFCache/可观察 freeze 生命周期，不保证浏览器/OS 冻结都有事件。
非 persisted pagehide 由 OnDocumentDiscard 做最终清理，不完成挂起的 Main Task，也不因
beforeunload 或仅切到其他标签页关闭应用。JS 注册失败/停止移除整组监听，无新 RAF/计时轮询。

依据：[Android Activity 回调](https://developer.android.com/reference/android/app/Application.ActivityLifecycleCallbacks)、
[Activity 状态](https://developer.android.com/guide/components/activities/activity-lifecycle)、
[UIApplication 状态](https://developer.apple.com/documentation/uikit/uiapplication/applicationstate)、
[UIKit scene 迁移与应用级通知](https://developer.apple.com/documentation/uikit/transitioning-to-the-uikit-scene-based-life-cycle)、
[WM_ACTIVATEAPP](https://learn.microsoft.com/en-us/windows/win32/winmsg/wm-activateapp)、
[GTK is-active](https://docs.gtk.org/gtk4/property.Window.is-active.html)、
[GTK 顶级窗口集合](https://docs.gtk.org/gtk4/type_func.Window.get_toplevels.html)、
[浏览器 Page Lifecycle](https://developer.chrome.com/docs/web-platform/page-lifecycle-api)。

## 不支持的功能

- GTK3、GTK4、WinUI、WinForms 和 macOS 不提供应用可见性与挂起通知。
- 不支持 OS 挂起时的异步延迟处理（deferral）、低内存通知和后台任务。
- 不自动保存或恢复业务状态，也不自动暂停渲染。
- 系统结束进程或移动端关闭应用时，不保证有最终退出通知。

系统的减少动画、高对比度等偏好见 [系统 UI 偏好](system-ui-preferences.md)。
