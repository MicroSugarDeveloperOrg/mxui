# 平台入口的职责

本文说明平台入口（`Program`、`Activity`、`AppDelegate` 等）里应该写什么，哪些事情由平台桥负责。

应用构建、Use 注册、绘制模式选择和自己的启动参数属于应用。窗口输入、平台结果转发和公共生命周期由平台桥处理，应用不需要手动转发。框架不替应用选择软件、GPU 或 Skia 绘制。

## 各平台的分工

| 平台 | 平台桥负责 | 入口保留的内容 |
| --- | --- | --- |
| Android | 可选基类 `MxuiActivity`：键盘、返回键、文件选择和权限结果、`CurrentActivity` 登记，以及所属主窗口的销毁。系统主题由应用的配置监听处理，不依赖 Activity。 | Activity 属性、`OnCreate` 中的应用构建、按 Intent 选择模式。使用 3D 时还有 Pause／Resume／显示刷新／GPU 资源释放。 |
| iOS | 可选基类 `MxuiApplicationDelegate`：公共 `Window` 属性、托盘的前后台通知和终止回调。 | `Register` 属性、`FinishedLaunching` 中的应用构建、模式选择。 |
| macOS | `ApplicationLifeCycle` 和 `WindowHandler` 处理 NSApplication 循环和公共窗口事件。应用没有自己的 delegate 时，框架安装 `MxuiApplicationDelegate` 提供程序坞菜单；自定义 delegate 可以把 `applicationDockMenu:` 转给它的 `DockMenu()`。 | 平台主入口、应用构建与模式选择。 |
| WinForms | `WindowHandler` 的消息过滤器处理窗口键盘，`ApplicationLifeCycle` 处理消息循环和关闭，系统主题在服务中。 | STA 可执行入口、启动选项、Use 注册。 |
| WinUI | `WindowHandler` 路由键盘，`ApplicationLifeCycle` 管理窗口关闭和宿主退出，主题服务自行订阅。 | XAML `Application` 激活入口、应用构建。 |
| GTK3／GTK4 | 窗口 Handler 连接按键、关闭、显示等信号，`ApplicationLifeCycle` 管理循环及主题。 | 主线程入口、运行参数、宿主和后端的显式注册。 |
| Wasm | 框架的 Handler 和 JS 模块处理 DOM 事件，`ApplicationLifeCycle` 注册 pagehide 和应用关闭。 | 浏览器启动、显式后端选择。 |

桌面和浏览器没有需要继承的入口基类。

## Android：MxuiActivity

- **结果分流**：先调用 Android 原生的结果回调，再交给 Mxui 的请求路由。Mxui 没有消费的请求进入 `OnUnhandledActivityResult`／`OnUnhandledRequestPermissionsResult`，在这里处理应用自己的请求。
- **键盘**：框架先处理，未处理时交给原生。
- **返回键**：先询问框架，未被处理时执行系统默认的返回。
- **销毁**：只结束该 Activity 对应的 Mxui 窗口，不等于进程退出。顺序为 Mxui 关闭、`OnDestroying()`、原生 Activity 销毁，前面的步骤抛错时仍执行后续清理。宿主自有资源在 `OnDestroying()` 中释放。
- **重入**：关闭回调在调用前取出，不会重复执行。清理按窗口和 Activity 的引用身份进行，回调中创建的新实例不会被旧实例清空。

已有其他 Activity 基类的宿主不必继承它，可以调用公开的转发 API，例如在 `DispatchKeyEvent` 中调用 `AndroidKeyNotifications.OnDispatchKeyEvent`。

## iOS：MxuiApplicationDelegate

- 订阅 `UIApplication.DidEnterBackgroundNotification` 和 `WillEnterForegroundNotification`，不依赖新版 UIKit 弃用的 AppDelegate 前后台回调。`Dispose` 时解除订阅。
- 进入后台不等于关闭。
- `WillTerminate` 只执行一次关闭回调，`OnStopping` 抛出异常时仍执行 `OnStopped`。替换过的窗口按引用身份保护。
- iOS 强杀后台应用时不保证调用 `WillTerminate`。
- 这个基类面向单窗口应用，不管理多 Scene 会话。

需要其他 AppDelegate 基类的应用可以继续手动转发。
