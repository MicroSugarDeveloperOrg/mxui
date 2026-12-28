# 剪贴板的平台能力对比

应用通过 `app.Clipboard`（`IClipboardProvider`）读写系统剪贴板。本文说明各平台支持哪些操作。HTML、RTF、自定义 MIME 格式和拖放的用法见[统一数据传输](data-transfer.md)。

## 1. 各平台支持的操作

图例：`✅` 支持，`❌` 不支持。

| 平台 | 平台 API | 文本 | 读图片 | 写图片 | 变化通知 | 多格式数据 | 读文件 | 写文件 |
|---|---|---|---|---|---|---|---|---|
| WinForms | `System.Windows.Forms.Clipboard` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| WinUI 3 | `Windows.ApplicationModel.DataTransfer.Clipboard` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Wasm | `navigator.clipboard` | ✅ | ✅ | ✅ | ❌ | ✅ | ✅ | ❌ |
| GTK3 | `Gtk.Clipboard`（CLIPBOARD 选区） | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| GTK4 | `Gdk.Clipboard` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| Android | `ClipboardManager` | ✅ | ❌ | ✅ | ✅ | ✅ | ✅ | ✅ |
| iOS | `UIPasteboard` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| macOS | `NSPasteboard` | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| HarmonyOS | `@ohos.pasteboard`，由宿主提供 | ✅ | ✅ | ✅ | ❌ | ✅ | ✅ | ✅ |

平台注册方法（例如 `UseWinForms()`）已经注册剪贴板。单独注册时使用 `UseClipboard<T>()`。没有注册时 `app.Clipboard` 不是 `null`，`IsSupported` 为 `false`，读取返回 `null`，写入返回 `false`。

## 2. 查询能力

用 `app.Clipboard.GetCapabilities()` 查询，它返回 `ClipboardCapabilities`：

- `ReadText`、`WriteText`、`ReadImage`、`WriteImage`、`ChangedNotification`
- `ReadData`、`WriteData`、`ReadFiles`、`WriteFiles`
- `WriteRichTextAsHtml`：富文本以纯文本和 HTML 两种格式写出

`IsImageSupported` 只有在图片能读也能写时才为 `true`，所以 Android 返回 `false`，但 `WriteImage` 可用。

能力只表示平台实现了这个操作，不表示已经取得权限，也不表示剪贴板中有这种内容。自定义的剪贴板实现可以用 `IClipboardCapabilitiesProvider` 报告更细的能力；没有实现时按 `IsTextSupported`、`IsImageSupported` 和 `IsChangedNotificationSupported` 推断。

一次写入多种内容（例如文字和图片）使用 `app.Clipboard.AsContent()`。先检查 `SupportsCombinedWrite`：GTK3、GTK4 和 HarmonyOS 不支持；Wasm 只支持数据加图片，在使用浏览器原生文本命令的 Windows WebKit 上不支持。

## 3. 使用规则

- **读写不抛出异常**。剪贴板被占用、没有权限或没有内容时，写入返回 `false`，读取返回 `null`。
- **在 UI 线程调用**。各平台的剪贴板都不允许并发访问。Wasm 的操作本身是异步的。
- `SetTextAsync(null)` 总是返回 `false`，不会清空剪贴板。清空使用 `app.Clipboard.AsContent().ClearAsync()`；GTK3、GTK4、Wasm、HarmonyOS 和 API 28 以下的 Android 返回 `Unsupported`。
- 框架不改换行符。Windows 通常是 CRLF，Unix 通常是 LF。
- `Changed` 只说明剪贴板变过，多次复制可能合并成一次通知。它可能在任意线程触发，读写前先回到 UI 线程。
- 有订阅者时框架才开始监听，最后一个订阅者退订后停止，所以不用时要退订。

## 4. 平台差异

- **WinForms**：用一个只接收消息的窗口监听 `WM_CLIPBOARDUPDATE`。空字符串不会写入，返回 `false`。
- **Wasm**：浏览器没有剪贴板变化事件。页面不是 HTTPS、用户没有授权或没有用户操作时，读写会失败。
- **GTK3**：读取文本和图片时会等待提供内容的程序，期间界面线程被占用。没有 alpha 通道的图片按不透明读取。
- **GTK4**：读取的图片解码后不能超过 64 MiB。变化通知来自 GDK 的 `changed` 信号，其他程序的修改能否及时通知取决于显示后端。
- **Android**：图片通过只读的 `content://` 地址写出。Android 10 起，只有前台应用能收到变化通知。
- **iOS**：iOS 14 起，读取其他应用写入的内容时系统会提示用户。只有应用处于活动状态时才收到变化通知。
- **macOS**：系统没有变化通知，框架每 500 毫秒检查一次 `ChangeCount`。
- **HarmonyOS**：没有 `ohos.permission.READ_PASTEBOARD` 权限的应用，要在用户点击系统粘贴按钮后才能读取。用户操作后立即读取而被拒绝时，框架会显示这个按钮，点击后继续读取。把 `HarmonyOSClipboard.AllowPastePrompt` 设为 `false` 可以让读取直接失败。

## 5. 扩展平台实现时

- 自定义实现的构造函数不要访问剪贴板，也不要开始监听。框架在 `Build()` 时创建实例，这时 GTK 和 AppKit 还没有初始化。监听放在 `StartWatching` 和 `StopWatching` 中，两者都要能重复调用。
- **Wasm**：`JSMarshalAs<JSType.Promise<...>>` 可以返回 `bool` 和 `string`，但源生成器不支持对象数组，所以读图片返回 JSON 字符串，像素用 base64 编码。
- **GTK3 写图片**：用 `gdk_pixbuf_new` 创建 Pixbuf 再写入像素，由 Pixbuf 持有数据。不要用 `new_from_data`，它要求外部缓冲区比 Pixbuf 存活更久。每行字节数要读取 `rowstride`，不能按宽度乘 4 计算。
- `gdk_pixbuf_*` 函数在独立的 gdk-pixbuf 库中，不在 `libgdk-3` 中。声明到错误的库时会抛出 `EntryPointNotFoundException`。
