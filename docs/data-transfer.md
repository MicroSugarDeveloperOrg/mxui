# 剪贴板和拖放的多格式数据

`DataTransferPackage` 把同一份内容的多种格式放在一起，例如一段文字的纯文本、HTML 和应用自己的格式。剪贴板、系统拖放和应用内拖放都使用它。

相关内容：文件见[文件和 URI 导入](file-uri-import.md)，把内容拖到其他窗口见[系统拖出与拖拽预览](system-drag-source.md)。

## 读写剪贴板

```csharp
var data = DataTransferPackage.Empty
    .WithText("订单 42")
    .WithText("<b>订单 42</b>", DataTransferPackage.Html)
    .WithBytes("application/vnd.example.order", orderBytes);
bool written = await app.Clipboard.SetDataAsync(data);
var read = await app.Clipboard.GetDataAsync(new[] {
    DataTransferPackage.Html, "application/vnd.example.order", DataTransferPackage.Text
});
```

- 一个包表示**一个项目的多种格式**，不是多个互不相关的条目。
- 格式名是不带参数的 MIME，统一小写。文本用 UTF-8，二进制原样传输。
- 最多 32 种格式，合计 16 MiB。包是不可变的。
- 没有某种格式时返回 `null`，与零字节的内容不同。
- 在 UI 线程上调用，用 `CancellationToken` 取消。
- 剪贴板被占用、没有权限、不支持或没有内容时，返回 `false` 或 `null`。

写入失败时不会悄悄改成只写纯文本。只支持文本的旧 Provider，在包里有 `text/plain` 时仍会写入文本，可以用能力位 `ReadData` 和 `WriteData` 区分。这两个能力位表示有读写通道，不保证系统允许每一种格式。macOS 的清空和写入是两步，写入失败时原来的内容可能已经丢失。

拖放中，`DragData.Data` 就是这样一个包，`Text` 对应其中的 `text/plain`。`Files` 单独使用。`Payload` 只用于应用内传递对象引用，不会序列化。

自定义剪贴板实现可以选择支持 `IClipboardDataProvider`，它不改变 `IClipboardProvider` 和 `ITextClipboard` 的必需成员。

## 控件支持的格式

`DrawingNodeEditor` 和 `DrawingInkCanvas` 在 [mxui-extensions](https://github.com/MicroSugarDeveloperOrg/mxui-extensions) 中。

| 控件 | 复制出的格式 | 粘贴 |
| --- | --- | --- |
| `DrawingTextBox` 富文本模式 | 纯文本、HTML、RTF、`application/vnd.mxui.richtext+xml` | 依次尝试框架富文本、HTML、RTF、纯文本；一次粘贴对应一次撤销 |
| `DrawingTextBox` 纯文本模式 | 纯文本 | 只接收纯文本。密码不能复制和拖入，可以粘贴纯文本 |
| 可选择的 `DrawingTextBlock` | 选中的纯文本，有富文本时附带其格式 | 只读 |
| `DrawingNodeEditor` | 节点标题、`application/vnd.mxui.flow+xml` | 选中的节点和它们之间的连线，重新生成 ID，可撤销 |
| `DrawingInkCanvas` | 笔迹摘要、`application/vnd.mxui.ink+xml` | 笔画样式及压力、倾斜、旋转、时间戳，重新生成 ID，可撤销 |

三个可编辑控件都有 `CopyAsync`、`CutAsync`、`PasteAsync`、`CreateTransferData`、`InsertTransferData` 和 C、X、V 快捷键。

- 只读时可以复制，不能剪切、粘贴和拖入。
- 输入框遵守 `AcceptsReturn`，单行时去掉换行，保留文字格式。
- 超过文档容量时拒绝修改，不会只插入一部分。
- 剪切在系统写入成功后才删除选区。等待期间焦点、选区或文档变了，或控件已移除，原来的请求失效。
- 不会从标题或摘要还原节点和笔迹。

自己的控件实现 `IDrawingDataTransferSource` 和 `IDrawingDataTransferTarget` 即可加入，`DrawingScene` 负责命中和坐标换算。更换控件模板不影响这些功能。

## 场景内拖放

同一场景内按住修饰键拖动复制，需要显式启用：

```csharp
var scene = new DrawingScene {
    SelectionDragModifiers = MicroSugar.Mxui.Input.ModifierKeys.Alt
};
// 默认 null：不占用任何现有选择、节点移动、笔迹书写手势。
// 应用也可在 PointerPressed 的隧道阶段（AddHandler(..., DrawingRoutingStrategy.Tunnel)）中以场景坐标调用 scene.BeginDataDrag(press)。
```

先选择内容，再按住修饰键拖动，移动超过 4 DIP 后开始，松手时放下。按 Esc、失去捕获或焦点、源控件被移除时取消。拖动只复制，不删除源内容。业务已有自己的手势时，用 `CreateDragData` 取得数据。

注册了系统拖出后，改用各平台自己的手势阈值，并且可以拖到其他窗口。

## 富文本的格式范围

框架自己的格式保存文字、候选字体、字号、粗体、斜体和颜色。它不包含字体文件，目标应用要自己注册相同的字体。HTML 和 RTF 只转换框架支持的文字样式：

- **HTML**：段落、换行、常用的粗体斜体标签，以及字体、字号、字重和颜色。带透明度的十六进制颜色按 CSS 的 RGBA 顺序，与框架其他地方的 ARGB 不同。其他样式忽略。
- **RTF**：字体和颜色表、字号、粗体、斜体、段落、换行、制表符、转义字符、Unicode `\u` 和 Windows-1252。其他代码页会被拒绝，包里有其他有效格式时改用那些格式。
- RTF 没有透明度，HTML 不能携带框架的嵌入字体，所以两者可能丢失部分格式。
- 段内图片、复杂段落样式、表格和内联对象不转换。在同一个应用内复制粘贴带内联对象的文字时，对象会还原。

安全方面：HTML 只作为数据解析，跳过 `script`、`style`、`object`、`iframe`、`head`，不执行代码，不访问外部资源；XML 禁用 DTD；各格式都有长度和嵌套限制。首选格式损坏时，改用包里的下一种有效格式。

## 平台差异

| 平台 | 剪贴板 | 系统拖入 |
| --- | --- | --- |
| WinForms | 文本、标准 HTML、RTF；自定义 MIME 用原始流 | 标准和自定义格式，保留文件路径 |
| WinUI | 文本、HTML、RTF；自定义 MIME 用随机访问流 | 异步读取多种格式 |
| GTK3 | 多个 target，异步读取 | 源提供且已注册的 MIME |
| GTK4 | 多个内容提供者合成一个，异步读取 | 多种 MIME，保留文本和文件 |
| Android | 文本和 HTML；其他格式放在 Intent 的附加数据里 | 文本、HTML 和显式的 MIME，不需要在 Activity 中转发 |
| iOS | 标准的 HTML、RTF、文本类型 | 异步读取需要的格式 |
| macOS | 标准类型和自定义字节类型 | 已注册的类型，保留文件 |
| Wasm | 标准的纯文本、HTML、PNG，以及带 `web ` 前缀的自定义格式 | 拖放时的字符串数据和文件 |

### 接收自定义格式

GTK3、GTK4、iOS 和 macOS 只接收注册过的格式。默认包含纯文本、HTML、RTF、Markdown、URI 列表和框架的文档格式。其他格式通过 `DragDropProvider` 的构造参数添加：

```csharp
// 例如 GTK；保留框架默认格式，再增加业务格式。
builder.UseDragDrop(() => new MicroSugar.Mxui.GTK.DragDropProvider(
    DataTransferFormats.Default.Concat(new[] { "application/vnd.example.order" })));
```

Apple 平台的自定义类型名是 `com.microsugar.mxui.mime.` 加 MIME 的 UTF-8 十六进制表示。

### Android

自定义格式不是 Android 的通用标准，双方都要使用 `com.microsugar.mxui.DATA_TRANSFER` Intent，以 MIME 为键保存原始 `byte[]`。写入总量最多 512 KiB。框架不会自动申请 URI 的读取权限，也不会执行 Intent。

### 浏览器

- 需要安全上下文、用户操作和剪贴板权限。
- 自定义格式要求浏览器支持 `web ` 前缀，不能假设其他浏览器或原生应用能识别。
- 包里有浏览器不支持的格式时，整次写入返回 `false`，不会只写一部分。只需要标准格式时，先用 `.Select(new[] { DataTransferPackage.Text, DataTransferPackage.Html })` 选出来再写入。
- 浏览器的拖放只传字符串。二进制内容请用支持自定义格式的剪贴板，或作为文件传输。

GTK 和 Apple 平台在读取过程中发现剪贴板内容已更换时，放弃这次读取，不会混合两份内容。

## 不支持

- 剪贴板中多个互相独立的项目
- 带图片的富文本互通

## 参考

- [Microsoft CF_HTML 字节偏移](https://learn.microsoft.com/zh-cn/windows/win32/dataxchg/html-clipboard-format)
- [WinRT 自定义 DataPackage 数据](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.datatransfer.datapackage.setdata)
- [GDK Clipboard](https://docs.gtk.org/gdk4/class.Clipboard.html)、[GDK ContentProvider union](https://docs.gtk.org/gdk4/ctor.ContentProvider.new_union.html)
- [浏览器 web custom formats](https://developer.chrome.com/blog/web-custom-formats-for-the-async-clipboard-api/)
