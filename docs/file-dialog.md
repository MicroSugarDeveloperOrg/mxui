# 使用系统文件对话框

应用通过 `IMxuiApplication.FileDialogs` 打开文件、选择文件夹或选择保存位置，通过 `IMxuiApplication.MessageBoxes` 显示系统消息框。所有者窗口按各平台的规则处理。ViewModel 可以注入 `IFileDialogService` 或 `IMessageBoxService`。构建应用时可用 `UseFileDialogs`、`UseMessageBoxes` 替换相应服务。

~~~csharp
var picked = await app.FileDialogs.ShowAsync(new FileDialogOptions
{
    Mode = FileDialogMode.SelectFolder,
    Title = "选择工作目录"
}, owner);

var answer = await app.MessageBoxes.ShowAsync(new MessageBoxOptions
{
    Title = "确认保存",
    Message = "要保存修改吗？",
    Buttons = MessageBoxButtons.YesNoCancel
}, owner);
~~~

文件模式可选 `Open`、`SelectFolder` 和 `Save`。默认服务在 `ShowAsync` 开始时复制过滤器，之后再修改不影响已打开的对话框。首次在 UI 线程查询支持状态时建立缓存；首次从后台线程查询会返回 false，并安排在 UI 线程建立缓存。应用关闭后默认服务返回不可用。

Wasm 中请从点击或键盘等用户输入事件直接调用文件对话框，浏览器需要当前用户激活。默认服务从后台线程发起的文件调用返回 null。桌面和移动端默认服务可将后台调用安排到 UI 线程。应用没有可用 UI 调度器时，后台调用返回 null。

## 直接使用 OpenFileDialog

各平台的 Use… 注册通过视图处理器提供系统对话框，可用 `OpenFileDialog.IsSupported` 检查。

在应用开始接收用户操作后，从 UI 线程调用以下方法，并传入触发操作的显示窗口。

```csharp
using System.Threading.Tasks;
using MicroSugar.Mxui;

public static class FilePicker
{
    public static Task<FileDialogResult?> OpenTextAsync(IVirtualView owner)
        => ShowAsync(owner, FileDialogMode.Open);

    public static Task<FileDialogResult?> PickFolderAsync(IVirtualView owner)
        => ShowAsync(owner, FileDialogMode.SelectFolder);

    public static Task<FileDialogResult?> PickSaveLocationAsync(IVirtualView owner)
        => ShowAsync(owner, FileDialogMode.Save);

    private static async Task<FileDialogResult?> ShowAsync(IVirtualView owner, FileDialogMode mode)
    {
        using var dialog = new OpenFileDialog { Mode = mode };
        if (mode == FileDialogMode.Open)
            dialog.Filters.Add(FileTypeFilter.FromExtensions("Text files", ".txt"));
        if (mode == FileDialogMode.Save)
            dialog.SuggestedFileName = "notes.txt";

        if (!dialog.IsSupported)
            return null;

        return await dialog.ShowAsync(owner);
    }
}
```

空的 `result.Files` 表示用户取消，`null` 表示对话框不可用，或者没有返回结果。
选择成功后从 `result.Files` 获取条目。部分宿主返回内容 URI 或浏览器文件句柄，
因此调用方应使用条目的读取、访问或保存接口。保存模式取得目标后，再通过
`PickedFile.SaveAsync` 写入内容，见[保存到用户选取的位置](picked-file-storage.md)。

## 系统消息框

`MessageBox` 同样通过视图处理器提供。显示前可用 `MessageBox.IsSupported` 检查，
从 `ShowAsync` 获取用户的选择。打开消息框的入口与文件对话框一致。

```csharp
using System.Threading.Tasks;
using MicroSugar.Mxui;

public static class Prompts
{
    public static async Task<MessageBoxResult?> ConfirmAsync(IVirtualView owner)
    {
        using var dialog = new MessageBox
        {
            Title = "Save changes",
            Message = "Save your changes before closing?",
            Buttons = MessageBoxButtons.YesNoCancel
        };
        return dialog.IsSupported ? await dialog.ShowAsync(owner) : null;
    }
}
```

## 单项目 SDK 常量

`mxui.single` 通过 SDK 定义 `MXUI_SINGLE_PROJECT` 和对应的宿主常量，
例如 `MXUI_GTK3`、`MXUI_GTK4`、`MXUI_WINFORMS`。
`MXUI_RENDER_GPU` 标记启用的 GPU 模式，`MXUI_RENDER_SKIA` 标记 Skia 模式，
`MXUI_RENDER_DOM` 标记 Wasm DOM 模式，`MXUI_RENDER_VULKAN` 标记启用的 Vulkan 扩展。
[完整平台与渲染常量表](../Source/Tools/Mxui.Sdk/README.md#目录与宏)

`Window.Width` 和 `Window.Height` 用于设置跨平台窗口尺寸。最终视口由系统与窗口装饰确定。

## GTK3 和 WinForms 启动顺序

GTK3 和 WinForms 的原生消息循环在应用启动回调之后运行。`OnStarting`
和 `OnCreating` 中只能等待无需原生循环即可完成的准备工作。依赖窗口加载、
原生计时器、原生空闲回调或排入原生队列的操作应从 `OnRunning` 启动，
也可以在窗口的 Loaded 或用户操作中执行。

```csharp
using System;
using System.Threading.Tasks;
using MicroSugar.Mxui;

public abstract class AppAfterStartup : MxuiApplication
{
    protected override void OnRunning()
    {
        base.OnRunning();
        _ = RunWhenMessageLoopIsReadyAsync();
    }

    private async Task RunWhenMessageLoopIsReadyAsync()
    {
        try
        {
            await InitializeUsingNativeQueueAsync();
        }
        catch (Exception error)
        {
            OnError(error);
        }
    }

    protected abstract Task InitializeUsingNativeQueueAsync();
}
```

## iOS 与 Android 目录多选

开启 `SelectFolder` 与 `AllowMultiple` 后，先授权父目录，再选择直接子目录。iOS 的列表隐藏文件包、隐藏项和符号链接。Android 的列表只显示 SAF 提供者返回的直接子目录。选择「使用此文件夹」仅返回父目录，第二步返回或取消时结果为空。Android 的系统授权范围覆盖整个父树。

第二步的「使用此文件夹」和「没有子文件夹」来自 `mxui.controls`。应用可在 `UseLocalization` 中覆盖 `FileDialog.UseThisFolder` 与 `FileDialog.NoSubfolders`，也可用同一资源表提供逐语言翻译。以下配置覆盖两段文案。

```csharp
using MicroSugar.Mxui.Localization;

builder.UseLocalization(options =>
{
    options.Overrides[new(ControlTextResources.CatalogId, "FileDialog.UseThisFolder")] = "Use Current Folder";
    options.Overrides[new(ControlTextResources.CatalogId, "FileDialog.NoSubfolders")] = "No folders to select";
});
```

应用注册本地化服务后，第二步打开时按应用语言读取文案。未注册本地化服务时，框架提供的文案使用英文。

### Android 的授权范围和书签

Android 的「确认所选」和父树授权范围说明对应同一资源表的 `FileDialog.ConfirmSubfolders` 和 `FileDialog.SharedFolderAccess`。目录通过 `StorageAccess.Directory` 枚举，其 `Path` 为提供者的 `content://` URI。只有应用调用 `PersistAsync` 才为书签取得或复用长期授权。保存并原样传回 `ProviderId` 与 `Data`。删除书签时先调用 `RevokeAsync`，成功后再删应用记录。同一父树的书签共享系统授权，撤销一个子目录的书签后，已持久化的兄弟目录仍可恢复。文件与单选目录的既有书签继续使用原格式。

Android 11 及以上且应用目标 API ≥30 时，系统不允许授权内部存储根、可靠 SD 卷根和 Downloads 根，也限制访问 Android/data、Android/obb 及其子目录。可以进入更深的可授权文件夹，再从其下多选，或分别单选系统允许的目录。目录移动、删除或提供者权限变化后，其书签可能无法恢复。[Android 11 存储变更](https://developer.android.com/about/versions/11/privacy/storage)
