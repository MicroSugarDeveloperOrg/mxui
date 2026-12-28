using System.IO;
using System.Threading.Tasks;
using System.Threading;
using Gtk;

// GTK4 侧的原生类型一律走别名。
//
// 本文件所在命名空间 MicroSugar.Mxui.GTK4 位于 MicroSugar.Mxui <b>之内</b>，
// 外层命名空间的类型会优先匹配到裸名。眼下 Core 里没有 FileDialog / FileFilter
// 这类名字（它们住在 Core 与 Core/Controls，而 Bridge 只引用 Core），
// 但写别名能让"将来有人给本工程加上 Controls 引用"时不会得到一片 CS0104 ——
// 与 WinForms 桥对 System.Windows.Forms.* 的处理同一个理由。
using GtkFileDialog = Gtk.FileDialog;
using GtkFileFilter = Gtk.FileFilter;
using GtkWindow = Gtk.Window;
using GioFile = Gio.File;
using GioListStore = Gio.ListStore;
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<Gtk.FileDialog>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="IFileDialog"/> 的 GTK4 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>Gtk.FileDialog</c>
/// 就在主桥自己的 <c>GirCore.Gtk-4.0</c> 里，没有额外的包要拖进来。
/// </para>
///
/// <para>
/// <b>与 WinForms 桥最大的结构差别：平台元素就是那个原生对象本身</b>。
/// WinForms 的三模式是三个互不继承的类，所以只能落成"持有物"；
/// 而在 GTK4 上<b>一个 <c>Gtk.FileDialog</c> 同时承载四形态</b>
/// （<c>OpenAsync</c> / <c>OpenMultipleAsync</c> / <c>SaveAsync</c> /
/// <c>SelectFolderAsync</c> + <c>SelectMultipleFoldersAsync</c>），
/// 所以 <c>PlatformView&lt;Gtk.FileDialog&gt;</c> 直接成立，
/// <b>Mode 变化不需要换对象</b>，但会重放随形态变化的配置。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Title</c> / <c>Filters</c> / <c>InitialDirectory</c> /
/// <c>SuggestedStartLocation</c>（以上两者都落到 <c>InitialFolder</c>）/
/// <c>SuggestedFileName</c>（仅 Save）/
/// <c>CommitButtonText</c>（→ <c>AcceptLabel</c>，<b>这是 WinForms 桥做不到的那一格</b>）</description></item>
/// <item><term>无属性可写，但影响调哪个方法</term>
/// <description><c>Mode</c> 与 <c>AllowMultiple</c> —— 它们决定 <see cref="ShowAsync"/>
/// 走进哪个 <c>*Async</c>，而不是写某个属性</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>ViewMode</c> —— <c>Gtk.FileDialog</c> 的属性表里没有任何视图模式项
///（实测：只有 <c>AcceptLabel</c> / <c>DefaultFilter</c> / <c>Filters</c> /
/// <c>InitialFile</c> / <c>InitialFolder</c> / <c>InitialName</c> / <c>Modal</c> / <c>Title</c>），
/// 用空映射登记，见 <see cref="MapViewMode"/></description></item>
/// </list>
///
/// <para>
/// <b>结果一侧</b>：<see cref="PickedFile"/> 的 <c>Size</c> 与 <c>ContentType</c> <b>都真的落地</b> ——
/// 收口时对那个 <c>Gio.File</c> 查一次
/// <c>standard::type,standard::size,standard::content-type</c>
///（<c>[实测]</c>：1234 字节的 <c>.png</c> 给出 <c>Size=1234</c>、<c>ContentType="image/png"</c>）。
/// ⚠️ <c>standard::content-type</c> <b>必须写进属性表</b>：不请求就去读，GLib 会往
/// <b>stderr</b> 刷 <c>GLib-GIO-CRITICAL</c>（不抛异常、只脏日志，正好会破坏本桥的验收口径）。
/// 目录、"取不到"、以及 Save 模式那个<b>尚不存在</b>的目标一律如实给 <c>null</c> ——
/// 见 <see cref="ReadMetadata"/> 与 <see cref="ToMimeType"/>。
/// </para>
///
/// <para>
/// <b>呈现方式</b>：GirCore 已经把这个 API 包装成真的 <c>Task</c>
/// （<c>Task&lt;Gio.File&gt; OpenAsync(Gtk.Window?)</c> 这类，<b>不是</b>回调式），
/// 所以本桥不需要 <c>TaskCompletionSource</c>，直接 <c>await</c>。
/// GTK 不是线程安全的，所以跨线程调用要先经 <see cref="IMxuiDispatcher"/> 封送。
/// </para>
///
/// <para>
/// <b>平台差异</b>：<b>GTK4 在 Windows 上不自绘选择器</b> —— 它把 <c>Gtk.FileDialog</c>
/// 交给 Win32 的 shell 文件对话框（<c>[实测]</c>：对话框在场时进程里是个 Win32 <c>#32770</c>，
/// 子窗口是 <c>SHELLDLL_DefView</c> / <c>DirectUIHWND</c> / <c>NamespaceTreeControl</c> 那一套，
/// 而 <b>没有任何 GTK 自绘的选择器窗口</b>）。Linux 桌面才是本桥真正的主场（那里由 GTK 自绘）。
/// 这条差异与"能不能验收"无关 —— 呈现与取消路径都已在本机 <c>Sample.GTK4</c> 上真机走通。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<GtkFileDialog>>, IFileDialogHandler, IFileDialogPresenter
{
    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘等非布局对象同一处理：上游那两个键对不是 <c>IView</c> 的虚拟视图是空操作，
    /// 链上来是为了让本对象也能被全局规则覆盖，而不是另起一套生命周期）。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.Filters)] = MapFilters,
            // 两个键指向同一个映射：初始位置在两个属性上表达（精确路径 / 抽象位置），
            // 但落到原生对象上只有一个 InitialFolder —— 谁变化都重算一次同一个值。
            [nameof(IFileDialog.InitialDirectory)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,

            // —— 真落下去、但落点在"调用哪个方法"上的那些 ——
            [nameof(IFileDialog.Mode)] = MapMode,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,

            // —— 如实无落地位的那个 ——
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// 空映射照旧链在全局上游之上，理由与 <see cref="FileDialogMapper"/> 一致。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    protected override PlatformView<GtkFileDialog> CreatePlatformElement()
    {
        var dialog = GtkFileDialog.New();
        return new PlatformView<GtkFileDialog>(dialog, nint.Zero, dialog.Dispose);
    }

    /// <summary>没有"接上"这一步：原生对话框对象建好即用，异步调用的接线在 <see cref="ShowAsync"/> 内部完成。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<GtkFileDialog> platformView) { }

    /// <summary>
    /// 没有额外收尾：原生对象的释放由 <see cref="CreatePlatformElement"/> 交给
    /// <c>PlatformView</c> 的释放动作（基类在断开时会调它）。
    /// </summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<GtkFileDialog> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的对话框。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现对话框并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：GTK 不是线程安全的，<c>OpenAsync</c> 这一族必须在 UI 线程（= 主循环线程）上发起。
    /// 调用方已在 UI 线程就直接发起；不在就经 <c>IMxuiDispatcher.InvokeAsync</c> 封送 ——
    /// 那条路返回的 <c>Task</c> 会由 UI 线程跑完后收官，调用方不被阻塞。
    /// 注意这里<b>不存在</b> WinForms 那种"UI 线程上阻塞但泵消息"的形态：
    /// GirCore 把这一族 API 包装成了真 <c>Task</c>，所以两条路都是干净的异步。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是空结果 ——
    /// 后者会被当成"用户取消"，那是个假话。
    /// 这个位不能靠"用户点不到"来省：主循环里跑着别的续体，重入是可能发生的。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<FileDialogResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 已在 UI 线程（或应用没接调度器）：直接发起。GTK 的主循环只由唯一线程驱动，
        // 没有调度器时"在哪个线程调"由调用方负责 —— 契约本来就写着必须在 UI 线程上调用。
        if (dispatcher is null || !dispatcher.IsInvokeRequired) return ShowCoreAsync(owner);

        // 跨线程：封送到 UI 线程再发起。用的是 Func<Task<T>> 那个重载，
        // 所以返回的已经是"摊平"过的任务（不是 Task<Task<T>>）。
        return dispatcher.InvokeAsync(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正发起一次呈现。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<FileDialogResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var native = PlatformView?.View;
        if (native is null) return null;

        _isShowing = true;
        try
        {
            // 宿主给不出来时传 null —— GTK 接受无父窗口的对话框。
            // owner 在契约里是"归属提示"而非必需输入，所以这不是失败。
            var host = ResolveHost(owner);

            return await InvokeAsync(VirtualView, native, host).ConfigureAwait(true);
        }
        catch (GLib.GException exception) when (GtkDialogError.IsDismissed(exception))
        {
            // 用户取消 / 关掉了对话框 —— 这是一个明确、正常的答案，不是失败。
            // 契约把这一档和"没拿到结果"分得很开，所以这里交一个空结果而不是 null。
            return new FileDialogResult(Array.Empty<PickedFile>());
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。对话框起不来
            // （没有可用实现、portal 不可用…）属于"这次呈现没拿到结果"，
            // 不是"平台不支持" —— 两者都落在 null 上，调用方用 IsSupported 区分大类。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 按 <see cref="IFileDialog.Mode"/> 与 <see cref="IFileDialog.AllowMultiple"/> 分派到四个
    /// （严格说是五个）原生异步入口，再把返回的 <c>Gio.File</c> / <c>Gio.ListModel</c> 收成结果。
    ///
    /// <para>
    /// <b>为什么形态走方法分派而不是属性</b>：GTK 的这四个入口是<b>独立的方法</b>
    /// （没有"设置模式"这样的属性），而它们又确实需要不同的调用 ——
    /// 这正是"平台事实逼出来的形状"，不是设计选择。
    /// 多选同理：<c>OpenAsync</c> 与 <c>OpenMultipleAsync</c> 是两个方法。
    /// </para>
    /// </summary>
    private static async Task<FileDialogResult?> InvokeAsync(IFileDialog dialog, GtkFileDialog native, GtkWindow? host)
    {
        switch (dialog.Mode)
        {
            case FileDialogMode.Save:
            {
                var file = await native.SaveAsync(host).ConfigureAwait(true);
                return FromFiles(new[] { file }, canSave: true);
            }

            case FileDialogMode.SelectFolder:
            {
                if (!dialog.AllowMultiple)
                {
                    var folder = await native.SelectFolderAsync(host).ConfigureAwait(true);
                    return FromFiles(new[] { folder });
                }

                var folders = await native.SelectMultipleFoldersAsync(host).ConfigureAwait(true);
                return FromModel(folders);
            }

            default:
            {
                if (!dialog.AllowMultiple)
                {
                    var file = await native.OpenAsync(host).ConfigureAwait(true);
                    return FromFiles(new[] { file });
                }

                var files = await native.OpenMultipleAsync(host).ConfigureAwait(true);
                return FromModel(files);
            }
        }
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 GTK 意义上的父窗口。
    ///
    /// <para>
    /// <b>为什么可能是"走上去找根"</b>：调用方传进来的可能是窗口里的某个视图，
    /// 它的原生对象是 <c>Gtk.Widget</c> 而不是 <c>Gtk.Window</c>。
    /// <c>Gtk.FileDialog</c> 的 <c>parent</c> 参数要的是 <c>Gtk.Window</c>，
    /// 所以对 Widget 要顺着 <c>GetRoot()</c> 走到根再看它是不是窗口 ——
    /// 直接把它当 parent 会在 GTK 侧得到一个类型错误。宿主给不出时返回 <c>null</c>。
    /// </para>
    /// </summary>
    private static GtkWindow? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is GtkWindow window) return window;
        if (platformView is Widget widget) return widget.GetRoot() as GtkWindow;
        return null;
    }

    // ======================= 取结果 =======================

    /// <summary>单个结果的收口（打开单选 / 保存 / 选文件夹单选都走这里）。</summary>
    private static FileDialogResult FromFiles(IEnumerable<GioFile?> files, bool canSave = false)
    {
        var picked = new List<PickedFile>();
        foreach (var file in files) Add(picked, file, canSave);
        return new FileDialogResult(picked);
    }

    /// <summary>
    /// 多选结果的收口。<c>OpenMultipleAsync</c> / <c>SelectMultipleFoldersAsync</c>
    /// 返回的是 <c>Gio.ListModel</c>，逐个取出再走同一条收口。
    /// </summary>
    private static FileDialogResult FromModel(Gio.ListModel? model)
    {
        var picked = new List<PickedFile>();
        if (model is null) return new FileDialogResult(picked);

        var count = model.GetNItems();
        for (uint i = 0; i < count; i++) Add(picked, model.GetObject(i) as GioFile);

        return new FileDialogResult(picked);
    }

    /// <summary>
    /// 把一个 <c>Gio.File</c> 收成 <see cref="PickedFile"/>。
    /// <c>null</c>（没有结果）<b>不构成一项</b> —— 空列表在契约里唯一对应"用户取消"。
    /// </summary>
    private static void Add(List<PickedFile> files, GioFile? file, bool canSave = false)
    {
        if (file is null) return;

        // Gio.File 的路径**可能为 null**：只有本机文件（含 GNOME portal 给的 /run/user/.../doc 挂载）
        // 才有路径，gvfs 上的远程文件没有。这是"如实降级"，不是漏实现。
        var path = file.GetPath();
        var name = GetName(file, path);

        ReadMetadata(file, out var size, out var contentType);

        files.Add(new PickedFile(path, name, size, contentType, () => OpenRead(path),
            canSave ? (source, token) => SaveContentAsync(file, source, token) : null,
            path is not null ? PickedFileStorage.CreateAccess(path, Directory.Exists(path), canSave) : null));
    }

    private static Task<PickedFileSaveStatus> SaveContentAsync(GioFile file, Stream source, CancellationToken token)
        => Task.Run(async () =>
        {
            token.ThrowIfCancellationRequested();
            using var cancellable = Gio.Cancellable.New();
            using var registration = token.Register(cancellable.Cancel);
            try
            {
                using var output = file.Replace(null, false, Gio.FileCreateFlags.None, cancellable);
                try
                {
                    var buffer = new byte[81920];
                    int count;
                    while ((count = await source.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) != 0)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!output.WriteAll(buffer.AsSpan(0, count), out var written, cancellable) || written.ToUInt64() != (ulong)count)
                            throw new IOException("GIO did not write the complete chunk.");
                    }
                    token.ThrowIfCancellationRequested();
                    if (!output.Flush(cancellable) || !output.Close(cancellable))
                        throw new IOException("GIO could not commit the save target.");
                    return PickedFileSaveStatus.Saved;
                }
                finally
                {
                    if (!output.IsClosed())
                    {
                        // 释放输出流，即使取消；清理异常不能遮盖原始写入失败。
                        try { output.Close(null); } catch (Exception) { }
                    }
                }
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                throw new OperationCanceledException(token);
            }
        }, token);

    /// <summary>
    /// 取元数据时向 GIO 请求的属性表。
    ///
    /// <para>
    /// ⚠️ <b><c>standard::content-type</c> 一个字符都不能省。</b>
    /// <c>GFileInfo</c> 上<b>没请求过</b>的属性去读，GLib 会往 <b>stderr</b> 刷
    /// <c>GLib-GIO-CRITICAL: GFileInfo created without standard::content-type</c> /
    /// <c>g_file_info_get_content_type: should not be reached</c>
    /// （<c>[实测]</c>，GTK3 侧同一份 GLib 代码）—— 它不抛异常、只脏日志，
    /// 而本桥的验收口径是"<b>stderr 必须为空</b>"。
    /// </para>
    /// </summary>
    private const string MetadataAttributes = "standard::type,standard::size,standard::content-type";

    /// <summary>
    /// 单独的 <c>standard::size</c>，用于 <c>Gio.FileInfo.HasAttribute</c> 判断
    /// "请求了但拿不到"与"真的是 0 字节"（空文件也是 0，两者不能混）。
    /// </summary>
    private const string SizeAttribute = "standard::size";

    /// <summary>
    /// 取 <see cref="PickedFile.Size"/> 与 <see cref="PickedFile.ContentType"/>。
    ///
    /// <para>
    /// <b>查询对象是那个 <c>Gio.File</c> 本身，不是它的路径</b>：远程（gvfs）项没有路径，
    /// 但元数据照样查得到。<b>取不到就如实给 <c>null</c></b>（两个值在契约里都可空），
    /// 所以异常全收在内部 —— 最常见的一路就是 <c>Save</c> 模式下那个<b>还不存在</b>的目标
    /// （<c>QueryInfo</c> 会抛 <c>GLib.GException</c>），而"保存到一个新文件名"是正常用法。
    /// </para>
    /// </summary>
    private static void ReadMetadata(GioFile file, out long? size, out string? contentType)
    {
        size = null;
        contentType = null;

        try
        {
            var info = file.QueryInfo(MetadataAttributes, Gio.FileQueryInfoFlags.None, null);
            if (info is null) return;

            // 目录没有"文件字节数"这个概念，也没有统一的内容类型词汇 —— 两个都如实给 null。
            if (info.GetFileType() == Gio.FileType.Directory) return;

            if (info.HasAttribute(SizeAttribute)) size = info.GetSize();

            contentType = ToMimeType(info.GetContentType());
        }
        catch (Exception)
        {
            // 见方法注释：拿不到就拿不到。
        }
    }

    /// <summary>
    /// 把 GLib 的<b>内容类型</b>换算成 MIME。
    ///
    /// <para>
    /// ⚠️ <b>这一步不能省，而且只在 Windows 上才看得出来为什么。</b>
    /// GLib 的"内容类型"在 Linux 上<b>本来就是</b> MIME（<c>image/png</c>），
    /// 在 Windows 上却是它自己的一套词汇 —— <c>[实测]</c>（GTK3 侧同一份 GLib）：
    /// 一个 <c>.png</c> 文件给出 <c>".png"</c>（带点、无斜杠），没有扩展名的给出 <c>"*"</c>。
    /// 换算器是 <c>Gio.Functions.ContentTypeGetMimeType</c>，它在 Linux 上是<b>恒等</b>的，
    /// 所以两处都调它是安全的。
    /// </para>
    ///
    /// <para>
    /// <b>为什么走 <c>Gio.Functions</c></b>（<c>[实测]</c>反射）：GirCore 0.8.1 里
    /// <b>没有</b> <c>Gio.ContentType</c> 这个类 —— 那一组 C 函数被生成到模块级静态类
    /// <c>Gio.Functions</c> 上（<c>ContentTypeGetMimeType</c> / <c>ContentTypeIsUnknown</c> / …）。
    /// 这与 旧 GTK3 桥（GtkSharp 的 <c>GLib.ContentType.XXX</c>）是<b>两种不同的摆放方式</b>，
    /// 照抄对面会编译不过。
    /// </para>
    ///
    /// <para>
    /// <c>ContentTypeIsUnknown</c> 用来把"<c>*</c>"这类坦白的未知挡成 <c>null</c>
    /// （<c>[实测]</c>：<c>IsUnknown("*") = true</c>，而换算给的是
    /// <c>application/octet-stream</c> —— 那是个像答案的非答案）。
    /// </para>
    /// </summary>
    private static string? ToMimeType(string? glibContentType)
    {
        if (string.IsNullOrEmpty(glibContentType)) return null;
        if (Gio.Functions.ContentTypeIsUnknown(glibContentType)) return null;

        return Gio.Functions.ContentTypeGetMimeType(glibContentType);
    }

    /// <summary>
    /// 文件名（不含目录），走 <c>Gio.File.GetBasename()</c>。
    ///
    /// <para>
    /// 取不到时退回整条路径 —— <see cref="PickedFile.Name"/> 的契约是"八平台都能给文件名"，
    /// 而盘根（<c>/</c>）这类路径拿不到末段，交一个空串在契约下没有意义。
    /// 连路径都没有（远程文件）时交空串：那样至少不撒谎。
    /// </para>
    /// </summary>
    private static string GetName(GioFile file, string? path)
    {
        try
        {
            var basename = file.GetBasename();
            if (!string.IsNullOrEmpty(basename)) return basename;
        }
        catch (Exception)
        {
            // 远程 / 异常路径下 GetBasename 可能拿不到，落到下面的退回。
        }

        return path ?? string.Empty;
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 GTK4 实现：<b>打开那个路径</b>。
    ///
    /// <para>
    /// <b>每次调用开一条新流</b>（契约要求可重复调用），文件不存在（Save 模式下的新建目标）
    /// 或读不了时返回 <c>null</c> —— 契约是"绝不抛"，所以异常收在内部。
    /// <c>FileShare.Read</c> 是只读共享，与 WinForms 桥同一口径。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>没有路径时返回 <c>null</c></b>（gvfs 上的远程文件）。
    /// <b>刻意不</b>去把 <c>Gio.FileInputStream</c> 包成 <c>System.IO.Stream</c>：
    /// 那是两条不同的流抽象，包一层要自己实现 <c>Read</c>/<c>Seek</c>/<c>Dispose</c> 的语义映射，
    /// 而"读一个远程文件"在契约里没有承诺 —— 如实返回 <c>null</c> 比给一个半成品流干净。
    /// </para>
    /// </summary>
    private static Task<Stream?> OpenRead(string? path)
    {
        if (string.IsNullOrEmpty(path)) return Task.FromResult<Stream?>(null);

        try
        {
            return Task.FromResult<Stream?>(
                new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }
        catch (Exception)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    // ======================= 取消的判据 =======================

    // "这次 GException 是不是用户把对话框关掉了"这段判据已抽到 GtkDialogError
    // （2026-09-21 抽的：消息框桥要用同一段，域与错误码完全一样）。
    // 它有一处读私有字段的取巧、和一条"升级 GirCore 后可整段换掉"的待办 ——
    // 留在两处就等于将来要改两处、而且很可能只改一处。

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> 之外的全部配置键 —— Mode 变化之后要重放的就是它们。
    ///
    /// <para>
    /// <b>为什么从映射表里推导而不是手写一份</b>：手写的清单会在"有人往
    /// <see cref="FileDialogMapper"/> 加了一个键"时静默过期，而那正是本清单唯一要跟上的东西。
    /// </para>
    /// </summary>
    private static readonly string[] KeysReplayedOnModeSwitch = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// <see cref="IFileDialog.Mode"/>：<b>本平台没有可写的东西</b>，但<b>重放不能省</b>。
    ///
    /// <para>
    /// GTK4 一个 <c>Gtk.FileDialog</c> 同时承载四形态，Mode <b>只在
    /// <see cref="ShowAsync"/> 时决定调哪个方法</b>，不落到任何属性上；
    /// 也因此<b>不需要</b> WinForms 那套"换对象"的机制。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>但"不需要换对象"不等于"什么都不用做"</b>：本桥有<b>与 Mode 相关的映射</b> ——
    /// <see cref="MapFilters"/> 在 <c>SelectFolder</c> 清除过滤器；
    /// <see cref="MapSuggestedFileName"/> 只在 <c>Save</c> 下写 <c>InitialName</c>
    /// （契约规定的"仅 Save 有效"）。而属性映射只在属性<b>变化</b>时跑，
    /// 于是 <c>{ SuggestedFileName = "x", Mode = Save }</c> 会丢掉那个名字，
    /// 而 <c>{ Mode = Save, SuggestedFileName = "x" }</c> 不会 ——
    /// 一个完全取决于对象初始化器书写顺序的隐蔽缺陷（探针实测抓到过，
    /// 与 WinForms 桥记的那处同源）。
    /// </para>
    ///
    /// <para>
    /// 修法与 WinForms 桥一致：<b>重放全部配置键</b>。所有映射都是幂等的
    /// （每个都从虚拟视图的当前状态重算），所以重放没有副作用，只是把"当前状态"
    /// 重新向原生对象对齐一遍。清单从映射表推导，加键不会漏。
    /// </para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;

        foreach (var key in KeysReplayedOnModeSwitch) h.UpdateValue(key);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/>：<b>也没有可写的属性，空映射</b>。
    /// 它和 <see cref="IFileDialog.Mode"/> 一起决定走 <c>OpenAsync</c> 还是
    /// <c>OpenMultipleAsync</c>（选文件夹同理走 <c>SelectFolderAsync</c> 或
    /// <c>SelectMultipleFoldersAsync</c>），见 <see cref="ShowAsync"/> 里的分派。
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.Title"/> → <c>Gtk.FileDialog.Title</c>。
    ///
    /// <para>
    /// 契约默认值是 <c>null</c>（不干预，用平台默认标题），而 GTK4 的"平台默认标题"本身就是
    /// <c>NULL</c> —— 所以 <c>null</c> 时<b>不写这个属性</b>：原生保持 NULL，正是契约要的状态。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>不能靠"写 null"来达成同一件事</b>（本桥初版就是这么写的，实测被推翻）：
    /// <c>gtk_file_dialog_set_title</c> 带 <c>title != NULL</c> 的断言 —— 属性标 <c>nullable</c>
    /// 是说"可以不设"，<b>不是说 setter 收 null</b>。实测写 <c>null</c> 的结果是
    /// <b>值原样不动</b>（压根没清空）外加往 stderr 刷一行 <c>Gtk-CRITICAL</c>：
    /// 目的没达到，还平白制造噪音。
    /// </para>
    ///
    /// <para>
    /// 由此留下一处<b>如实的平台局限</b>：GTK4 没有把标题"还原成 NULL 默认"的入口 ——
    /// <c>SetProperty("title", null)</c> 在 GirCore 上直接抛 <c>NullReferenceException</c>；
    /// 写空串则被接受但落成<b>空标题</b>（实测读回 <c>""</c>，而 <c>null</c> 与 <c>""</c> 在 GTK 里
    /// 是两个不同的值），那比平台默认标题更糟，与 WinForms 桥记的那条同理。
    /// 所以"先设标题、再置回 <c>null</c>"在本平台<b>保留上一次的标题</b>，而非还原默认；
    /// 最常见的"从没设过"这条路径不受影响。
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View is not { } native) return;

        // null = 不干预，原生保持 NULL（= GTK 的默认标题）。写 null 会被断言挡下，理由见上。
        if (dialog.Title is { } title) native.Title = title;
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>Gtk.FileDialog.Filters</c>
    /// （一个装 <c>Gtk.FileFilter</c> 的 <c>Gio.ListStore</c>）。
    ///
    /// <para>
    /// <b>GTK 能吃两个切面</b>（这是它与 WinForms 的关键差别，也是本桥的过滤器比 WinForms 保真的原因）：
    /// 扩展名走 <c>AddSuffix</c>、MIME 走 <c>AddMimeType</c>。
    /// 因此"只有 MIME 没有扩展名"的过滤器在<b>本平台不会被丢弃</b> ——
    /// WinForms 桥那条"整条丢弃"的规则是本平台能力所限，不是契约要求。
    /// </para>
    ///
    /// <para>
    /// <b>UTI 切面如实忽略</b>：<c>ContentTypes</c> 是 Apple 平台的东西，
    /// GTK 没有对应概念（与 <c>ContentTypesAreDerived</c> 那条"由 Apple 平台现算"的说明一致 ——
    /// 这里连推都不必推）。
    /// </para>
    ///
    /// <para>
    /// <b>每次重建整个 ListStore</b>：GTK 侧没有"改一条"的入口，而过滤器的条数通常是个位数，
    /// 重建比维护差量简单得多，也不会漏掉 <c>DefaultFilter</c> 指向旧对象那种陈旧引用。
    /// </para>
    ///
    /// <para>
    /// 拼装规则（含"表达不了就丢弃"）写在 <see cref="BuildFilterModel"/> 上。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View is not { } native) return;

        if (dialog.Mode == FileDialogMode.SelectFolder)
        {
            native.DefaultFilter = null;
            native.Filters = GioListStore.New(GtkFileFilter.GetGType());
            return;
        }

        native.Filters = BuildFilterModel(dialog.Filters);
    }

    /// <summary>
    /// 把过滤器集合拼成 <c>Gio.ListStore</c>。
    ///
    /// <para>
    /// <b>三条规则</b>（与 WinForms 桥一一对应，只是第 2 条的结论不同）：
    /// </para>
    /// <list type="number">
    /// <item><b>集合为空 → 空列表</b>。空 <c>Filters</c> 在 GTK 里的行为就是"不过滤"，
    /// 与契约的"不过滤"一致。刻意不塞一条 <c>"*"</c> —— 那是凭空发明一条过滤器。</item>
    /// <item><b>扩展名切面为空</b>：三面皆空 = 不过滤，落成一条匹配 <c>*</c> 的过滤器
    /// （契约的"等价于 <c>*</c>"）；只有 MIME / UTI 没有扩展名 = 只要 MIME 非空，
    /// 本平台就能如实表达（<c>AddMimeType</c>），<b>不丢弃</b>；
    /// 连 MIME 都没有（只剩 UTI）= 本平台表达不了，整条丢弃。</item>
    /// <item><b>显示名为空</b>：GTK 的过滤条目是 "Combo 里的一行"，没有名字会显示成空白行。
    /// 这时用<b>扩展名列表本身</b>当标签（<c>*.png; *.jpg</c>）—— 它如实描述了这一条过滤什么，
    /// 比一行空白有用，也没有改变任何过滤语义（同 WinForms 桥的姿态：
    /// 桥为平台的表达限制做适配，而不是把限制原样透传给用户）。</item>
    /// </list>
    /// </summary>
    private static GioListStore BuildFilterModel(FileTypeFilterCollection filters)
    {
        var store = GioListStore.New(GtkFileFilter.GetGType());

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            var native = GtkFileFilter.New();
            var suffixes = new List<string>();
            var hasMime = false;

            foreach (var extension in filter.Extensions)
            {
                var suffix = NormalizeSuffix(extension);
                if (suffix.Length == 0) continue;
                if (!suffixes.Contains(suffix)) suffixes.Add(suffix);
                native.AddSuffix(suffix);
            }

            foreach (var mimeType in filter.MimeTypes)
            {
                if (string.IsNullOrWhiteSpace(mimeType)) continue;
                native.AddMimeType(mimeType.Trim());
                hasMime = true;
            }

            var unrestricted = filter.IsUnrestricted;

            // 本平台表达不了的那一条：扩展名与 MIME 都没有，只剩 UTI（或什么都没有且不是"不过滤"）。
            if (suffixes.Count == 0 && !hasMime)
            {
                if (!unrestricted) continue;
                native.AddPattern("*");
            }

            native.Name = GetLabel(filter, suffixes);

            store.Append(native);
        }

        return store;
    }

    /// <summary>
    /// 归一化一个扩展成 GTK 的 <b>suffix</b> 形式：去首尾空白、<b>去掉前导点</b>。
    ///
    /// <para>
    /// <b>为什么是"去点"而不是 WinForms 那样的"补点"</b>：两个平台的语法正好相反 ——
    /// WinForms 的模式串是 <c>*.png</c>（<b>要</b>点），而 GTK 的 <c>add_suffix</c>
    /// 官方文档给的例子是 <c>add_suffix (filter, "sub")</c>（<b>不要</b>点，
    /// 它内部按 <c>*.sub</c> 匹配）。契约的扩展名切面是<b>带点</b>的，
    /// 所以到这里要剥掉 —— 不剥会得到一个匹配 <c>*..png</c> 的过滤器，
    /// 表现为"过滤器一选就空了"，而不是报错。
    /// </para>
    ///
    /// <para>
    /// <b>多后缀（<c>.tar.gz</c>）直通</b>：官方文档明确"Filters with multiple dots are allowed"，
    /// 所以 GTK 不需要 WinForms 那个 <c>SupportMultiDottedExtensions</c> 之类的开关。
    /// </para>
    ///
    /// <para>
    /// <b>大小写</b>：官方文档原文 —— "In contrast to pattern matches, suffix matches are
    /// <b>always</b> case-insensitive"。所以 <c>*.PNG</c> 与 <c>*.png</c> 在本平台是同一条，
    /// 契约里刻意保留的"大小写不同就算两条"在这里会被平台归一 ——
    /// 这是平台行为，不是桥在去重（去重只发生在同一份切面里重复写同一个后缀时）。
    /// </para>
    /// </summary>
    private static string NormalizeSuffix(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return string.Empty;

        var trimmed = extension.Trim();
        return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed.Substring(1) : trimmed;
    }

    /// <summary>过滤条目的显示名（空则用后缀列表，理由见 <see cref="BuildFilterModel"/>）。</summary>
    private static string GetLabel(FileTypeFilter filter, List<string> suffixes)
    {
        if (!string.IsNullOrWhiteSpace(filter.Name)) return filter.Name;

        if (suffixes.Count == 0) return "*";

        var patterns = new List<string>();
        foreach (var suffix in suffixes) patterns.Add("*." + suffix);
        return string.Join("; ", patterns);
    }

    /// <summary>
    /// 初始位置：<see cref="IFileDialog.InitialDirectory"/> 与
    /// <see cref="IFileDialog.SuggestedStartLocation"/> 落到同一个 <c>InitialFolder</c>。
    ///
    /// <para>
    /// <b>优先路径</b>（契约里定的："路径更具体，优先它"）：给了文件系统路径就用它；
    /// 没给才把抽象位置解析成路径。GTK 的 <c>InitialFolder</c> 吃的就是 <c>Gio.File</c>，
    /// 而"路径 → Gio.File"有官方入口 <c>Gio.Functions.FileNewForPath</c>。
    /// </para>
    ///
    /// <para>
    /// <b>为 <c>null</c> 时不写这个属性</b>：<c>InitialFolder</c> 的绑定标注是
    /// <b>NotNull</b>（实测），而且"不干预"本来就该是彻底的沉默 ——
    /// 与全框架对可降级项的态度一致。
    /// </para>
    /// </summary>
    private static void MapStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View is not { } native) return;

        var path = ResolveStartDirectory(dialog);
        if (path is null) return;

        native.InitialFolder = Gio.Functions.FileNewForPath(path);
    }

    /// <summary>
    /// 算出要写进 <c>InitialFolder</c> 的路径；<c>null</c> 表示"不干预"。
    /// </summary>
    private static string? ResolveStartDirectory(IFileDialog dialog)
    {
        if (!string.IsNullOrWhiteSpace(dialog.InitialDirectory)) return dialog.InitialDirectory;

        if (dialog.SuggestedStartLocation == FilePickerLocation.Unspecified) return null;

        return ResolveLocation(dialog.SuggestedStartLocation);
    }

    /// <summary>
    /// 抽象位置 → 目录路径。取不到（该档在本平台没有对应目录、或目录不存在）时返回 <c>null</c>，
    /// 由调用方退回"不干预"。
    ///
    /// <para>
    /// <b>先问 .NET，再问 $HOME</b>：<c>Environment.GetFolderPath</c> 在 Linux 上对
    /// <c>MyDocuments</c> / <c>MyPictures</c> 这几档<b>可能给空串</b>（它要读 XDG 配置，
    /// 缺配置时就没有答案），而 Linux 桌面上这些目录的实际名字是固定的
    /// （<c>Documents</c> / <c>Desktop</c> / <c>Downloads</c> / …，翻译只影响显示名）。
    /// 于是第二手是"$HOME + 约定名"，并且<b>只在它确实存在时才采纳</b> ——
    /// 交出一个不存在的路径等于什么都没说。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>本机无法验证这一支</b>：开发机是 Windows，这里的第二手路径只在
    /// Linux 上才会真正走到。GTK4 的人工验收清单里已把它列为待验项。
    /// </para>
    /// </summary>
    private static string? ResolveLocation(FilePickerLocation location)
    {
        var folder = Environment.GetFolderPath(location switch
        {
            // DesktopDirectory 而不是 Desktop：后者是虚拟桌面（"所有用户的桌面"那个合成视图），
            // 文件对话框要的是磁盘上那个真正的桌面目录。
            FilePickerLocation.Desktop => Environment.SpecialFolder.DesktopDirectory,
            FilePickerLocation.Documents => Environment.SpecialFolder.MyDocuments,
            FilePickerLocation.Pictures => Environment.SpecialFolder.MyPictures,
            FilePickerLocation.Music => Environment.SpecialFolder.MyMusic,
            FilePickerLocation.Videos => Environment.SpecialFolder.MyVideos,
            // "本机 / 卷入口"在 GTK 的对话框里没有对应物（它不是一条路径），
            // 于是这一档如实降级为"不干预" —— 绝不猜一个目录出来充数。
            _ => Environment.SpecialFolder.MyComputer,
        });

        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) return folder;

        return ResolveHomeFallback(location);
    }

    /// <summary>
    /// 第二手：<c>$HOME</c> 下的约定目录名。<b>只在该目录确实存在时才采纳</b>。
    /// 目录名用的是磁盘上的固定名字（<c>Documents</c> / <c>Downloads</c> / …）——
    /// 显示名随系统语言变，磁盘名不变，而 <c>InitialFolder</c> 要的是路径。
    /// </summary>
    private static string? ResolveHomeFallback(FilePickerLocation location)
    {
        var name = location switch
        {
            FilePickerLocation.Desktop => "Desktop",
            FilePickerLocation.Documents => "Documents",
            FilePickerLocation.Downloads => "Downloads",
            FilePickerLocation.Pictures => "Pictures",
            FilePickerLocation.Music => "Music",
            FilePickerLocation.Videos => "Videos",
            _ => null,
        };

        if (name is null) return null;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(home)) return null;

        var candidate = Path.Combine(home, name);

        // XDG 允许把目录搬到别处（~/.config/user-dirs.dirs）。本框架**刻意不去解析它**：
        // 那是一份需要按会话读取、还会被用户改写的配置，为一条"建议起点"去维护它不划算。
        // 约定名不存在就如实退回"不干预"。
        return Directory.Exists(candidate) ? candidate : null;
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>Gtk.FileDialog.InitialName</c>。
    ///
    /// <para>
    /// <b>只在保存模式生效</b>（契约如此）：打开 / 选文件夹时用户选的是<b>已存在</b>的项，
    /// 没有"建议一个新名字"这回事。
    /// </para>
    ///
    /// <para>
    /// 为 <c>null</c> 时<b>不写</b>这个属性：<c>InitialName</c> 的绑定标注是 <c>Nullable</c>，
    /// 但"不干预"与"写一个空名字"是两回事，前者才是契约的意思。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (dialog.Mode != FileDialogMode.Save) return;
        if (handler.PlatformView?.View is not { } native) return;

        var name = dialog.SuggestedFileName;
        if (!string.IsNullOrEmpty(name)) native.InitialName = name;
    }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/> → <c>Gtk.FileDialog.AcceptLabel</c>。
    ///
    /// <para>
    /// ★ <b>这是 GTK4 比 WinForms 多出来的那一格</b>：WinForms 的两个原生对话框都没暴露
    /// "确认按钮文案"（Vista 的 <c>IFileDialog::SetOkButtonLabel</c> 没被 <c>System.Windows.Forms</c>
    /// 暴露），所以那里只能登记空映射；GTK4 有 <c>AcceptLabel</c> 这个一等属性，
    /// 于是契约里这一项在本平台<b>真的落地</b>。
    /// </para>
    ///
    /// <para>
    /// 为 <c>null</c> 时<b>真的写 <c>null</c></b>（= 回到平台默认文案"打开"/"保存"）——
    /// 这里与 <see cref="MapTitle"/> 不同，是实测过的差别：<c>gtk_file_dialog_set_accept_label</c>
    /// <b>接受 NULL</b>（实测写 null 后读回 null，且无 <c>Gtk-CRITICAL</c>），
    /// 所以"清空"这一动作在本属性上是真能生效的，不必像 <see cref="MapTitle"/> 那样回避。
    /// </para>
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View is { } native) native.AcceptLabel = dialog.CommitButtonText;
    }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>GTK4 上如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"，而是查清了：<c>Gtk.FileDialog</c> 的属性表里<b>没有任何视图模式项</b>
    /// （实测：只有 <c>AcceptLabel</c> / <c>DefaultFilter</c> / <c>Filters</c> /
    /// <c>InitialFile</c> / <c>InitialFolder</c> / <c>InitialName</c> / <c>Modal</c> / <c>Title</c>），
    /// GTK4 的文档也没给这个能力 —— 它的文件选择器把"怎么显示"交给了左栏的视图切换按钮，
    /// 那是用户的选择，不是应用能设的偏好。
    /// </para>
    ///
    /// <para>保留空映射的理由同 <see cref="MapMode"/>：让"本桥考虑过这个键"在代码里可查。</para>
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }
}
