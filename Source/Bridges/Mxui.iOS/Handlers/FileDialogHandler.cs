using Foundation;
using System.Runtime.Versioning;
using UIKit;
using UniformTypeIdentifiers;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名。
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.iOS.FileDialogPlatform>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="IFileDialog"/> 的 iOS 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择，三种模式分别落到
/// <c>UIDocumentPickerViewController</c> 的两个构造入口与一个固定的内容类型上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：入口全在
/// <c>UIKit</c> / <c>UniformTypeIdentifiers</c> 里，随本工程的目标框架（<c>net10.0-ios</c>）一起到手。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Filters</c> → 构造期的 <c>UTType[]</c>、
/// <c>AllowMultiple</c> → 文件使用 <c>AllowsMultipleSelection</c>，目录在授权父目录后勾选子目录、
/// <c>InitialDirectory</c> 与 <c>SuggestedStartLocation</c>（两者都落到 <c>DirectoryUrl</c>）、
/// <c>SuggestedFileName</c> → 导出那个临时文件的名字（仅 Save）</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Title</c>（文档选择器没有标题这个概念）、
/// <c>ViewMode</c>（由系统的文件浏览器决定）、<c>CommitButtonText</c>（确认按钮在系统界面里）
/// —— 三者用空映射登记，让"本桥考虑过这个键"在代码里可查。</description></item>
/// <item><term>只在部分模式生效</term>
/// <description><c>Filters</c> 在 Save 与 SelectFolder 下都没有落地位（导出模式不收内容类型；
/// 选目录时"哪些文件类型可选"本就没有要表达的东西）—— 由<a href="#Create">建选择器那一步</a>
/// 按模式分流自然落空。</description></item>
/// </list>
///
/// <para>
/// ★ <b>本桥的形状与前几桥都不同：没有"换对象 + 重放配置"这套机制</b>。
/// iOS 的过滤器<b>只能从构造函数进去</b>（<c>[实测]</c>），
/// 而 Save 形态连构造入口都不是同一个，所以"建一个对象、之后只写属性"根本不成立 ——
/// 本桥<b>每次呈现现造一个选择器</b>。
/// 于是"Mode 变了但旧值留在旧对象上"这个半死状态<b>在结构上不可能发生</b>：
/// 属性映射只在属性变化时跑，而每次呈现都重新读一遍当前配置。
/// </para>
///
/// <para>
/// <b>结果一侧</b>：<c>Path</c> 是真实的文件系统路径；<c>Size</c> / <c>ContentType</c>
/// 走 <c>NSUrl</c> 的资源值（目录那两格如实 <c>null</c>）；
/// 读内容必须走 <b>security scope</b>，而 Start/Stop 的配对由
/// <see cref="PickedFile.OpenReadAsync"/> 内部完成（见 <c>SecurityScopedStream</c>）。
/// </para>
///
/// <para>
/// ⚠️ <b>本机（Windows）只能做到"编译级 + 元数据探针"验证</b> —— Apple 运行时在开发机上跑不起来，
/// 所以呈现路径、security scope、导出模式三者都<b>未经实机验收</b>。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    /// <summary>保存形态没给建议名时，临时文件用的名字（平台这一步必须有一个文件名）。</summary>
    internal const string DefaultSaveName = "Untitled";

    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 平台侧配置。<b>本桥没有"原生对象"可写</b>，所有映射都落到持有物的字段上
    /// （理由见 <see cref="FileDialogPlatform"/> 的类注释），呈现时再读出来造对象。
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

            // —— 如实无落地位的三个 ——
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,

            // —— 只在部分模式生效、但落地点仍在呈现那一步的（登记它只是为了让"考虑过"可查） ——
            [nameof(IFileDialog.Mode)] = MapMode,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// 建立平台元素。本类型<b>从头到尾不持有选择器</b>，所以这里只是建一个配置盒子。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：配置盒子建好即用。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    /// <summary>没有额外收尾：断开时由 <c>PlatformView</c> 的释放动作通知持有物（理由见该类型注释）。</summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的选择器。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现选择器并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：UIKit 的一切都必须在 UI 线程上做，所以不在 UI 线程时经
    /// <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作封送过去 ——
    /// 用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，于是"等用户"这段时间
    /// 仍然<b>不占用</b> UI 线程。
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
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<FileDialogResult?> ShowCoreAsync(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null || !platform.IsUsable) return null;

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

        // ★ 宿主是"必需"而不是"归属提示"：iOS 的一切呈现都要一个 UIViewController，
        // 契约允许的"退回无宿主的模态呈现"这条路在本平台客观不存在。
        // 解析判据已抽到 IOSPresenterResolver（2026-09-21）——
        // 文件对话框与消息框要的是同一条判据，不各写一份。
        var presenter = IOSPresenterResolver.Resolve(owner);
        if (presenter is null) return null;

        // ⚠️ 没上屏的 presenter 弹不出来，而且**是静默失败**（系统只往控制台刷一行
        // "whose view is not in the window hierarchy"），于是这次呈现会永远挂着 ——
        // 所以先判一次，判不过就按"起不来"收场。
        if (presenter.ViewIfLoaded?.Window is null) return null;

        var mode = dialog.Mode;
        var picker = platform.CreatePicker(mode);
        if (picker is null) return null;

        _isShowing = true;
        try
        {
            var completion = new TaskCompletionSource<PickOutcome>();

            // 委托必须活着直到回调发生：局部变量会被 async 状态机持有，
            // 而 picker.Delegate 上那份强引用是给 UIKit 的（两者缺一都可能在回调前被回收）。
            var pickerDelegate = new PickerDelegate(completion);
            picker.Delegate = pickerDelegate;

            presenter.PresentViewController(picker, animated: true, completionHandler: null);

            var outcome = await completion.Task.ConfigureAwait(true);

            // 取消 = 一个明确、正常的答案，交空结果而不是 null。
            if (outcome.Canceled) return new FileDialogResult(Array.Empty<PickedFile>());

            if (picker is ParentDirectoryPicker parentPicker && outcome.Urls is [var parent])
            {
                await parentPicker.Dismissed.ConfigureAwait(true);
                var folders = await FolderSelectionStorage.GetChildNamesAsync(parent).ConfigureAwait(true);
                if (presenter.ViewIfLoaded?.Window is null || presenter.PresentedViewController is not null)
                    return null;

                var selection = await FolderSelectionController
                    .ShowAsync(presenter, parent.LastPathComponent ?? string.Empty, folders).ConfigureAwait(true);
                if (selection is null) return new FileDialogResult(Array.Empty<PickedFile>());
                if (selection.Count > 0)
                    return new FileDialogResult(await FolderSelectionStorage.RetainChildrenAsync(parent, selection).ConfigureAwait(true));
            }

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

            // 仅清理自己的临时占位源；所选目标由 PickedFile 后续提交真实内容。
            platform.CleanUp();

            // ⚠️ 刻意**不**在这里 Dispose 那个选择器：委托回调发生在系统正拆卸它的过程中，
            // 此刻释放托管对端有风险。它是每次呈现现造的短命对象，交给 GC 回收即可。
        }
    }

    // ======================= 取结果 =======================

    /// <summary>一次文档选择的结果：取消 / 选中的 URL。</summary>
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
    /// 接收 <c>UIDocumentPickerViewController</c> 的回调。
    ///
    /// <para>
    /// 用<b>子类</b>而不是订阅选择器上的事件：事件那一层的事件参数类型名不够稳定，
    /// 而覆写这虚方法只需要 ObjC 选择器名对应的签名，语义最直白。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这里只覆写"复数 URL"那个重载</b>。委托上有两个 <c>DidPickDocument</c>
    /// （<c>[实测]</c>：<c>arg2</c> 分别是 <c>url</c> 与 <c>urls</c>），
    /// 单数那个对应 ObjC 的 <c>documentPicker:didPickDocumentAtURL:</c> —— iOS 11 之后系统一律走复数版本，
    /// 覆写一个过时成员只会引入一条无谓的弃用告警。
    /// ★ 顺带订正一条本文档早先写错的平台事实：<b>成员名是 <c>DidPickDocument</c>，不是 <c>DidPickDocumentAtUrls</c></b>。
    /// </para>
    /// </summary>
    private sealed class PickerDelegate : UIDocumentPickerDelegate
    {
        private readonly TaskCompletionSource<PickOutcome> _completion;

        public PickerDelegate(TaskCompletionSource<PickOutcome> completion) => _completion = completion;

        public override void DidPickDocument(UIDocumentPickerViewController controller, NSUrl[] urls)
            => _completion.TrySetResult(new PickOutcome(false, urls ?? Array.Empty<NSUrl>()));

        public override void WasCancelled(UIDocumentPickerViewController controller)
            => _completion.TrySetResult(new PickOutcome(true, Array.Empty<NSUrl>()));
    }

    /// <summary>
    /// 把选中的 URL 收成契约的结果。
    ///
    /// <para>
    /// <b>选目录形态</b>：用户选的是<b>目录</b>，所以 <c>Size</c> / <c>ContentType</c>
    /// 如实 <c>null</c>，<c>OpenReadAsync</c> 恒 <c>null</c>（目录不是可读的文件流）；
    /// 允许多选时可以一次交回多项。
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

            // 内容类型只在 iOS 14+ 能取到：`NSUrl.ContentTypeKey` 与 `UTType` 都是那一档的 API。
            // iOS 13 上如实 `null`（**不回退去用 `NSUrl.TypeIdentifierKey`** —— 它在 14 之后已过时，
            // 用它换来的是一条 CA1422，而"老系统上这个值取不到"本就是契约允许的缺值）。
            if (OperatingSystem.IsIOSVersionAtLeast(14))
                contentType = ToMimeType(GetResource(url, NSUrl.ContentTypeKey));
        }
        catch (Exception)
        {
            // 见方法注释：拿不到就拿不到。
        }
    }

    /// <summary>
    /// 读一个 <c>NSUrl</c> 资源值，取不到交 <c>null</c>（不抛）。
    ///
    /// <para>
    /// ⚠️ 成员名是 <c>TryGetResource</c>（<c>[实测]</c>），<b>不是</b> <c>GetResource</c> ——
    /// 后者在绑定里是 <c>internal virtual</c>，从桥里调不到。
    /// </para>
    /// </summary>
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
    /// 资源值 → MIME。
    ///
    /// <para>
    /// <b>两个入口都要收</b>：<c>NSURLContentTypeKey</c> 在 iOS 14 之后给的是
    /// <c>UTType</c> 对象，而 <c>NSURLTypeIdentifierKey</c> 给的是 UTI 字符串
    /// （<c>public.png</c> 这种）—— <b>UTI 不是 MIME</b>，必须过一次
    /// <c>PreferredMimeType</c>。这一步与 GTK 两桥的"GLib 内容类型不是 MIME"是同一类坑：
    /// 平台给的"类型"与契约要的 MIME 之间隔着一次换算，省掉它就会得到
    /// <c>public.png</c> 这种调用方看不懂的值。
    /// </para>
    ///
    /// <para>⚠️ 属性名是 <c>PreferredMimeType</c>（<c>Mime</c> 这个拼法，<c>[实测]</c>），
    /// 不是 <c>PreferredMIMEType</c> —— Apple 原文里写的是全大写 MIME，绑定把它改成了 PascalCase。</para>
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
    private static string? ToMimeType(NSObject? value) => value switch
    {
        UTType type => type.PreferredMimeType,
        NSString identifier => SafeMimeType(identifier.ToString()),
        _ => null,
    };

    /// <summary>UTI 字符串 → MIME（认不出就 <c>null</c>）。</summary>
    [SupportedOSPlatform("ios14.0")]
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
    /// <see cref="PickedFile.OpenReadAsync"/> 的 iOS 实现：<b>进入 security scope、开一条文件流</b>，
    /// 并把 <c>Stop</c> 绑在流的释放上。
    ///
    /// <para>
    /// <b>每次调用开一条新流、各自配对</b>（契约要求可重复调用，见
    /// <see cref="PickedFile.OpenReadAsync"/> 的说明）—— 所以这里每次都要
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
    /// 与 <see cref="SecurityScopedStream"/> 的区别是<b>生命周期绑在什么上</b>：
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
    /// 把过滤器集合拼成 <c>UTType[]</c>（构造期输入）。
    ///
    /// <para>
    /// <b>消费规则与契约里那条明文一致</b>（见 <see cref="FileTypeFilter.ContentTypesAreDerived"/>）：
    /// <c>ContentTypes</c> 非空就用它；为空<b>且</b>该标志为真<b>且</b><c>Extensions</c> 非空，
    /// 才去现算。现算走 Apple 的官方桥 <c>UTType.CreateFromExtension</c> ——
    /// 于是本框架<b>不必维护"扩展名 → UTI"的映射表</b>（那必然是一份会过期的知识）。
    /// </para>
    ///
    /// <para>
    /// <b>MIME 切面如实忽略</b>：iOS 的文件选择器只认 UTI，把 <c>image/png</c>
    /// 塞给它不会被理解（与 Android 恰好相反：那边只认 MIME）。
    /// </para>
    ///
    /// <para>
    /// <b>认不出的 UTI / 算不出的扩展名一律跳过</b>（不抛）：一条过滤器拼不出类型时，
    /// 少一条过滤条件比崩掉整次呈现合理；整份集合都拼不出时由 <c>FileDialogPlatform</c>
    /// 落到 <c>UTTypes.Item</c> 兜底。
    /// </para>
    ///
    /// <para>⚠️ 标 <c>[SupportedOSPlatform("ios14.0")]</c>：整条路都建在 <c>UTType</c> 上。
    /// 版本判断由唯一的调用点 <see cref="MapFilters"/> 一处做完。</para>
    /// </summary>
    [SupportedOSPlatform("ios14.0")]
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
    [SupportedOSPlatform("ios14.0")]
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
    /// <see cref="IFileDialog.Mode"/>：<b>本桥没有可写的属性，空映射</b>。
    ///
    /// <para>
    /// 形态在<a href="#CreatePicker">造选择器</a>那一步才被读到（它决定用哪个构造入口、
    /// 以及过滤器有没有落地位）。之所以<b>不需要</b> WinForms / WinUI 那套"换对象 + 重放"：
    /// 本桥每次呈现都<b>现造</b>一个选择器，没有任何跨呈现的原生状态可以残留
    /// （见 <see cref="FileDialogPlatform"/> 的类注释）。
    /// </para>
    ///
    /// <para>保留这个空映射是<b>有意的</b>：它让"本桥考虑过这个键"在代码里可查。</para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.Title"/>：<b>本平台如实无落地位，空映射</b>。
    /// <c>UIDocumentPickerViewController</c> 的界面是系统提供的文件浏览器，
    /// 类型上<b>没有</b>标题这个属性（<c>[实测]</c> 成员表里没有 <c>Title</c>）。
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>本平台如实无落地位，空映射</b>。
    /// 列表 / 图标是系统文件浏览器的呈现方式，应用没有入口去设它。
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/>：<b>本平台如实无落地位，空映射</b>。
    /// 确认按钮属于系统界面（通常是"打开"/"移动"），应用碰不到它。
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → 持有物上的 <c>UTType[]</c>（<b>构造期输入</b>，
    /// 呈现时喂给构造函数）。拼装规则见 <see cref="BuildContentTypes"/>。
    ///
    /// <para>
    /// <b>选目录与保存形态下它会白算一遍</b>，因为那两个形态的构造入口不收内容类型
    /// （选目录固定 <c>UTTypes.Folder</c>，导出模式不收）。刻意<b>不做模式分流</b>：
    /// 分流要在模式变化时补一次重放（本桥恰恰没有那套机制），而白算一遍的代价是几个
    /// 字符串比较 —— 用"多算一次"换掉一整类只在模式切换时复现的缺陷，划算。
    /// </para>
    ///
    /// <para>⚠️ <b>iOS 14 以下 Filters 无落地位</b>（直接返回，见方法内的版本判断）：
    /// <c>UTType</c> 本身是 iOS 14+ 的类型，老系统上连"过滤器"这个词都没有载体。</para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        // ⚠️ 版本判断**必须是单独的 if + return**，不能写成 `cond ? A : B`：
        // 三元里那个"否"的分支仍要写出 `UTType` 这个表达式（`Array.Empty<UTType>()`），
        // 而它会自己吃一条 CA1416 —— 也就是"为了消一条警告而写下另一条警告"。
        if (!OperatingSystem.IsIOSVersionAtLeast(14)) return;

        platform.ContentTypes = BuildContentTypes(dialog.Filters);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> 在打开文件时启用系统多选，选目录时启用父目录授权后的多选。
    ///
    /// <para>
    /// <b>保存形态下本平台没有多选</b>（一次导出一个目标），呈现时按模式分流自然落空 ——
    /// 契约也写着 Save 下无意义。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        platform.AllowsMultiple = dialog.AllowMultiple;
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → 保存形态那个临时文件的名字。
    /// <b>只在 Save 下被读到</b>（其余形态的平台侧根本没有"保存目标"这回事）。
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        var name = dialog.SuggestedFileName;
        platform.SuggestedName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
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
    /// </para>
    /// <para>
    /// ⚠️ <b>抽象位置在 iOS 上大多解析不出来</b>：<c>Environment.GetFolderPath</c> 在 iOS 上
    /// 只有 <c>MyDocuments</c>（应用沙盒内的 Documents）等少数几档有值，
    /// <c>Pictures</c> / <c>Music</c> / <c>Videos</c> / <c>Downloads</c> / <c>Desktop</c>
    /// 以及"本机"这一档<b>都没有对应的用户目录</b>（iOS 是单应用沙盒，没有全局的"我的图片"）。
    /// 那些档如实降级为"不干预"，<b>绝不猜一个目录出来充数</b>。
    /// </para>
    /// </summary>
    private static void MapStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        var path = ResolveStartDirectory(dialog);

        platform.DirectoryUrl = path is null ? null : NSUrl.CreateFileUrl(path, true);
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
            FilePickerLocation.Pictures => Environment.SpecialFolder.MyPictures,
            FilePickerLocation.Music => Environment.SpecialFolder.MyMusic,
            FilePickerLocation.Videos => Environment.SpecialFolder.MyVideos,
            // Downloads 在 iOS 上没有用户可见的对应目录（"文件"App 里的下载项不是一条路径），
            // "本机 / 卷"同样没有（iOS 不暴露卷）。两者如实降级为"不干预"。
            _ => Environment.SpecialFolder.MyComputer,
        });

        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;

        return folder;
    }
}
