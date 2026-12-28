using System.IO;
using Microsoft.UI.Xaml;
using Windows.Storage;
using Windows.Storage.Pickers;
// InitializeWithWindow / WindowNative 在这里（与本桥其余文件同一处 using）。
using WinRT.Interop;
using AppSdkFolderPicker = Microsoft.Windows.Storage.Pickers.FolderPicker;
using AppSdkPickerLocation = Microsoft.Windows.Storage.Pickers.PickerLocationId;
using AppSdkPickerViewMode = Microsoft.Windows.Storage.Pickers.PickerViewMode;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与 TrayIconHandler 一样写全限定名。
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.WinUI.FileDialogPlatform>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 文件对话框。打开与保存通过 Windows.Storage.Pickers 和 HWND 绑定。
/// 目录模式在呈现时使用绑定到当前 WindowId 的 Windows App SDK FolderPicker；
/// 单选和多选由 AllowMultiple 决定。选中的目录转为 StorageFolder，接入既有目录访问与书签。
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    /// <summary>
    /// WinUI 表达"所有文件"的<b>唯一</b>通配。
    ///
    /// <para>
    /// ⚠️ 与 WinForms 的形状差异（很容易顺手写错）：同样是"扩展名"这个切面，
    /// WinForms 要的是 <c>*.png</c>（星号 + 点），而 WinUI 要的是 <c>.png</c>（<b>只有一个点</b>）；
    /// 而"全部"在 WinForms 是 <c>*.*</c>、在 WinUI 是单个 <c>*</c>。
    /// 把 <c>*.png</c> 喂给 WinUI 不会报错，只会<b>一条都匹配不上</b>。
    /// </para>
    /// </summary>
    internal const string AllFiles = "*";

    /// <summary>
    /// 平台用来表示"<b>我不知道这是什么类型</b>"的 MIME。
    ///
    /// <para>
    /// 它不是"答得出"，而是"<b>像答案的非答案</b>"—— 与 GLib 给出 <c>"*"</c> 时
    /// 被换算器落成 <c>null</c> 是同一条跨平台口径。
    /// 若原样透传，同一种"平台答不出"在不同的桥里会得到两个不同的词，
    /// 而契约给它的定义是唯一的：<c>null</c> = 这个值不可用。
    /// </para>
    /// </summary>
    internal const string UnknownContentType = "application/octet-stream";

    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘、容器等非布局对象同一处理）。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Mode)] = MapMode,
            [nameof(IFileDialog.Filters)] = MapFilters,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapSuggestedStartLocation,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,

            // —— 落地了但不在映射里（AllowMultiple 是"调哪个方法"）、如实无落地位的两个 ——
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.InitialDirectory)] = MapInitialDirectory,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> 之外的全部配置键 —— Mode 换原生对象之后要重放的就是它们。
    ///
    /// <para>
    /// <b>从映射表里推导而不是手写</b>：手写的清单会在"有人往 <see cref="FileDialogMapper"/>
    /// 加了一个键"时静默过期，而那正是本清单唯一要跟上的东西。推导出来的清单不可能漏，
    /// 也就没有"加了键忘了重放"这种只在 Mode 切换时复现的半死状态。
    /// 多出来的三个上游键（背景 / 裁剪 / 光标）对本对象是空操作，重放它们没有代价。
    /// （<c>[实测]</c>：<c>ViewHandler.ViewMapper</c> 的三个键会随 <c>GetKeys</c> 的合并语义一起出现。）
    /// </para>
    ///
    /// <para>
    /// 重放<b>必须覆盖 AllowMultiple 这类空映射键</b>吗？本桥的答案是"它在映射里就够了"——
    /// 它真正的落点在呈现那一步（每次 <c>Pick*Async</c> 都现读一次虚拟视图），
    /// 所以重放它与否不影响结果。
    /// </para>
    /// </summary>
    private static readonly string[] KeysReplayedOnModeSwitch = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// 建立平台元素。<see cref="FileDialogPlatform"/> 此时<b>不建原生选择器</b> ——
    /// 它按需创建，于是第一个真正读配置的映射会一次建对模式对应的那个类。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：选择器建好即用，窗口绑定在 <see cref="ShowCoreAsync"/> 里完成。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：断开时由 <c>PlatformView</c> 的释放动作通知持有物（理由见该类型注释）。
    /// </summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的选择器。用来挡掉重入（见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现选择器并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：WinRT 的选择器必须在 UI 线程上<b>启动</b>
    /// （它们有线程亲和，且 <c>InitializeWithWindow</c> 要求一个属于该线程的 <c>hwnd</c>），所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接开始，返回那条 <c>Task</c>。</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作
    /// 封送过去 —— 注意用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，
    /// 于是"等用户"这段时间仍然<b>不占用</b> UI 线程（<c>await</c> 会把线程还回去），
    /// 这与 WinForms 桥"UI 线程在 <c>ShowDialog</c> 里停留"是两种形态，<b>都不是假的异步</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 这个位不能靠"用户点不到"来省 —— <c>await</c> 期间线程是活的，
    /// 定时器 / 续体完全可能再调进来。返回值是 <c>null</c>（"这次呈现起不来"），
    /// 不是空结果 —— 后者会被当成"用户取消"，那是个假话。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<FileDialogResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        if (dispatcher is null || !dispatcher.IsInvokeRequired)
            return ShowCoreAsync(owner);

        return dispatcher.InvokeAsync<FileDialogResult?>(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<FileDialogResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        var dialog = VirtualView;
        if (platform is null || dialog is null) return null;

        // ⚠️ 宿主在 WinUI 上是"必需"而不是"归属提示"：没有窗口就没有 hwnd，
        // HWND / WindowId 无从获取，选择器一定起不来。契约允许的
        // "退回无宿主的模态呈现"这条路，在 WinUI 上客观不存在。
        var window = ResolveHostWindow(owner);
        if (window is null) return null;

        _isShowing = true;
        try
        {
            var hwnd = WindowNative.GetWindowHandle(window);
            if (dialog.Mode == FileDialogMode.SelectFolder)
                return await ShowFolderAsync(hwnd, dialog);

            var native = platform.Native;
            if (native is null) return null;
            // 旧版文件选择器需要在每次呈现前绑定当前 HWND。
            InitializeWithWindow.Initialize(native, hwnd);

            var picked = await PickAsync(native, dialog);
            if (picked is null) return null;

            // 空列表 = 用户取消（Pick*Async 在取消时返回 null/空集合，不抛异常）。
            // 契约把这一档和"平台不支持"分得很开，所以这里不返回 null。
            return new FileDialogResult(await CollectAsync(picked, native is FileSavePicker));
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。选择器起不来
            // （宿主已销毁、会话被锁、没有交互式桌面…）属于"这次呈现没拿到结果"。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    private static async Task<FileDialogResult> ShowFolderAsync(nint hwnd, IFileDialog dialog)
    {
        // The Windows App SDK picker is bound to its owner at construction. The
        // same dialog can be shown from a different window on its next invocation.
        var picker = new AppSdkFolderPicker(Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd))
        {
            ViewMode = dialog.ViewMode == FilePickerViewMode.Thumbnail ? AppSdkPickerViewMode.Thumbnail : AppSdkPickerViewMode.List,
        };
        var location = ToFolderPickerLocation(dialog.SuggestedStartLocation);
        if (location != AppSdkPickerLocation.Unspecified)
            picker.SuggestedStartLocation = location;
        if (!string.IsNullOrEmpty(dialog.CommitButtonText))
            picker.CommitButtonText = dialog.CommitButtonText;
        if (GetFolderInitialDirectory(dialog.InitialDirectory) is { } path)
            picker.SuggestedFolder = path;

        if (dialog.AllowMultiple)
        {
            var folders = await picker.PickMultipleFoldersAsync();
            return await CollectFolderResultsAsync(folders?.Select(folder => folder.Path));
        }

        var folder = await picker.PickSingleFolderAsync();
        return await CollectFolderResultsAsync(folder is null ? null : new[] { folder.Path });
    }

    internal static string? GetFolderInitialDirectory(string? path)
        => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) ? path : null;

    internal static AppSdkPickerLocation ToFolderPickerLocation(FilePickerLocation location) => location switch
    {
        FilePickerLocation.Documents => AppSdkPickerLocation.DocumentsLibrary,
        FilePickerLocation.Desktop => AppSdkPickerLocation.Desktop,
        FilePickerLocation.Downloads => AppSdkPickerLocation.Downloads,
        FilePickerLocation.Pictures => AppSdkPickerLocation.PicturesLibrary,
        FilePickerLocation.Music => AppSdkPickerLocation.MusicLibrary,
        FilePickerLocation.Videos => AppSdkPickerLocation.VideosLibrary,
        FilePickerLocation.Computer => AppSdkPickerLocation.ComputerFolder,
        _ => AppSdkPickerLocation.Unspecified,
    };

    internal static async Task<FileDialogResult> CollectFolderResultsAsync(IEnumerable<string>? paths)
    {
        var result = new List<PickedFile>();
        if (paths is null) return new FileDialogResult(result);

        foreach (var path in paths)
        {
            try
            {
                var folder = await StorageFolder.GetFolderFromPathAsync(path);
                result.Add(PickedFileBookmarkProvider.CreateDirectory(folder));
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException
                || error.HResult is unchecked((int)0x80070002) or unchecked((int)0x80070003) or unchecked((int)0x80070005))
            {
                // A directory can move or become inaccessible after confirmation.
                // Keep the selection without claiming that the app can enumerate it.
                result.Add(Create(path, Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),
                    null, null, () => Task.FromResult<Stream?>(null)));
            }
        }

        return new FileDialogResult(result);
    }

    private static async Task<List<StorageFile>?> PickAsync(object native, IFileDialog dialog)
    {
        var picked = new List<StorageFile>(1);

        switch (native)
        {
            case FileOpenPicker open:
            {
                // 多选在这里分叉 —— 读的是虚拟视图当前的值（每次呈现现读，见 MapAllowMultiple）。
                if (!dialog.AllowMultiple)
                {
                    var one = await open.PickSingleFileAsync();
                    if (one is not null) picked.Add(one);
                    break;
                }

                var many = await open.PickMultipleFilesAsync();
                if (many is not null)
                    foreach (var file in many)
                        if (file is not null) picked.Add(file);
                break;
            }

            case FileSavePicker save:
            {
                if (save.FileTypeChoices.Count == 0) return null;
                var file = await save.PickSaveFileAsync();
                if (file is not null) picked.Add(file);
                break;
            }


            default:
                return null;
        }

        return picked;
    }

    /// <summary>
    /// 把结果里的每一项收成 <see cref="PickedFile"/>。
    /// 与 WinForms 桥的 <c>Add</c> 同职，但有两个平台差异：<b>这里能拿到的不只是一个路径</b>
    /// （于是 <c>Size</c> / <c>ContentType</c> 都真的落地），
    /// 以及 <b>没有"空路径就丢掉"这一步</b>（下面解释）。
    /// </summary>
    private static async Task<List<PickedFile>> CollectAsync(List<StorageFile> picked, bool canSave)
    {
        var files = new List<PickedFile>(picked.Count);
        foreach (var file in picked)
        {
            files.Add(Create(file.Path, file.Name, await ReadSizeAsync(file),
                file.ContentType, () => OpenReadAsync(file),
                canSave ? (source, token) => SaveContentAsync(file, source, token) : null,
                PickedFileBookmarkProvider.CreateAccess(file, canSave)));
        }

        return files;
    }

    /// <summary>
    /// ★ <b>本桥可被探针直接钉住的收口点</b>：把"平台给出的三样东西"翻成契约的三样。
    /// 与 WinRT 无关（纯函数），所以仓库外探针<b>不需要弹出任何选择器</b>就能验它 ——
    /// 那正是"绝不弹对话框"这条验收纪律下唯一能验到桥自己代码的路。
    ///
    /// <para>
    /// <b>它刻意不返回 <c>null</c>（不丢项）</b>：WinForms 桥那边"空路径"意味着真的什么都没有
    /// （它只拿到路径），所以那里丢掉空路径是准确的；而本桥<b>手里有一个 <c>StorageFile</c></b> ——
    /// 有些 provider（云盘占位文件等）给出的 <c>Path</c> 就是空串，
    /// 但那个文件是<b>真能读出内容</b>的。此时如实给 <c>Path = null</c> 并保留这一项，
    /// 比"因为它没有路径就宣布用户没选"正确得多（后者是假话，正好是契约最反对的误报）。
    /// </para>
    /// </summary>
    /// <param name="path">平台给的路径，可能为空串（provider 未落地到文件系统）。</param>
    /// <param name="name">平台给的文件/目录名。</param>
    /// <param name="size">平台给的大小（<c>BasicProperties.Size</c> 是 <c>ulong</c>）；<c>null</c> = 取不到。</param>
    /// <param name="contentType">平台给的内容类型；空值或 <c>application/octet-stream</c> 一律落成 <c>null</c>。</param>
    /// <param name="openReadAsync">打开读取流的那条路。</param>
    /// <param name="saveAsync">仅 Save 选择结果提供的可选内容提交通道。</param>
    /// <param name="storageAccess">所选项的可选目录、书签与事务保存能力。</param>
    internal static PickedFile Create(
        string? path, string? name, ulong? size, string? contentType, Func<Task<Stream?>> openReadAsync,
        Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? saveAsync = null, PickedFileStorageAccess? storageAccess = null)
    {
        var normalizedPath = NormalizePath(path);

        // Name 为空时退回路径；两者都没有就交空串 —— PickedFile.Name 的契约是"不许为 null"，
        // 而空串在"连名字都拿不到"这个（极端的）情形下是唯一诚实的答案。
        var normalizedName = string.IsNullOrEmpty(name) ? normalizedPath ?? string.Empty : name;

        return new PickedFile(
            normalizedPath,
            normalizedName,
            ToNullableSize(size),
            NormalizeContentType(contentType),
            openReadAsync, saveAsync, storageAccess);
    }

    internal static async Task<PickedFileSaveStatus> SaveContentAsync(StorageFile file, Stream source, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var transaction = await file.OpenTransactedWriteAsync();
        token.ThrowIfCancellationRequested();
        transaction.Stream.Size = 0;
        using var output = transaction.Stream.AsStreamForWrite();
        await source.CopyToAsync(output, 81920, token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // 提交开始后不能承诺取消/回滚；必须等待 native Commit 的实际结果。
        await transaction.CommitAsync();
        return PickedFileSaveStatus.Saved;
    }

    /// <summary>
    /// 路径归一：<b>空白（含空串）→ <c>null</c></b>，其余原样返回（<b>不做 Trim</b>——
    /// 路径不是展示文本，动它就可能变成另一条路径）。
    /// </summary>
    internal static string? NormalizePath(string? path)
    {
        if (path is null) return null;
        return path.Trim().Length == 0 ? null : path;
    }

    /// <summary>
    /// <c>ulong</c> → <c>long?</c> 的<b>钳位</b>。
    ///
    /// <para>
    /// 平台给的是无符号 64 位，契约给的是有符号。转换会溢出 ——
    /// 理论上只有当文件大于 8 EB 时才发生（现实里不存在），但"不可能"不该由我替平台断言：
    /// 溢出时交 <c>null</c>（"这个值不可用"）比交一个<b>负数</b>正确，
    /// 后者会让调用方算出负的进度条 / 负数尺寸。
    /// </para>
    /// </summary>
    internal static long? ToNullableSize(ulong? size)
    {
        if (size is not { } value) return null;
        return value <= long.MaxValue ? (long)value : null;
    }

    /// <summary>
    /// 内容类型归一：空 → <c>null</c>；<c>application/octet-stream</c> → <c>null</c>（理由见
    /// <see cref="UnknownContentType"/>）；其余原样。
    /// </summary>
    internal static string? NormalizeContentType(string? contentType)
    {
        if (contentType is null) return null;

        var trimmed = contentType.Trim();
        if (trimmed.Length == 0) return null;

        return string.Equals(trimmed, UnknownContentType, StringComparison.OrdinalIgnoreCase)
            ? null
            : trimmed;
    }

    /// <summary>
    /// 取大小：走 <c>GetBasicPropertiesAsync()</c>（<b>只读元数据</b>，不把文件打开一遍）。
    ///
    /// <para>
    /// 取不到就 <c>null</c>，绝不抛 —— Save 模式下用户刚敲出来的<b>新文件名</b>
    /// 在文件系统里还什么都没有，这时这个方法会抛"找不到文件"，
    /// 而那正是契约里"Save 的新目标 → 两个值都 <c>null</c>"那条收敛规则要的结果。
    /// </para>
    /// </summary>
    private static async Task<ulong?> ReadSizeAsync(StorageFile file)
    {
        try
        {
            var properties = await file.GetBasicPropertiesAsync();
            return properties?.Size;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 WinUI 实现：<b>用那个 <c>StorageFile</c> 开一条只读流</b>。
    ///
    /// <para>
    /// ★ <b>这里刻意不走"拿路径再 <c>File.OpenRead</c>"那条路</b>（WinForms 桥可以那么做，
    /// 因为它只有路径）。用 <c>StorageFile</c> 本身开流，顺带解决两件事：
    /// ① provider 给出的 <c>Path</c> 为空串时<b>照样读得到</b>；
    /// ② 非文件系统位置的项（虚拟文件、受管位置）由平台自己把访问权兑现，
    /// 不需要本桥去理解它的存储细节。
    /// </para>
    ///
    /// <para>
    /// <b>每次调用开一条新流</b>（契约要求可重复调用），读不了时返回 <c>null</c>（契约是"绝不抛"）。
    /// </para>
    /// </summary>
    private static async Task<Stream?> OpenReadAsync(StorageFile file)
    {
        try
        {
            return await file.OpenStreamForReadAsync();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 WinUI 的
    /// <c>Microsoft.UI.Xaml.Window</c> —— 有了它才能取到 <c>hwnd</c>。
    ///
    /// <para>
    /// <b>三步，按精度从高到低</b>：
    /// </para>
    /// <list type="number">
    /// <item><b>owner 的平台对象本身就是窗口</b> —— 示例与多数应用就是这么传的，直接命中。</item>
    /// <item><b>owner 是窗口里的某个视图</b>：用 <c>XamlRoot</c> 认领它属于哪个窗口。
    /// 这需要遍历 <c>IMxuiApplication.Windows.All</c>，把每个窗口内容根的 <c>XamlRoot</c>
    /// 与 owner 的比一下 —— <c>XamlRoot</c> 是<b>按窗口（XAML 岛）唯一</b>的，引用相等即同窗。
    /// （WinUI 3 的 <c>UIElement</c> <b>拿不到</b>承载它的 <c>Window</c>，没有 WinForms 那种
    /// <c>FindForm()</c> 的向上寻址；<c>XamlRoot</c> 是唯一可靠的锚。取 <c>XamlRoot</c> 这条手法
    /// 与 <c>PopupHandler</c> 同一份。）</item>
    /// <item><b>退到活动窗口</b>。⚠️ 这一步<b>只为满足"平台强制要一个 hwnd"这条硬要求</b>，
    /// 不是用它去决定"这次模态归属哪个窗口"（契约明确反对拿"只当参考"的活动窗口判归属）。
    /// 前三步都落空时，退到它比"根本起不来"有用；而调用方本来就能通过传对 owner 来避免它。</item>
    /// </list>
    ///
    /// <para>都拿不到就返回 <c>null</c>，由调用方按"这次呈现起不来"收场。</para>
    /// </summary>
    private static Window? ResolveHostWindow(IVirtualView? owner)
    {
        var ownView = owner?.Handler?.PlatformView?.View;

        // 1) owner 本身就是窗口。
        if (ownView is Window direct) return direct;

        var windows = MxuiApplication.SharedApplication?.Windows;

        // 2) owner 是窗口里的视图 → 按 XamlRoot 认领窗口。
        if (ownView is UIElement element && windows is not null)
        {
            var root = SafeXamlRoot(element);
            if (root is not null)
            {
                foreach (var candidate in windows.All)
                {
                    if (candidate.Handler?.PlatformView?.View is not Window window) continue;
                    if (ReferenceEquals(SafeXamlRoot(window.Content), root)) return window;
                }
            }
        }

        // 3) 退到活动窗口（理由见上面的 ⚠️）。
        if (windows?.Active?.Handler?.PlatformView?.View is Window active) return active;

        return null;
    }

    /// <summary>
    /// 取 <c>XamlRoot</c>，取不到就是 <c>null</c>。
    /// 还没上屏的元素它的 <c>XamlRoot</c> 本来就是 <c>null</c>，属正常情况而非故障
    /// （与 <c>PopupHandler</c> 同一条判据）。
    /// </summary>
    private static XamlRoot? SafeXamlRoot(UIElement? element)
    {
        try
        {
            return element?.XamlRoot;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ======================= 过滤器拼装 =======================

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>FileOpenPicker.FileTypeFilter</c> /
    /// <c>FolderPicker.FileTypeFilter</c>（两者都是 <c>IList&lt;string&gt;</c>，<b>只吃扩展名</b>）。
    ///
    /// <para>
    /// ★ <b>本平台没有地方放显示名</b>：这个成员就是一个扩展名列表，条目上挂不住标签
    /// （与 WinForms 的 <c>"标签|模式"</c>、以及 Save 侧的字典键都不同）。
    /// 那些名字<b>不是丢了</b> —— 它们在本平台的 Open 侧本来就没有表达方式，属如实降级。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>返回的列表一定非空</b>：WinUI 要求这一项至少有一条，
    /// 否则 <c>Pick*Async</c> 会以 <c>E_INVALIDARG</c> 失败。于是"不过滤"（契约里三面皆空的语义）
    /// 在这里落成单个 <c>"*"</c> —— 那正是本平台表达"所有文件"的方式，不是凭空发明的过滤条件。
    /// </para>
    /// </summary>
    internal static List<string> BuildFilterExtensions(FileTypeFilterCollection filters)
    {
        var result = new List<string>();

        foreach (var filter in filters)
        {
            if (filter is null) continue;
            AppendExtensions(result, filter);
        }

        if (result.Count == 0) result.Add(AllFiles);

        return result;
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>FileSavePicker.FileTypeChoices</c>。
    ///
    /// <para>
    /// <b>Save 侧的形状与 Open 侧不同</b>（这是本平台的既成事实，不是本桥的选择）：
    /// 这里是一个 <b>字典</b>，<b>键就是显示名</b>，值才是扩展名列表 ——
    /// 于是 Open 侧"没地方放显示名"的缺憾在这里反过来：显示名有地方了，
    /// 而<b>同名过滤器在字典里放不下第二条</b>。
    /// </para>
    ///
    /// <para>
    /// 遇到重名时<b>把扩展名并进已有那一条，绝不丢扩展名</b>：
    /// 丢一条过滤器只是少一个选项，丢一个扩展名会让用户想选的文件<b>从列表里消失</b>，
    /// 后者更难解释。这里也刻意<b>不给重名的加后缀</b>（<c>"图片 (2)"</c>）——
    /// 那是凭空发明文案，而"合并"没有改动任何用户写下的东西。
    /// </para>
    ///
    /// <para>WinRT 保存选择器要求具体扩展名。没有可用过滤器时从建议文件名取扩展名。
    /// 配置尚未提供扩展名时保留空集合，等调用者完成设置。</para>
    /// </summary>
    internal static Dictionary<string, List<string>> BuildFileTypeChoices(
        FileTypeFilterCollection filters, string? suggestedFileName)
    {
        var choices = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            var extensions = new List<string>();
            AppendExtensions(extensions, filter);
            extensions.RemoveAll(static extension => extension.Contains('*') || extension.Contains('?'));

            // 一条都没落下去 = 本平台表达不了（只有 MIME / UTI 面）→ 整条丢弃。
            // 丢掉是如实降级：WinUI 的过滤只认扩展名，我们没有别的办法把"只要 image/png"说出口。
            if (extensions.Count == 0) continue;

            var label = GetLabel(filter, extensions);

            if (choices.TryGetValue(label, out var existing))
            {
                foreach (var extension in extensions)
                    if (!existing.Contains(extension)) existing.Add(extension);
                continue;
            }

            choices[label] = extensions;
        }

        if (choices.Count == 0 && Path.GetExtension(suggestedFileName) is { Length: > 1 } suggestedExtension &&
            !suggestedExtension.Contains('*') && !suggestedExtension.Contains('?'))
            choices[suggestedExtension] = new List<string> { suggestedExtension };

        return choices;
    }

    /// <summary>
    /// 把一条过滤器的扩展名切面追加到 <paramref name="target"/>，并去掉重复项。
    ///
    /// <para>
    /// 切面为空或<b>全是空白项</b>时，与"切面为空"同一条出路：
    /// 三面皆空（<see cref="FileTypeFilter.IsUnrestricted"/>）→ 落成通配，
    /// 否则什么也不加（由调用方按"表达不了"处理）。
    /// </para>
    /// </summary>
    private static void AppendExtensions(List<string> target, FileTypeFilter filter)
    {
        var start = target.Count;

        foreach (var extension in filter.Extensions)
        {
            var normalized = NormalizeExtension(extension);
            if (normalized.Length == 0) continue;
            if (!target.Contains(normalized)) target.Add(normalized);
        }

        if (target.Count == start && filter.IsUnrestricted) target.Add(AllFiles);
    }

    /// <summary>
    /// 归一化一个扩展名：去掉首尾空白，补上<b>前导点</b>；<c>"*"</c> 原样保留。
    ///
    /// <para>
    /// ⚠️ <c>"*"</c> 那一支不能少：它在本平台是"所有文件"的<b>通配符</b>而不是扩展名，
    /// 补成 <c>".*"</c> 就成了一个匹配不到任何文件的模式
    /// （症状是"过滤器一选就空了"，且不报错）。
    /// </para>
    ///
    /// <para>
    /// <b>哪条路真的走到这一支</b>（<c>[实测]</c> 探针钉住）：只有"调用方直接往
    /// <c>filter.Extensions</c> 里字面写 <c>"*"</c>"这一条 —— 切面刻意不归一化
    /// （Core 的立场是"你写什么就是什么"），字面的 <c>"*"</c> 会原封不动到这里。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>走 <c>FromExtensions("…", "*")</c> 是到不了这一支的</b>：那条捷径先做一次归一化，
    /// 把 <c>"*"</c> 补成 <c>".*"</c>，于是本方法看到的已经是 <c>".*"</c>
    /// —— 它在桥这一层看起来就是个普通扩展名。这<b>不是本桥独有的问题</b>：
    /// WinForms 桥同样如此，只是那边拼接时会再加一个星号得到 <c>"*.*"</c>，
    /// <b>碰巧</b>是对的，所以同一处接缝在那边没暴露。
    /// 契约认可的表达"不过滤"的写法是<b>三面皆空</b>
    /// （<see cref="FileTypeFilter.IsUnrestricted"/>），那条路本桥是通的（已实测）。
    /// </para>
    ///
    /// <para>
    /// 归一化口径与 <c>FileTypeFilter.FromExtensions</c> 一致（<c>.png</c> 与 <c>png</c> 都接受），
    /// 所以这不是另一套规则，而是同一条规则被落实在唯一需要它的地方 ——
    /// 前导点是<b>本平台过滤语法的一部分</b>，由拼接方补。
    /// </para>
    /// </summary>
    private static string NormalizeExtension(string? extension)
    {
        if (extension is null) return string.Empty;

        var trimmed = extension.Trim();
        if (trimmed.Length == 0) return string.Empty;

        if (string.Equals(trimmed, AllFiles, StringComparison.Ordinal)) return AllFiles;

        return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed;
    }

    /// <summary>过滤条目的显示名（空则用扩展名串，与 WinForms 桥同一条姿态）。</summary>
    private static string GetLabel(FileTypeFilter filter, List<string> extensions)
    {
        var name = filter.Name;
        if (name is not null && name.Trim().Length != 0) return name;

        return string.Join(";", extensions);
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> → <b>换原生对象</b>（与 WinForms 桥逐字同因：
    /// 三种模式是三个互不继承的类，换完之后必须把其余配置重放一遍，
    /// 否则 <c>{ Title = "x", Mode = Save }</c> 与 <c>{ Mode = Save, Title = "x" }</c> 结果不同）。
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;
        if (h.PlatformView?.View is not { } platform) return;

        if (!platform.AlignTo(dialog.Mode)) return;

        foreach (var key in KeysReplayedOnModeSwitch) h.UpdateValue(key);
    }

    /// <summary>
    /// <see cref="IFileDialog.Title"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"，而是查清了：三个选择器<b>都没有标题这个概念</b>
    /// （<c>[实测]</c> 成员表里没有 <c>Title</c>，只有 <c>CommitButtonText</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>刻意不兜底成按钮文案</b>：把"标题"画到"按钮文字"上是两个语义的混用 ——
    /// 用户设了标题，却看到确认按钮上多出一行字，比"没生效"更难理解
    /// （<see cref="IFileDialog.Title"/> 的注释里就是这么定的）。
    /// 保留这个空映射是<b>有意的</b>：它让"本桥考虑过这个键"在代码里可查。
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog) { }

    // 目录模式在每次呈现时读取路径；旧版打开、保存继续使用抽象位置。
    private static void MapInitialDirectory(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedStartLocation"/> → <c>SuggestedStartLocation</c>
    /// （<c>PickerLocationId</c>）。八档<b>全部可映射</b>，这是本平台唯一能表达的"起点"。
    /// 认不出的取值退 <c>Unspecified</c>，绝不抛（起点是纯建议）。
    /// </summary>
    private static void MapSuggestedStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        var location = ToPickerLocation(dialog.SuggestedStartLocation);

        // ⚠️ Unspecified 虽是枚举成员，但赋值给 picker 会抛 ArgumentException
        // （WinRT 的既成事实，与注释里"绝不抛"的旧假设相反）。
        // 不赋 = 回到平台默认起点，与"纯建议"的语义一致。
        if (location == PickerLocationId.Unspecified) return;

        switch (handler.PlatformView?.View?.Native)
        {
            case FileOpenPicker open:
                open.SuggestedStartLocation = location;
                break;

            case FileSavePicker save:
                save.SuggestedStartLocation = location;
                break;

            case FolderPicker folder:
                folder.SuggestedStartLocation = location;
                break;
        }
    }

    /// <summary>
    /// 抽象位置 → <c>PickerLocationId</c>。
    /// 契约的八档<b>一一对应</b>（本框架的取值集合当初就是照它定的，
    /// 只去掉了已过时的 <c>HomeGroup</c>）。
    /// </summary>
    internal static PickerLocationId ToPickerLocation(FilePickerLocation location) => location switch
    {
        FilePickerLocation.Documents => PickerLocationId.DocumentsLibrary,
        FilePickerLocation.Desktop => PickerLocationId.Desktop,
        FilePickerLocation.Downloads => PickerLocationId.Downloads,
        FilePickerLocation.Pictures => PickerLocationId.PicturesLibrary,
        FilePickerLocation.Music => PickerLocationId.MusicLibrary,
        FilePickerLocation.Videos => PickerLocationId.VideosLibrary,
        FilePickerLocation.Computer => PickerLocationId.ComputerFolder,
        // Unspecified，以及将来可能新增、本档认不出的取值。
        _ => PickerLocationId.Unspecified,
    };

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>FileSavePicker.SuggestedFileName</c>。
    ///
    /// <para><b>只在保存模式生效</b>（契约如此）：靠具体类型分流自然落空，不读 Mode。</para>
    ///
    /// <para>
    /// 为 <c>null</c> 时写空串 = 回到平台默认（没有建议名），
    /// 这与"不干预"等价，且让"从有名改成无名"这次变化真的落下 —— 而不是留着上一次的值。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is not FileSavePicker native) return;

        native.SuggestedFileName = dialog.SuggestedFileName ?? string.Empty;
        MapFilters(handler, dialog);
    }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/> → <c>ViewMode</c>（<c>PickerViewMode</c>）。
    ///
    /// <para>
    /// <b>Open 与 SelectFolder 有、Save 没有</b>：<c>FileSavePicker</c>
    /// <b>根本没有 <c>ViewMode</c> 这个属性</b>（<c>[实测]</c> 成员表），
    /// 靠具体类型分流自然落空 —— 这是平台的形状差异，不是漏实现。
    /// </para>
    ///
    /// <para>
    /// 契约的 <c>List</c> / <c>Thumbnail</c> 两档与 <c>PickerViewMode</c> 的取值集合<b>本来就一致</b>
    /// （当初就是照它定的），所以这是一次无损映射。
    /// </para>
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        var mode = ToPickerViewMode(dialog.ViewMode);

        switch (handler.PlatformView?.View?.Native)
        {
            case FileOpenPicker open:
                open.ViewMode = mode;
                break;

            case FolderPicker folder:
                folder.ViewMode = mode;
                break;
        }
    }

    /// <summary>契约的两档 → <c>PickerViewMode</c>；认不出的取值退 <c>List</c>（平台默认，不抛）。</summary>
    internal static PickerViewMode ToPickerViewMode(FilePickerViewMode mode)
        => mode == FilePickerViewMode.Thumbnail ? PickerViewMode.Thumbnail : PickerViewMode.List;

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/> → 三个选择器<b>都有</b>的 <c>CommitButtonText</c>。
    ///
    /// <para>
    /// ★ <b>这是本平台唯一能承载用户书写的文案的位置</b>（<c>Title</c> 没有落地位，
    /// 见 <see cref="MapTitle"/>）。也就是说：本桥"用户写的字能显示出来"这件事<b>仅此一处</b>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>三处文档/注释曾记着"Open 侧没有这个属性"，实测不成立</b>：
    /// <c>[实测]</c> 三个 picker（含 <c>FileOpenPicker</c>）都有 <c>CommitButtonText</c>
    /// （源生类型是 <c>string</c>，读回原样）。所以这里三档一起写，<b>不做模式分流</b>。
    /// </para>
    ///
    /// <para>
    /// 为 <c>null</c> 时写空串 = 回到平台默认按钮文案（"打开"/"保存"），
    /// 与"不干预"等价，且让"从自定义改回默认"这次变化真的落下。
    /// </para>
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog)
    {
        var text = dialog.CommitButtonText ?? string.Empty;

        switch (handler.PlatformView?.View?.Native)
        {
            case FileOpenPicker open:
                open.CommitButtonText = text;
                break;

            case FileSavePicker save:
                save.CommitButtonText = text;
                break;

            case FolderPicker folder:
                folder.CommitButtonText = text;
                break;
        }
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> 落到三个选择器上。<b>三种模式三种写法</b>，
    /// 这是本桥映射里最需要看清单的一处。
    ///
    /// <list type="table">
    /// <item><term>Open</term><description><c>FileTypeFilter</c>（扩展名列表），见
    /// <see cref="BuildFilterExtensions"/></description></item>
    /// <item><term>Save</term><description><c>FileTypeChoices</c>（字典），见
    /// <see cref="BuildFileTypeChoices"/></description></item>
    /// <item><term>SelectFolder</term><description><b>如实无落地位</b> —— 见下面那段</description></item>
    /// </list>
    ///
    /// <para>
    /// ★ <b>为什么选文件夹时把过滤器丢掉</b>：理由与 GTK3 桥那条已拍板的口径完全一致
    /// —— 文件类型过滤说的是"哪些<b>文件</b>可选"，
    /// 而选文件夹选的是<b>目录</b>，这个键在该形态下<b>本就没有要表达的东西</b>。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 下面仍然写了一个 <c>"*"</c>，但它<b>不是</b>"把用户的过滤器搬过来"：
    /// <c>FolderPicker</c> 要求 <c>FileTypeFilter</c> 非空（否则 <c>PickSingleFolderAsync</c>
    /// 以 <c>E_INVALIDARG</c> 失败），那一条是<b>平台的硬要求</b>，与用户配置无关。
    /// 也就是"配置里没有落地位"与"平台必须有值"这两件事在这里恰好都要处理，
    /// 代码里必须能一眼看出哪个是哪个。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        switch (handler.PlatformView?.View?.Native)
        {
            case FileOpenPicker open:
            {
                open.FileTypeFilter.Clear();
                foreach (var item in BuildFilterExtensions(dialog.Filters)) open.FileTypeFilter.Add(item);
                break;
            }

            case FolderPicker folder:
            {
                folder.FileTypeFilter.Clear();
                folder.FileTypeFilter.Add(AllFiles);
                break;
            }

            case FileSavePicker save:
            {
                save.FileTypeChoices.Clear();
                foreach (var choice in BuildFileTypeChoices(dialog.Filters, dialog.SuggestedFileName))
                    save.FileTypeChoices[choice.Key] = choice.Value;
                break;
            }
        }
    }

    // 打开和目录模式在每次呈现时按 AllowMultiple 选择原生方法；保存始终是单个目标。
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog) { }
}
