# 保存到用户选取的位置

文件对话框以保存模式返回 `PickedFile` 后，用 `SaveAsync` 把内容写到用户选取的位置。对话框的用法见[使用系统文件对话框](file-dialog.md)。

```csharp
var selection = await dialog.ShowAsync(owner); // dialog.Mode = FileDialogMode.Save
if (selection is { IsCanceled: false } && selection.Files[0].CanSave)
{
    using var source = new MemoryStream(Encoding.UTF8.GetBytes("真实内容\n"));
    var result = await selection.Files[0].SaveAsync(source);
    // 检查 Status；Failed 时 Error 保留诊断异常。
}
```

只有保存模式的结果可以写入。`Open` 和 `SelectFolder` 的结果不能写，`CanSave` 为 `false`。

部分平台还提供目录枚举、平台专属的书签（`PersistAsync`）和原子保存（`SaveAtomicallyAsync`），通过可选的 `PickedFile.StorageAccess` 查询。

## 保存的规则

- 从源流的当前位置读到末尾，不要求流可以 Seek。不预读长度，也不重置位置。
- 源流归调用者所有，不会被释放。保存期间不要修改或释放它。
- 错误不会使 Task 抛出异常，而是返回 `Failed` 和 `Error`。只有调用者自己的取消标记被取消时才返回 `Canceled`。
- 同一个对象的多次保存依次进行，取消排队中的保存不影响正在进行的。不同对象指向同一个目标时，不保证互斥。
- `CanSave` 表示有写入能力，不保证授权永久有效。
- **`SaveAsync` 不是原子操作**。开始写入后取消或失败，可能留下空文件或部分内容，不能恢复原来的内容。已经提交的保存或下载请求不能撤回。
- 文件的大小和类型是选取时的快照，写入后不会更新。

| `Status` | 含义 |
| --- | --- |
| `Unsupported` | 不支持写入，源流没有被读取 |
| `Saved` | 文件已写入并关闭。不代表云同步完成，也不保证断电后仍在 |
| `DownloadRequested` | 浏览器已请求下载，无法得知实际路径和是否保存成功 |
| `Canceled` | 调用者取消，已写入的内容不保证回滚 |
| `Failed` | 输入、权限、读写、关闭或下载请求失败，查看 `Error` |

在对话框里取消选取与取消保存是两回事，前者见 `ShowAsync` 的返回值。

## 平台差异

| 平台 | 怎样写入 | 限制 |
| --- | --- | --- |
| WinForms | 按路径创建文件并分块写入 | 不保证原子替换 |
| GTK3 | 本地路径，写法同上 | 没有本地路径的远程位置不能写 |
| GTK4 | 通过 `Gio.File` 写入，不依赖路径 | 远程位置取决于 GIO 后端 |
| WinUI | `StorageFile` 的事务写入，不依赖路径 | 不支持事务的提供者返回 `Failed` |
| Android | 通过 `ContentResolver` 写入 `ACTION_CREATE_DOCUMENT` 返回的 URI，写入前截断 | 当前授权不等于永久权限 |
| macOS | 在安全作用域内，通过 `NSFileCoordinator` 协调写入 | |
| iOS | 先由系统把一个临时的占位文件移动到目标位置，再协调写入 | 选取时系统可能已经创建了目标文件 |
| Wasm | 内容分块放入 Blob，提交后开始下载 | 见下文 |

系统对话框可能在选取时就创建文件，不能假定“只选取、不保存”时磁盘没有变化。iOS 只移动框架自己建的占位文件，不移动用户的文件。

浏览器中：

- `ShowAsync` 不会下载空文件，调用 `SaveAsync` 才开始下载。
- 请在单独的用户操作里保存。先异步准备数据，或连续下载多个文件，都可能被浏览器拦截。
- 数据分块传给浏览器，但 Blob 仍要容纳全部内容，占用的内存随文件增大。

其他平台用固定大小的缓冲复制，不会把整个文件读进内存。

## 参考

- [Android ContentResolver](https://developer.android.com/reference/android/content/ContentResolver)
- [Android SAF](https://developer.android.com/training/data-storage/shared/documents-files)
- [Apple 文件授权与协调](https://developer.apple.com/library/archive/documentation/FileManagement/Conceptual/DocumentPickerProgrammingGuide/AccessingDocuments/AccessingDocuments.html)
