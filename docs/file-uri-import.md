# 文件和 URI 导入

用户可能通过文件对话框、剪贴板或系统拖放把文件交给应用。Mxui 把这些来源统一成 `ImportedFile`，由 `FileImportService` 负责应用审核、读取上限和授权恢复。反方向的发布文件到剪贴板、把文件拖出应用，也在本文说明。

这些功能与绘制模式无关，软件和 GPU 模式的行为相同。

## 使用

平台入口的 `Use…` 已包含剪贴板和拖放。导入策略在共享的 Application 里配置：

```csharp
protected override void OnConfigureApplication(ApplicationBuilder builder)
{
    builder.UseFileImports(options => {
        options.MaximumBytesPerFile = 64 * 1024 * 1024;
        // 可选：应用统一审核所有来源，不仅审核 URI。
        options.AuthorizeReadAsync = (file, token) => ReviewImportAsync(file, token);
        // 可选：只解析经过上面批准的本机 file: URI，默认拒绝网络路径。
        options.UriResolver = new LocalFileImportUriResolver();
    });
}

using var files = await app.Clipboard.GetFileImportsAsync(cancellationToken);
if (files is { Files.Count: > 0 }) {
    using var read = await app.GetFileImports().OpenReadAsync(files.Files[0], cancellationToken);
    if (read.Status == FileImportStatus.Success) {
        // read.Stream 是调用方拥有的受预算约束的只读流。
        await ConsumeAsync(read.Stream!, cancellationToken);
    }
}
```

`ReviewImportAsync` 和 `ConsumeAsync` 是应用自己的审核界面和解析代码。框架不会弹出审核对话框。每个应用有独立的导入服务，也可以直接构造 `FileImportService`。

## 主要类型

| 类型 | 作用 |
| --- | --- |
| `ImportedFile` | 一个文件：显示名、可选的绝对 URI 或本地路径、MIME、长度和读取通道 |
| `FileImportBatch` | 一组文件，最多 128 项。拥有句柄，不预读内容 |
| `FileImportService` | 审核、解析 URI、限制大小、打开和复制流、恢复和撤销授权 |
| `FileImportLease` | 平台临时授权的共享租约，最后一个所有者或读取流释放时清理一次 |
| `IClipboardFileImportProvider` | 剪贴板的可选文件读取能力。没有它时只能得到 `text/uri-list` 中的信息 |
| `IFileImportUriResolver` | 可选的 URI 读取扩展，只在应用批准后调用 |

`HasReadAccess` 表示有读取通道，**不保证系统权限一直有效**。内容在真正打开时才读取。

## 读取

`OpenReadAsync` 用状态表示结果，系统拒绝访问不会抛出异常：

`Success`、`Denied`、`Revoked`、`NotFound`、`Unsupported`、`Canceled`、`TooLarge`、`Failed`

- 每个文件默认最多 64 MiB。实际读取时始终检查，长度未知也不能绕过。
- 返回的流只读、不能定位。需要随机访问时，先复制到自己的内存或临时文件。
- 取消不能强行中断系统的读取。系统稍后返回的流会被自动关闭。
- `CopyToAsync` 边读边写，不释放目标流，失败时可能留下部分内容。需要原子提交时，写到临时位置，或使用 `PickedFile.SaveAtomicallyAsync`。

### 句柄的所有权

- `Retain()` 得到一个独立的句柄。
- `Dispose()` 使该句柄不能再打开文件，已经返回的流仍可使用。
- `Revoke()` 使所有副本都不能再打开文件，已有的流由调用者关闭。它不撤销系统权限，见[长期授权](#长期授权)。

## 接收拖放

`DrawingScene.FileImportCommand` 是可绑定的 `ICommand`，参数是 `FileImportBatch`，`CanExecute` 参与判断是否接受。也可以用 `FileImportRequested` 事件：

```csharp
scene.FileImportRequested += async (_, args) => {
    using var owned = args.Files.Retain(); // 必须在第一次 await 之前保留
    args.Handled = true;
    try {
        foreach (var file in owned.Files) {
            using var read = await imports.OpenReadAsync(file, pageCancellation);
            if (read.Stream is not null) await ConsumeAsync(read.Stream, pageCancellation);
        }
    }
    catch (OperationCanceledException) { }
    // 应用还须处理自己的解析／提交错误，不能让 async void 事件异常逃逸。
};
```

`Position` 是场景的 DIP 坐标，`Handled` 表示应用已经处理。

**事件结束后原来的句柄会释放**，所以异步处理必须先 `Retain()`，离开页面时取消工作并释放。

直接处理拖放数据时，用 `FileImportBatch.FromDrop(args.Data)` 取得文件，它会合并并去重 URI 列表。读取 `DragFile` 时先检查 `CanOpenReadAsync` 再用 `OpenReadAsync`；`CanOpenRead` 只表示同步读取可用。即使有 `Path`，也不要绕过它直接用 `File.Open`。

文件不会自动转成节点、笔迹或富文本文档，文件夹也不会自动展开。要枚举目录，使用 `PickedFile.StorageAccess.Directory`。

## URI

`TransferUriList` 处理 `text/uri-list`，`DataTransferPackage.WithUris` 生成同样的格式。

- 最多 128 项，总长 65,536 字符，名称最多 4096 字符。支持 CRLF、LF、注释和 Unicode，结果去重。
- 不接受相对路径、磁盘路径、控制字符、带用户信息的 URI，以及 `javascript`、`data`、`about`。

**有 URI 不等于有读取权限**。只有 URI 的文件，要同时配置 `AuthorizeReadAsync` 和 `UriResolver` 才能读取，只配置解析器仍返回 `Denied`。框架不会自动下载 HTTP 地址、打开浏览器或执行 Android 的 Intent。

- `LocalFileImportUriResolver` 默认拒绝 UNC 和网络位置。它不是沙箱，目录限制要在审核或解析器中自己实现。
- 自定义的网络解析器要在发出请求之前审核重定向。返回的资源 URI 必须与批准的 URI 相同，否则被拒绝。

Linux 的 GTK 用 `text/uri-list` 传递文件列表，由剪贴板或拖放得到的本地文件可以直接读取，仍受系统权限和应用审核约束。`FileImportBatch.FromUris` 和其他平台自定义的 URI 数据只有信息，没有读取权限。

## 平台差异

### 剪贴板和拖入

| 平台 | 来源 | 授权 |
| --- | --- | --- |
| WinForms | 文件列表、虚拟文件；URI 列表只有信息 | 本地文件；书签只记录路径 |
| WinUI | `StorageFile`、链接和 URI 列表；没有路径的 `StorageFile` 也能读 | 只读的 `FutureAccessList` 书签，可以单独撤销 |
| GTK3、GTK4 | URI 列表；GTK4 还有文件列表。保留远程 URI 的信息 | 本地文件；书签只记录路径 |
| Android | `content://` URI，通过 `ContentResolver` 读取 | 拖入的临时权限只对这一次有效；剪贴板权限由系统管理，Activity 销毁后可能失效 |
| iOS | 文件、URL 和拖放项目 | 每次打开时进入安全作用域，流关闭时退出；书签只读 |
| macOS | URL、Finder 文件和承诺文件 | 同 iOS |
| Wasm | 剪贴板中的非文本 Blob，拖入的 `File` 和 `Blob` | 需要浏览器权限和用户操作；每次最多读 64 KiB，不预读整个文件 |

### 虚拟文件和临时文件

有些来源没有本地路径，例如邮件附件或尚未生成的文件：

- WinForms 从剪贴板和拖放中读取 Windows 的虚拟文件，macOS 接收承诺文件，iOS 接收临时文件。这些内容要在系统回调结束前复制成独立副本。
- WinUI、Android 和 Wasm 直接读取，不需要路径。Android 在来源提供类型化的流时也能读取。
- GTK 没有统一的承诺文件接口，不支持。

Windows 和 Apple 的临时文件最多 128 个，单个 64 MiB，一批共 256 MiB。超出或失败时清理整批，不会把部分结果当成完整的一批。

编写平台适配时，用 `VirtualFileImport.Capture` 把临时流复制成 `ImportedFile`，源流仍归调用者。副本没有 `LocalPath` 和 URI，也不能创建书签。

## 发布和拖出文件

```csharp
using var source = ImportedFile.FromPickedFile(pickedFile);
using var snapshot = await FileExportBatch.CreateAsync(app.GetFileImports(),
    new[] { source }, maximumTotalBytes: 256 * 1024 * 1024, cancellationToken: token);
if (app.Clipboard.CanPublishFiles())
    await app.Clipboard.SetFilesAsync(snapshot, token);
// app.Clipboard 成功后另持一个应用级租约，页面可释放自己的 snapshot。
```

`FileExportBatch.CreateAsync` 先把文件复制成快照，再交给系统，源文件不会被修改或删除。文件已经在磁盘上、不需要快照时，用 `FileExportBatch.FromPaths` 直接按路径发布文件和文件夹；接收方读取之前不要移动或删除它们，Android 和 iOS 不能这样发布文件夹。

- 总大小默认最多 256 MiB，1 到 128 项。仍受应用审核和单个文件大小的限制。
- 内容由应用生成时，使用 `ImportedFile(openReadAsync: ...)`，准备快照时才调用。
- 同名文件放在不同的子目录。文件名不能包含路径，也不能是 Windows 的设备名。
- 最后一个租约释放后删除快照。其他进程仍锁定文件时，不保证能删除。

剪贴板会保留最近一次发布的快照，直到应用写入其他内容、更换 Provider 或停止。直接调用平台 Provider 时要自己保留快照。**应用退出后，剪贴板里的文件不保证还能读取**，需要长期使用的文件请保存到固定位置。

要在拖动选区时附带文件，设置场景的 `SystemDragFilesFactory`，返回准备好的快照，默认是 `null`。拖动的条件见[系统拖出与拖拽预览](system-drag-source.md)。拖动结束只表示系统接受了操作，不保证接收方已复制完，请继续保留快照。

| 平台 | 实现 |
| --- | --- |
| WinForms | 文件列表；拖出时同时保留其他格式 |
| WinUI | `StorageItems`，复制操作 |
| GTK3、GTK4 | `text/uri-list`，与其他格式一起提供 |
| macOS | URL；拖出时每个文件一个拖动项 |
| iOS | `NSItemProvider` 的文件表示 |
| Android | 只读的 `content://` URI 和临时读取授权，不需要在 Activity 里转发 |
| Wasm | 只支持拖出，与其他格式合计最多 16 MiB、128 项，能否被接收取决于浏览器。不能把文件发布到剪贴板，`CanPublishFiles` 和 `SetFilesAsync` 返回 `false` |

## 授权失效后恢复

```csharp
builder.UseFileImports(options => {
    options.ReauthorizeReadAsync = async (request, token) => {
        // 显式提示用户重新选择；返回一个新拥有的 ImportedFile，取消返回 null。
        return await PickReplacementAsync(request.File.Name, token);
    };
});

using var recovery = await app.GetFileImports().RecoverReadAccessAsync(
    oldFile, FileImportStatus.Revoked, token);
if (recovery.Status == FileImportStatus.Success) {
    // recovery.Read 是已经通过应用审核的新流，可直接读取；不要重复打开。
    ReplaceDocumentFile(recovery.File!.Retain());
}
```

- 只有 `Denied`、`Revoked`、`NotFound` 可以恢复，其他状态和没有配置回调时返回 `Unsupported`。
- 每次调用最多让用户选择一次，不会循环请求。
- 新文件要再次通过审核和大小限制。成功结果拥有文件和第一个流，要保存文件请先 `Retain()`。
- 旧句柄和旧书签不变。需要时重新创建书签，再替换应用保存的记录。

## 长期授权

`ImportedFile.FromPickedFile` 沿用文件对话框的读取和书签能力。

- `PersistReadAccessAsync` 只在应用调用时创建书签，不支持或被系统拒绝时返回 `null`。即使同时取消，只要系统授权已经成功，仍返回书签，以便之后撤销。
- 书签只能在创建它的平台上恢复，失效后返回 `null`。桌面的路径书签只记录路径，不增加权限。
- `RevokePersistentAccessAsync` 撤销系统授权：Android 释放该 URI 的持久读取权限，保留写入权限；WinUI 移除对应的 `FutureAccessList` 项；Apple 和本地路径没有可以单独撤销的授权，不支持。

**Android 的读取授权由整个应用共享**，撤销后使用同一 URI 的其他文档也要重新授权。

只取消当前导入用 `file.Revoke()`。要取消长期权限，先撤销系统授权，再删除应用保存的书签；只删除书签不会撤销系统授权。

## 不支持

- 跨应用移动文件，即对方确认后删除源文件
- 剪贴板中多个互相独立的项目
- 自动递归目录
- 桌面环境私有的文件传输协议

## 示例

RenderSample 的“高级 / 平台服务”页面演示剪贴板导入、拖入、生成并发布文件、拖出，以及撤销后重新选择。

## 参考

- [Android 拖放临时授权](https://developer.android.com/develop/ui/views/touch-and-input/drag-drop/multi-window)
- [WinRT StorageItems 读取](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.datatransfer.datapackageview.getstorageitemsasync)
- [Apple 临时文件表示](https://developer.apple.com/documentation/foundation/nsitemprovider/loadinplacefilerepresentation(forTypeIdentifier:completionHandler:))
