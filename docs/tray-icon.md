# 应用级托盘图标

托盘图标属于应用而不是窗口。重写 `MxuiApplication.OnCreatingTray()` 并返回一个 `ITrayIcon`。
主窗口隐藏后托盘图标仍然保留，应用结束时由框架释放。

```csharp
using MicroSugar.Mxui;
using MicroSugar.Mxui.Input;

protected override ITrayIcon? OnCreatingTray()
{
    var window = MainView as IWindow;
    var tray = new TrayIcon
    {
        Icon = ImageSource.FromFile("assets/app.png"),
        ToolTip = "My application",
    };

    tray.Menu.Items.Add(new TrayMenuItem("显示窗口", new Command(() => window?.Show())));
    if (!OperatingSystem.IsIOS())
    {
        tray.Menu.Items.Add(new TrayMenuSeparator());
        tray.Menu.Items.Add(new TrayMenuItem("退出", new Command(() => window?.Close())));
    }
    return tray;
}
```

`TrayIcon` 的 `Icon`、`ToolTip` 和 `IsVisible` 是可绑定属性。菜单项的 `Text`、
`IsEnabled`、`IsChecked`、子项集合和 `ICommand.CanExecuteChanged` 变化会自动通知平台刷新。

## 平台差异

### 桌面

- **WinForms**：`Mxui.WinForms` 使用 `NotifyIcon`。图标支持 ICO，也支持 PNG、JPEG 等可由
  `System.Drawing.Image` 读取的格式。
- **WinUI**：`Mxui.WinUI` 通过 Windows Shell 注册通知区域图标，用 WinRT 解码
  ICO、PNG、JPEG 等图像。图标和菜单都由 WinUI 的消息循环处理。直接访问 WinUI
  `TrayIconHandler.PlatformView` 的调用方会获得 `WinUITrayIcon`。
- **macOS**：`Mxui.macOS` 使用 `NSStatusItem`。
- **Linux GTK3 / GTK4**：两个桥共用 `Mxui.Dbus.StatusNotifier`，导出
  `org.kde.StatusNotifierItem` 和 `com.canonical.dbusmenu` 服务。

Linux 的 `ImageSource.Path`、`FromBytes` 与 `FromStream` 都会产生 `IconPixmap`。像素以
StatusNotifier 要求的 ARGB32 顺序导出，路径图标还会同时提供 `IconName` 与 `IconThemePath`。

### Android

Android 将 `ITrayIcon` 映射为常驻通知：点击通知触发 `Activated`，最多三个顶层可执行菜单项
显示为通知操作按钮；含子菜单的项不映射为按钮。Android 13 及以上首次显示时会请求
`POST_NOTIFICATIONS` 权限，拒绝后不会发布通知。若应用自行重写了 Activity 的
`OnRequestPermissionsResult`，请调用 `AndroidTrayNotifications.OnRequestPermissionsResult(requestCode)`；
它会在用户授权后立即重新发布通知。通知正文使用直达 Activity 的 `PendingIntent`。
继承 `MxuiActivity` 时，这些转发都已经完成。自己的宿主要在 `OnNewIntent` 中调用
`AndroidTrayNotifications.OnActivityIntent(intent)`，并在 `OnResume` 时转发当前的 `Intent`，覆盖任务被系统重建的情况。
示例中的「退出」会关闭主 Activity、释放托盘并清除通知。进程可由系统缓存以供下一次启动复用。
[Android 进程和应用生命周期](https://developer.android.com/guide/components/activities/process-lifecycle)

### iOS

iOS 将 `ITrayIcon` 映射为后台本地通知：进入后台时发布，回到前台时撤销；点击通知触发
`Activated`，最多三个顶层可执行菜单项作为以前台方式运行的通知操作。iOS 使用应用图标，
不支持替换为 `TrayIcon.Icon`。若宿主 AppDelegate 自行处理前后台生命周期，请分别转发到
`IOSTrayNotifications.OnApplicationDidEnterBackground()` 和
`IOSTrayNotifications.OnApplicationWillEnterForeground()`。继承 `MxuiApplicationDelegate` 时不需要这样做。
iOS 的应用关闭由系统负责，Sample.iOS 的通知提供「打开主窗口」和「动态状态」。系统若在后台终止进程，
已投递的通知可能保留到下次启动。托盘初始化时会撤销此前进程遗留的框架托盘通知，并保留应用自行发布的
其他通知。[Apple 关于 iOS 应用退出的说明](https://developer.apple.com/library/archive/qa/qa1561/_index.html)

### Wasm

Wasm 将 `ITrayIcon` 映射为浏览器网页通知。浏览器授权后，点击通知会聚焦页面并触发
`Activated`；`TrayIcon.Icon.Path` 用作通知图标。浏览器通知权限通常要求安全上下文，并可能要求
用户手势。菜单项不会显示为通知操作按钮，因为这需要 Service Worker。

## Linux 生命周期与恢复

Linux 后端不会阻止应用启动：没有会话总线或桌面没有 StatusNotifierWatcher 时，它会在后台重试。
连接成功后每五秒查询 Watcher 的 D-Bus 名称所有者；桌面重启 Watcher 导致所有者变化时，后端会在
同一连接上重新注册托盘项。查询失败则释放旧连接并重新建立。

dbusmenu 支持完整布局读取、单项与批量属性读取、单项与批量事件、`AboutToShow`、
`AboutToShowGroup`、`LayoutUpdated` 与 `ItemsPropertiesUpdated`。D-Bus 调用会通过应用的
`IMxuiDispatcher` 回到 UI 线程访问菜单和执行命令。

`Sample.GTK` 和 `Sample.GTK4` 演示了显示和隐藏窗口、动态勾选菜单项和退出命令。
