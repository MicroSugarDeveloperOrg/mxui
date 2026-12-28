using AppKit;
using Foundation;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名。
// 所以这里与其余各桥一样写全限定名。
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.macOS.FileDialogPlatform>>;
using UniformTypeIdentifiers;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="IFileDialog"/> 的 macOS 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择，三种模式落到
/// <c>NSOpenPanel</c>（打开 / 选目录两个形态）与 <c>NSSavePanel</c>（保存）上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：入口全在
/// <c>AppKit</c> / <c>UniformTypeIdentifiers</c> 里，随本工程的目标框架（<c>net10.0-macos</c>）一起到手。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Filters</c> → <c>AllowedContentTypes</c>（<b>UTI</b>）、
/// <c>AllowMultiple</c> → <c>AllowsMultipleSelection</c>（仅打开形态）、
/// <c>SuggestedFileName</c> → <c>NameFieldStringValue</c>（仅保存形态，按模式分流）、
/// <c>InitialDirectory</c> 与 <c>SuggestedStartLocation</c>（两者都落到 <c>DirectoryUrl</c>）、
/// <c>Title</c> → <c>Title</c>、<c>CommitButtonText</c> → <c>Prompt</c></description></item>
/// <item><term>如实无落地位</term>
/// <description><c>ViewMode</c> —— <c>NSOpenPanel</c> 的界面里确实有个"列表 / 图标"切换，
/// 但类型上<b>没有</b>对应的公开成员（<c>[实测]</c>：<c>NSSavePanel</c> 的成员表里只有
/// <c>ShowsHiddenFiles</c> / <c>IsExpanded</c> 这类，没有视图模式）——
/// 用空映射登记，让"本桥考虑过这个键"在代码里可查。</description></item>
/// <item><term>只在部分模式生效</term>
/// <description><c>AllowMultiple</c> 在保存形态下没有落地位（<c>NSSavePanel</c> 上根本没有这个成员）、
/// <c>SuggestedFileName</c> 只在保存形态有意义、<c>Filters</c> 在选目录形态下没有要表达的东西 ——
/// 三者都<b>按模式分流</b>，写在各自的映射里（与 GTK3 桥同一处置）。</description></item>
/// </list>
///
/// <para>
/// ★ <b>本桥的呈现一律走 <c>Begin</c> / <c>BeginSheet</c>，绝不走 <c>RunModal</c></b>。<c>RunModal</c> 会占住 UI 线程跑一个嵌套模态循环；
/// 而 <c>Begin*</c> 是"提交就返回、完成后回调"的真异步形态 ——
/// 于是本桥的 <c>TaskCompletionSource</c> 是<b>名副其实</b>的
/// （与 WinForms / GTK3 那两处"UI 线程上本就阻塞，套 TCS 就是假异步"正好相反）。
/// ★ 有宿主窗口时走 <c>BeginSheet</c> —— sheet 依附宿主窗口才是 macOS 的正确观感；
/// 拿不到窗口才退回无宿主的 <c>Begin</c>。
/// </para>
///
/// <para>
/// <b>结果一侧</b>：<c>Path</c> 是真实的文件系统路径；<c>Size</c> / <c>ContentType</c>
/// 走 <c>NSUrl</c> 的资源值（目录那两格如实 <c>null</c>；保存的新目标还不存在也如实 <c>null</c>）；
/// 读内容必须走 <b>security scope</b>，而 Start/Stop 的配对由
/// <c>PickedFile.OpenReadAsync</c> 内部完成（见 <c>SecurityScopedStream</c>）。
/// </para>
///
/// <para>
/// ⚠️ <b>本机（Windows）只能做到"编译级 + 元数据探针"验证</b> —— Apple 运行时在开发机上跑不起来，
/// 所以呈现路径、security scope、sheet 依附三者都<b>未经实机验收</b>。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生面板。<b>本桥的映射真的写到原生对象上</b>（与 iOS 桥那套"写进配置盒子"不同）——
    /// macOS 的面板支持后设属性，所以走的是与 WinForms / WinUI / Android 同一形状：
    /// 换对象 + 重放。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Filters)] = MapFilters,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            // 两个键指向同一个映射：初始位置在两个属性上表达（精确路径 / 抽象位置），
            // 但落到平台侧只有一个 DirectoryUrl —— 谁变化都重算一次同一个值。
            [nameof(IFileDialog.InitialDirectory)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapStartLocation,
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,

            // —— 如实无落地位的那一个 ——
            [nameof(IFileDialog.ViewMode)] = MapViewMode,

            // —— 换对象的那一个（真正干活的重放在换对象之后由框架触发） ——
            [nameof(IFileDialog.Mode)] = MapMode,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素。与 WinForms / WinUI / Android 同形：先造一个空的持有物，
    /// 原生面板在第一次访问 <c>Native</c> 时按当时的模式懒建。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>
    /// 接上时把 <c>Mode</c> 对齐一次 —— 虚拟视图可能是<b>先设好 Mode 再挂 handler</b> 的，
    /// 那样 <c>Mode</c> 的属性映射已经跑过（在还没有持有物的时候），不能不补。
    ///
    /// <para>此时对象<b>一定</b>还没建（本类型懒创建，而这是第一次接通），所以无需重放。</para>
    /// </summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView)
    {
        if (platformView.View is { } platform) platform.AlignTo(virtualView.Mode);
    }

    /// <summary>没有额外收尾：断开时由 <c>PlatformView</c> 的释放动作通知持有物。</summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的面板。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现面板并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：AppKit 的一切都必须在主线程上做，所以不在主线程时经
    /// <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作封送过去 ——
    /// 用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，于是"等用户"这段时间
    /// 仍然<b>不占用</b>主线程。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>
    /// （"这次呈现起不来"，不是空结果 —— 后者会被当成"用户取消"，那是个假话）。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<FileDialogResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        if (dispatcher is null || !dispatcher.IsInvokeRequired) return ShowCoreAsync(owner);

        return dispatcher.InvokeAsync(() => ShowCoreAsync(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在主线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<FileDialogResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        IFileDialog? dialog;
        try
        {
            // ⚠️ 泛型 ViewHandler 的 VirtualView 在未装配时是**抛异常**而非返回 null（既有事实）。
            dialog = VirtualView;
        }
        catch (Exception)
        {
            return null;
        }

        if (dialog is null) return null;

        // ★ 宿主是"必需"而不是"归属提示"：没有 NSWindow 就没有主线程上的窗口层
        // —— 与 WinUI（要 hwnd）/ iOS（要 UIViewController）同一条硬要求，
        // 只是这里退路的形状不同：macOS 存在 `Begin`（无宿主的应用模态），见下。
        var window = MacOwnerWindowResolver.Resolve(owner);

        // ★ 每次呈现前强制重建原生面板：复用同一个 NSSavePanel 做 sheet 时，
        // 第二次 BeginSheet 会静默失败（面板仍附着于宿主窗口，回调永不触发），
        // 导致 _isShowing 永久卡在 true、之后所有呈现都被挡掉。
        // 重建后重放全部配置键（配置在 IFileDialog 上，不在面板上）。
        if (platform.ResetForReuse())
        {
            foreach (var key in KeysReplayedOnModeSwitch)
                UpdateValue(key);
        }

        var panel = platform.Native;
        if (panel is null) return null;
        var mode = dialog.Mode;

        _isShowing = true;
        try
        {
            var completion = new TaskCompletionSource<PickOutcome>();

            // 有窗口就附成 sheet（macOS 的正确观感），没有才退回应用模态的 Begin。
            // 两者都是"提交即返回、完成后回调"—— 所以这里的 TCS 不是假异步。
            // ⚠️ 回调参数是 **nint** 而不是 NSModalResponse（`[实测]`：
            // `NSSavePanelComplete` 的签名是 `void (nint)`）—— 所以这里显式转一次。
            if (window is not null)
                panel.BeginSheet(window, response => Complete(completion, panel, (NSModalResponse)response));
            else
                panel.Begin(response => Complete(completion, panel, (NSModalResponse)response));

            var outcome = await completion.Task.ConfigureAwait(true);

            // 取消 = 一个明确、正常的答案，交空结果而不是 null。
            if (outcome.Canceled) return new FileDialogResult(Array.Empty<PickedFile>());

            return Collect(mode, outcome.Urls);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 面板收尾时的回调：把结果搬进 <paramref name="completion"/>。
    ///
    /// <para>
    /// ⚠️ <b>取 URL 必须在这里做</b>（而不是 <c>await</c> 之后）：面板的 <c>Url</c> / <c>Urls</c>
    /// 描述的是"这一次会话的结果"，此刻读才有意义。
    /// </para>
    /// </summary>
    private static void Complete(TaskCompletionSource<PickOutcome> completion, NSSavePanel panel, NSModalResponse response)
    {
        if (response != NSModalResponse.OK)
        {
            completion.TrySetResult(new PickOutcome(true, Array.Empty<NSUrl>()));
            return;
        }

        completion.TrySetResult(new PickOutcome(false, CollectUrls(panel)));
    }

    /// <summary>
    /// 从面板取出这一次选中的 URL。
    ///
    /// <para>
    /// <b>两条路按类型分流</b>：<c>NSOpenPanel</c> 有多选，结果在 <c>Urls</c> 上；
    /// <c>NSSavePanel</c> 只有一个落点，在 <c>Url</c> 上（<b>它是基类的成员</b>，
    /// 所以两个形态都能读，只是保存形态只有一项）。
    /// </para>
    /// </summary>
    private static NSUrl[] CollectUrls(NSSavePanel panel)
    {
        if (panel is NSOpenPanel open) return open.Urls ?? Array.Empty<NSUrl>();

        return panel.Url is { } url ? new[] { url } : Array.Empty<NSUrl>();
    }

    // ★ 宿主解析已搬到 MacOwnerWindowResolver（2026-09-21，写消息框桥时抽出，纯搬迁）——
    // 消息框要的是同一条三步判据，留在两处将来就要改两处。

    // ======================= 取结果 =======================

    /// <summary>一次面板会话的结果：取消 / 选中的 URL。</summary>
    private readonly struct PickOutcome
    {
        public PickOutcome(bool canceled, NSUrl[] urls)
        {
            Canceled = canceled;
            Urls = urls;
        }

        public bool Canceled { get; }

        public NSUrl[] Urls { get; }
    }

    /// <summary>
    /// 把选中的 URL 收成契约的结果。
    ///
    /// <para>
    /// <b>选目录形态</b>：用户选的是<b>目录</b>，所以 <c>Size</c> / <c>ContentType</c>
    /// 如实 <c>null</c>，<c>OpenReadAsync</c> 恒 <c>null</c>（目录不是可读的文件流）。
    /// </para>
    ///
    /// <para><b>打开与保存形态</b>：一项一条，元数据问 <c>NSUrl</c> 的资源值。</para>
    /// </summary>
    private static FileDialogResult Collect(FileDialogMode mode, IReadOnlyList<NSUrl> urls)
    {
        if (mode == FileDialogMode.SelectFolder)
        {
            var folders = new List<PickedFile>(urls.Count);

            foreach (var url in urls)
            {
                folders.Add(new PickedFile(
                    url.Path,
                    url.LastPathComponent ?? string.Empty,
                    null,
                    null,
                    () => Task.FromResult<Stream?>(null), null, PickedFileBookmarkProvider.CreateAccess(url, true, false)));
            }

            return new FileDialogResult(folders);
        }

        var files = new List<PickedFile>(urls.Count);

        foreach (var url in urls)
        {
            ReadMetadata(url, out var size, out var contentType);

            files.Add(new PickedFile(
                url.Path,
                url.LastPathComponent ?? string.Empty,
                size,
                contentType,
                () => OpenRead(url),
                mode == FileDialogMode.Save ? (source, token) => PickedFileAppleStorage.SaveAsync(url, source, token) : null,
                PickedFileBookmarkProvider.CreateAccess(url, false, mode == FileDialogMode.Save)));
        }

        return new FileDialogResult(files);
    }

    /// <summary>
    /// 取大小与内容类型（都走 <c>NSUrl</c> 的资源值 —— <b>只读元数据</b>，不把文件打开一遍）。
    ///
    /// <para>
    /// ⚠️ <b>整个过程包在 security scope 里</b>：选中的文件可能在应用沙盒之外，
    /// 而沙盒外的文件<b>不进入作用域就连元数据都读不到</b>（读出来是"没有这个文件"，
    /// 那会把 <c>Size</c> 误报成 <c>null</c>）。这里的 Start/Stop 是<b>临时配对</b>，
    /// 与 <c>PickedFile.OpenReadAsync</c> 那条"流活着期间持有作用域"是两件事，各自配对、互不影响。
    /// </para>
    ///
    /// <para>
    /// <b>目录</b>先行返回（两个值都是 <c>null</c>）：目录没有"文件字节数"这个概念，
    /// 也没有统一的内容类型词汇 —— 与其余各桥同一条收敛规则。
    /// <b>保存的新目标</b>同理（文件还不存在，资源值取不到，自然落 <c>null</c>）。
    /// </para>
    ///
    /// <para>取不到一律 <c>null</c>，绝不抛（两个值在契约里本来就是可空的）。</para>
    /// </summary>
    private static void ReadMetadata(NSUrl url, out long? size, out string? contentType)
    {
        size = null;
        contentType = null;

        using var scope = new SecurityScope(url);

        try
        {
            if (GetResource(url, NSUrl.IsDirectoryKey) is NSNumber directory && directory.BoolValue)
                return;

            if (GetResource(url, NSUrl.FileSizeKey) is NSNumber length)
            {
                // ⚠️ 负数不是"大小"，是平台的"我不知道"。交给调用方一个负数会让它算出负的进度。
                var value = length.LongValue;
                if (value >= 0) size = value;
            }

            contentType = ToContentType(url);
        }
        catch (Exception)
        {
            // 见方法注释：拿不到就拿不到。
        }
    }

    /// <summary>读一个 <c>NSUrl</c> 资源值，取不到交 <c>null</c>（不抛）。</summary>
    private static NSObject? GetResource(NSUrl url, NSString key)
    {
        try
        {
            return url.TryGetResource(key, out var value) ? value : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 取内容类型并换算成 MIME。
    ///
    /// <para>
    /// <b>只问 <c>NSURLContentTypeKey</c> 一个键</b>：更早的系统上还有个
    /// <c>NSURLTypeIdentifierKey</c>（给 UTI 字符串），但它<b>自 macOS 11 起已过时</b>
    /// （<c>[实测]</c>，报文直说 "Use 'ContentTypeKey' instead."），
    /// 而 <c>ContentTypeKey</c> 与 <c>UTType</c> 都是 macOS 11+ ——
    /// 本工程的 <c>SupportedOSPlatformVersion</c> 已在那一档之上，所以"两个都收"没有意义，
    /// 收进来只会多一条 CA1422。取不到就如实 <c>null</c>（契约允许缺值）。
    /// </para>
    ///
    /// <para>⚠️ 属性名是 <c>PreferredMimeType</c>（<c>Mime</c> 这个拼法，<c>[实测]</c>），
    /// 不是 <c>PreferredMIMEType</c> —— Apple 原文写的是全大写 MIME，绑定把它改成了 PascalCase。</para>
    /// </summary>
    private static string? ToContentType(NSUrl url)
    {
        // 拿到的就是 UTType 对象（macOS 11+ 的 NSURLContentTypeKey 语义）；
        // 万一某个实现给回字符串（老 UTI），也过一次换算 —— 两个分支共用同一条降级。
        var value = GetResource(url, NSUrl.ContentTypeKey);

        if (value is UTType type) return type.PreferredMimeType;

        return value is NSString identifier ? SafeMimeType(identifier.ToString()) : null;
    }

    /// <summary>UTI 字符串 → MIME（认不出就 <c>null</c>）。</summary>
    private static string? SafeMimeType(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier)) return null;

        try
        {
            return UTType.CreateFromIdentifier(identifier)?.PreferredMimeType;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// <c>PickedFile.OpenReadAsync</c> 的 macOS 实现：<b>进入 security scope、开一条文件流</b>，
    /// 并把 <c>Stop</c> 绑在流的释放上。
    ///
    /// <para>
    /// <b>每次调用开一条新流、各自配对</b>（契约要求可重复调用，见
    /// <c>PickedFile.OpenReadAsync</c> 的说明）—— 所以这里每次都要
    /// <c>StartAccessingSecurityScopedResource()</c> 一次，而不是"进过一次就一直开着"。
    /// </para>
    ///
    /// <para>
    /// <b>Start 返回 <c>false</c> 不是失败</b>：它表示"这个 URL 本来就不在安全作用域里"
    /// （沙盒内的文件就是这样）。此时<b>照样开流</b>，只是不需要 Stop —— 把 <c>false</c>
    /// 当失败会把"读取应用自己临时目录里的文件"这种正常情形一并挡掉。
    /// </para>
    ///
    /// <para>打不开（文件被删、没有权限）时返回 <c>null</c> —— 契约是"绝不抛"。</para>
    /// </summary>
    private static Task<Stream?> OpenRead(NSUrl url)
    {
        var started = false;

        try
        {
            started = url.StartAccessingSecurityScopedResource();

            var path = url.Path;
            if (path is null)
            {
                ReleaseScope(url, started);
                return Task.FromResult<Stream?>(null);
            }

            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

            return Task.FromResult<Stream?>(
                new SecurityScopedStream(stream, () => ReleaseScope(url, started)));
        }
        catch (Exception)
        {
            // 开流失败也必须把已经拿到的那个作用域还回去，否则配额会被一点点吃掉。
            ReleaseScope(url, started);
            return Task.FromResult<Stream?>(null);
        }
    }

    /// <summary>还回安全作用域（<b>只在真的拿到过时才还</b>）。绝不抛。</summary>
    private static void ReleaseScope(NSUrl url, bool started)
    {
        if (!started) return;

        try
        {
            url.StopAccessingSecurityScopedResource();
        }
        catch (Exception)
        {
            // 还回去失败没有补救手段，也不该让读取路径因此炸掉。
        }
    }

    /// <summary>
    /// 一次临时的安全作用域（<c>using</c> 用）：构造时 Start，释放时 Stop。
    ///
    /// <para>
    /// 与 <c>SecurityScopedStream</c> 的区别是<b>生命周期绑在什么上</b>：
    /// 这里绑在一段同步代码上（读元数据用），那里绑在"调用方拿着的那条流"上。
    /// 两者各自配对，不会互相干扰（每次 Start 各自要一次 Stop）。
    /// </para>
    /// </summary>
    private sealed class SecurityScope : IDisposable
    {
        private readonly NSUrl _url;
        private readonly bool _started;

        public SecurityScope(NSUrl url)
        {
            _url = url;
            _started = TryStart(url);
        }

        public void Dispose() => ReleaseScope(_url, _started);

        private static bool TryStart(NSUrl url)
        {
            try
            {
                return url.StartAccessingSecurityScopedResource();
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    // ======================= 过滤器拼装 =======================

    /// <summary>
    /// 把过滤器集合拼成 <c>UTType[]</c>。
    ///
    /// <para>
    /// <b>消费规则与契约里那条明文一致</b>（见 <c>FileTypeFilter.ContentTypesAreDerived</c>）：
    /// <c>ContentTypes</c> 非空就用它；为空<b>且</b>该标志为真<b>且</b><c>Extensions</c> 非空，
    /// 才去现算。现算走 Apple 的官方桥 <c>UTType.CreateFromExtension</c> ——
    /// 于是本框架<b>不必维护"扩展名 → UTI"的映射表</b>（那必然是一份会过期的知识）。
    /// </para>
    ///
    /// <para>
    /// <b>MIME 切面如实忽略</b>：macOS 的面板只认 UTI，把 <c>image/png</c>
    /// 塞给它不会被理解（与 Android 恰好相反：那边只认 MIME）。
    /// </para>
    ///
    /// <para>
    /// <b>与 iOS 桥逐字同源</b>（同一套 Apple 语义），差别只有一处：
    /// <b>这里不做版本分流</b> —— <c>AllowedContentTypes</c> 与 <c>UTType</c> 都是 macOS 11+，
    /// 而本工程的 <c>SupportedOSPlatformVersion</c> 已经在那一档之上
    /// （见 <c>Mxui.macOS.csproj</c>；不判版本不会吃 CA1416）。
    /// </para>
    /// </summary>
    internal static UTType[] BuildContentTypes(FileTypeFilterCollection filters)
    {
        var types = new List<UTType>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            foreach (var raw in filter.ContentTypes)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                Add(types, seen, () => UTType.CreateFromIdentifier(raw.Trim()));
            }

            // 只有"由扩展名派生"那一条捷径才会走到这里（理由见契约里的说明）。
            if (!filter.ContentTypesAreDerived) continue;

            foreach (var raw in filter.Extensions)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;

                // UTType.CreateFromExtension 吃的是**不带点**的扩展名。
                var extension = raw.Trim().TrimStart('.');
                if (extension.Length == 0) continue;

                Add(types, seen, () => UTType.CreateFromExtension(extension));
            }
        }

        return types.ToArray();
    }

    /// <summary>把一个 UTType 收进列表（按 <c>Identifier</c> 去重、认不出就跳过、绝不抛）。</summary>
    private static void Add(List<UTType> types, HashSet<string> seen, Func<UTType?> factory)
    {
        try
        {
            var type = factory();
            var identifier = type?.Identifier;

            if (identifier is null) return;
            if (!seen.Add(identifier)) return;

            types.Add(type!);
        }
        catch (Exception)
        {
            // 认不出这个扩展名 / UTI —— 跳过它，不影响其余过滤器。
        }
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/>：<b>本桥没有"一个能表达所有形态的属性"可写</b>，
    /// 映射的实质动作是<b>换对象</b>（<c>NSOpenPanel</c> ↔ <c>NSSavePanel</c>）。
    ///
    /// <para>
    /// 换完之后<b>必须把其余配置键重放一遍</b>（值在旧对象上，新对象是干净的）——
    /// 重放清单由 <see cref="KeysReplayedOnModeSwitch"/> 从 <c>Mapper.GetKeys()</c> 推导，
    /// 不手写。
    /// </para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        if (!platform.AlignTo(dialog.Mode)) return;

        foreach (var key in KeysReplayedOnModeSwitch)
            handler.UpdateValue(key);
    }

    /// <summary>
    /// 模式切换后要重放的键 = <b>映射表里的全部键减去 <c>Mode</c> 自己</b>。
    ///
    /// <para>
    /// 推导而不是手写：手写必然在"以后加了新键"时漏掉一个，而漏掉的表现是
    /// "切了模式之后这个设置莫名失效"这种极难定位的半死状态。
    /// </para>
    ///
    /// <para>⚠️ <c>Mapper.GetKeys()</c> <b>会把上游 <c>ViewMapper</c> 的键一起带出来</b>
    /// （<c>Background</c> / <c>ClipToBounds</c> / <c>Cursor</c> …）。
    /// 那些键本桥没有映射，重放它们不会做任何事（<c>UpdateValue</c> 找不到映射就跳过），
    /// 所以这里<b>不必也不该</b>去过滤上游键 —— 过滤规则一旦写错就会静默漏掉本桥的键。</para>
    /// </summary>
    internal static IReadOnlyList<string> KeysReplayedOnModeSwitch { get; } =
        FileDialogMapper.GetKeys()
            .Where(key => key != nameof(IFileDialog.Mode))
            .ToArray();

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>本平台如实无落地位，空映射</b>。
    /// <c>NSOpenPanel</c> 的界面里确实有"列表 / 图标"切换，但类型上<b>没有</b>对应的公开成员
    /// （<c>[实测]</c>：<c>NSSavePanel</c> 的成员表里只有 <c>ShowsHiddenFiles</c> /
    /// <c>IsExpanded</c> 这一类，没有视图模式）。
    ///
    /// <para>保留这个空映射是<b>有意的</b>：它让"本桥考虑过这个键"在代码里可查。</para>
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.Title"/> → <c>NSSavePanel.Title</c>。
    /// <b>两个类都能设</b>（它在基类上，<c>[实测]</c>）。
    ///
    /// <para>⚠️ <b>只在有值时写</b>：绑定里 <c>Title</c> 是<b>非空</b>的 <c>string</c>
    /// （<c>[实测]</c>：写 <c>null</c> 是 CS8601），所以"清空标题"这条路在本绑定里不存在
    /// —— 契约的 <c>Title</c> 为 <c>null</c> 时如实<b>不设</b>（"不干预"就是彻底的沉默）。</para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog)
    {
        var panel = GetPanel(handler);
        if (panel is null) return;

        var title = dialog.Title;
        if (string.IsNullOrWhiteSpace(title)) return;

        panel.Title = title.Trim();
    }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/> → <c>NSSavePanel.Prompt</c>
    /// —— 就是那个确认按钮上的字（"打开" / "存储"）。
    /// <b>两个类都能设</b>（它在基类上，<c>[实测]</c>）。清空同理无处可落（见 <see cref="MapTitle"/>）。
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog)
    {
        var panel = GetPanel(handler);
        if (panel is null) return;

        var prompt = dialog.CommitButtonText;
        if (string.IsNullOrWhiteSpace(prompt)) return;

        panel.Prompt = prompt.Trim();
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>AllowedContentTypes</c>（<b>UTI</b>）。
    ///
    /// <para>
    /// ★ <b>它在基类 <c>NSSavePanel</c> 上，不在 <c>NSOpenPanel</c> 上</b>
    /// —— 所以两个形态都能写一次到位，
    /// <b>不需要</b>按模式分流。（这条值得写下来：只去探 <c>NSOpenPanel</c> 的成员表
    /// 会得出"macOS 不支持类型过滤"这个错误结论。）
    /// </para>
    ///
    /// <para>
    /// <b>选目录形态下如实无落地位</b>（按模式分流）：文件类型过滤说的是"哪些<b>文件</b>可选"，
    /// 而选文件夹选的是<b>目录</b>，该键在此形态下本就没有要表达的东西
    /// —— 与 GTK3 桥同一条口径。不推给原生还顺带避开了
    /// "把一个跟目录无关的过滤器挂在面板上"这种语义噪音。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        var panel = GetPanel(handler);
        if (panel is null) return;

        if (dialog.Mode == FileDialogMode.SelectFolder)
        {
            panel.AllowedContentTypes = Array.Empty<UTType>();
            return;
        }

        panel.AllowedContentTypes = BuildContentTypes(dialog.Filters);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> → <c>NSOpenPanel.AllowsMultipleSelection</c>。
    ///
    /// <para>
    /// <b>保存形态下本平台没有多选</b>（一次一个落点），
    /// 而 <c>AllowsMultipleSelection</c> 这个成员<b>只存在于 <c>NSOpenPanel</c></b> ——
    /// 所以本桥按模式分流：拿到的不是 <c>NSOpenPanel</c> 就如实不设
    /// （不是"设了没效果"，而是"根本没有这个成员可设"）。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (GetPanel(handler) is not NSOpenPanel open) return;

        open.AllowsMultipleSelection = dialog.AllowMultiple;
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>NSSavePanel.NameFieldStringValue</c>（<b>仅保存形态</b>）。
    ///
    /// <para>
    /// <b>按模式分流</b>，虽然这个属性在基类上、两个形态都写得进去：
    /// 在打开形态里它会把文件名输入框预填成那个名字（并把选区挪过去），
    /// 而契约对这个键的说明是"<b>保存时</b>的建议文件名"。
    /// "写得进去"和"该写"是两件事 —— 这里选后者。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (dialog.Mode != FileDialogMode.Save) return;

        var panel = GetPanel(handler);
        if (panel is null) return;

        var name = dialog.SuggestedFileName;
        panel.NameFieldStringValue = string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim();
    }

    /// <summary>
    /// 初始位置：<see cref="IFileDialog.InitialDirectory"/> 与
    /// <see cref="IFileDialog.SuggestedStartLocation"/> 落到同一个 <c>DirectoryUrl</c>。
    ///
    /// <para>
    /// <b>优先路径</b>（契约里定的："路径更具体，优先它"）：给了文件系统路径就用它；
    /// 没给才把抽象位置解析成路径。
    /// </para>
    ///
    /// <para>
    /// <b>为 <c>null</c> 时不设这个属性</b>（"不干预"就该是彻底的沉默）。
    /// 目录不存在时同样不设 —— 交出一个不存在的路径等于什么都没说。
    /// ⚠️ 顺带一条本绑定的限制：<c>DirectoryUrl</c> 是<b>非空</b>的 <c>NSUrl</c>
    /// （<c>[实测]</c>：写 <c>null</c> 是 CS8601），所以"把已经设过的起点再清掉"这条动作
    /// 在本绑定里没有表达方式 —— 如实不设，而不是编一个目录出来顶替。
    /// </para>
    ///
    /// <para>
    /// ⚠️ macOS 是本特性里"抽象位置"落得<b>最全</b>的平台：七个有值的档
    /// （本机 / 文档 / 桌面 / 下载 / 图片 / 音乐 / 影片）都有真实的用户目录
    /// （<c>~/Documents</c>、<c>~/Downloads</c> …）。拿不到的仍是 <c>Unspecified</c> 那一档。
    /// </para>
    /// </summary>
    private static void MapStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        var panel = GetPanel(handler);
        if (panel is null) return;

        var path = ResolveStartDirectory(dialog);
        if (path is null) return;

        panel.DirectoryUrl = NSUrl.FromFilename(path);
    }

    /// <summary>算出要用的起点路径；<c>null</c> 表示"不干预"。</summary>
    private static string? ResolveStartDirectory(IFileDialog dialog)
    {
        var explicitPath = dialog.InitialDirectory;
        if (!string.IsNullOrWhiteSpace(explicitPath) && Directory.Exists(explicitPath)) return explicitPath;

        if (dialog.SuggestedStartLocation == FilePickerLocation.Unspecified) return null;

        var folder = Environment.GetFolderPath(dialog.SuggestedStartLocation switch
        {
            // DesktopDirectory 而不是 Desktop：后者是虚拟桌面，文件对话框要的是磁盘上那个目录。
            FilePickerLocation.Desktop => Environment.SpecialFolder.DesktopDirectory,
            FilePickerLocation.Documents => Environment.SpecialFolder.MyDocuments,
            FilePickerLocation.Downloads => Environment.SpecialFolder.UserProfile,
            FilePickerLocation.Pictures => Environment.SpecialFolder.MyPictures,
            FilePickerLocation.Music => Environment.SpecialFolder.MyMusic,
            FilePickerLocation.Videos => Environment.SpecialFolder.MyVideos,
            // "本机 / 卷"在 macOS 上没有对应的单一路径（那是好几个宗卷的集合），
            // 如实退到用户主目录 —— 那是文件对话框里最接近"刚开始找文件的地方"的实体目录。
            _ => Environment.SpecialFolder.UserProfile,
        });

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;

        return folder;
    }

    /// <summary>取当前的原生面板（<c>null</c> 表示还没建 / 已断开）。</summary>
    private static NSSavePanel? GetPanel(IFileDialogHandler? handler) => handler?.PlatformView?.View?.Native;
}
