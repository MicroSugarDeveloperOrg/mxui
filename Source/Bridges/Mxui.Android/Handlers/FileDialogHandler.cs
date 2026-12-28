using Android.App;
using Android.Content;
using Android.Provider;
using Uri = Android.Net.Uri;
// ⚠️ using 指令里**不能**用 `NAndroid`（那是个 using 别名，而 using 指令的名字解析不经过别名）
// —— 详见 FileDialogActivityResults.cs 顶部那段说明。
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名。
// 所以这里与其余各桥一样写全限定名。
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.FileDialogPlatform>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="IFileDialog"/> 的 Android 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择，三种模式分别落到 SAF 的三个 action 上
/// （<c>ACTION_OPEN_DOCUMENT</c> / <c>ACTION_OPEN_DOCUMENT_TREE</c> / <c>ACTION_CREATE_DOCUMENT</c>）。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：入口全在
/// <c>Android.Content</c> / <c>Android.Provider</c> 里，而那两个命名空间随本工程的
/// 目标框架（<c>net10.0-android</c>）一起到手，没有额外的包要拖进来。
/// </para>
///
/// <para>
/// ★ <b>本桥最特别的一点：它"弹"的不是窗口，而是另一个应用的界面。</b>
/// SAF（Storage Access Framework）把整个流程拆成两半 ——
/// 本应用只负责<b>发一个 Intent</b>，界面由系统自带的 DocumentsUI 呈现，
/// 结果再从 <c>Activity.OnActivityResult</c> 回来。这带来两个直接后果：
/// </para>
/// <list type="number">
/// <item><b>必须有 Activity</b>（宿主），没有它就没有"另一个界面"可启动 —— 与 WinUI 同一条硬要求，
/// 而且理由不同：那边要的是 <c>hwnd</c>，这边要的是一个 <c>Activity</c> 的上下文。</item>
/// <item>继承 <see cref="MxuiActivity"/> 时自动路由结果；使用其他 Activity 基类时，
/// 需转发到 <see cref="FileDialogActivityResults"/>。</item>
/// </list>
///
/// <para>
/// <b>配置键的处理分三档</b>（本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Filters</c> → <c>type</c> + <c>EXTRA_MIME_TYPES</c>、
/// <c>AllowMultiple</c> → <c>EXTRA_ALLOW_MULTIPLE</c>（仅打开）、
/// <c>SuggestedFileName</c> → <c>EXTRA_TITLE</c>（仅保存）、
/// <c>InitialDirectory</c> → <c>DocumentsContract.EXTRA_INITIAL_URI</c>（<b>仅当它已经是
/// <c>content://</c></b>，见 <see cref="MapInitialDirectory"/>）</description></item>
/// <item><term>落地了，但不在映射里</term>
/// <description><c>Mode</c> —— 它决定<b>换哪个 Intent</b>（三个 action 是三个构造期输入），
/// 所以落点在 <see cref="MapMode"/> 的"换对象 + 重放"上，而不是写某个 extra。</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Title</c>（SAF 的界面属 DocumentsUI，不给应用设标题的入口）、
/// <c>SuggestedStartLocation</c>（抽象位置没有对应的 provider Uri，<b>刻意不猜</b>）、
/// <c>ViewMode</c>（呈现方式由 DocumentsUI 决定）、<c>CommitButtonText</c>（同上）
/// —— 四者用空映射登记，让"本桥考虑过这个键"在代码里可查。</description></item>
/// </list>
///
/// <para>
/// <b>结果一侧</b>：<c>Path</c> <b>恒为 <c>content://</c> 形式</b>（不是文件系统路径，
/// 见 <see cref="PickedFile.Path"/> 的说明）；<c>Name</c> 走 <c>ContentResolver</c> 的
/// <c>DISPLAY_NAME</c>；<c>Size</c> / <c>ContentType</c> 同样向 <c>ContentResolver</c> 要
/// （<c>_size</c> / <c>GetType</c>），目录那两格如实为 <c>null</c>。
/// 取内容走 <c>ContentResolver.OpenInputStream</c> —— SAF 免存储权限，不需要任何运行时授权。
/// </para>
///
/// <para>
/// ⚠️ <b>一条与其余七桥不同的地方，值得单独记</b>：保存形态下 Android 的
/// <c>ACTION_CREATE_DOCUMENT</c> <b>会真的把空文档建出来</b>再把 Uri 交回来
/// （provider 的既定行为），所以目标文件<b>是存在的</b>，那两格能给真值。
/// 其余平台"Save 的目标还不存在"那条收敛规则在这里不适用 —— 它是"目标不存在就交 null"，
/// 而这里目标存在。这不是不一致，是<b>平台事实不同</b>。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    /// <summary><c>OpenableColumns.SIZE</c> 的协议列名。</summary>
    private const string SizeColumn = "_size";

    /// <summary>
    /// "什么都要"的 MIME。SAF 要求 <c>type</c> 非空（<c>ACTION_OPEN_DOCUMENT</c> 上没有
    /// "不限类型"的写法，只有"所有类型"这一个值），所以过滤器为空时落成它 ——
    /// 那正是本平台表达"不过滤"的方式，不是凭空发明的过滤条件。
    /// </summary>
    private const string AnyMimeType = "*/*";

    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘等非布局对象同一处理）。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Filters)] = MapFilters,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            [nameof(IFileDialog.InitialDirectory)] = MapInitialDirectory,
            [nameof(IFileDialog.Mode)] = MapMode,

            // —— 如实无落地位的四个 ——
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapSuggestedStartLocation,
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> 之外的全部配置键 —— 换 Intent 之后要重放的就是它们。
    /// <b>从映射表里推导而不是手写</b>（手写的会在"有人往映射里加了键"时静默过期）。
    /// </summary>
    private static readonly string[] KeysReplayedOnModeSwitch = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// 建立平台元素。<see cref="FileDialogPlatform"/> 此时<b>不建 Intent</b> ——
    /// 它按需创建，于是第一个真正读配置的映射会一次建对模式对应的那个 action。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, nint.Zero, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：Intent 建好即用，启动在 <see cref="ShowCoreAsync"/> 里完成。</summary>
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
    /// <b>线程</b>：<c>StartActivityForResult</c> 必须在 UI 线程上调用，所以不在 UI 线程时
    /// 经 <c>IMxuiDispatcher.InvokeAsync</c> 把<b>整段</b>操作封送过去 ——
    /// 用的是收 <c>Func&lt;Task&lt;T&gt;&gt;</c> 的那个重载，于是"等用户"这段时间仍然
    /// <b>不占用</b> UI 线程（<c>await</c> 会把线程还回去）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是空结果 —— 后者会被当成"用户取消"，
    /// 那是个假话。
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

        // ★ 宿主是"必需"而不是"归属提示"：没有 Activity 就没有"另一个界面"可启动。
        // 契约允许的"退回无宿主的模态呈现"这条路，在 Android 上客观不存在。
        var activity = AndroidOwnerActivityResolver.Resolve(owner);
        if (activity is null || activity.IsFinishing || activity.IsDestroyed) return null;

        var intent = platform.Native;
        if (intent is null) return null;
        var mode = dialog.Mode;
        var selectMultipleFolders = mode == FileDialogMode.SelectFolder && dialog.AllowMultiple;

        if (!FileDialogActivityResults.TryRegister(activity, out var requestCode, out var completion))
            return null;

        _isShowing = true;
        try
        {
            using var lifetime = new FileDialogActivityLifetime(activity);
            LaunchForResult(activity, intent, requestCode);

            var picked = await completion.WaitAsync(lifetime.Token).ConfigureAwait(true);
            if (!picked.Registered) return null;

            // 取消（Result.Canceled）= 一个明确、正常的答案，交空结果而不是 null。
            if (!picked.Succeeded) return new FileDialogResult(Array.Empty<PickedFile>());

            if (selectMultipleFolders)
            {
                if (picked.Uris.Count != 1)
                    throw new FormatException("DocumentsUI returned an unexpected number of SAF trees.");

                return await AndroidFolderSelection.ShowAsync(activity, picked.Uris[0], picked.GrantFlags, lifetime.Token).ConfigureAwait(true);
            }

            return Collect(activity, mode, picked.Uris, picked.GrantFlags);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception error)
        {
            PickedFileBookmarkProvider.ReportFailure("Present file dialog", error);
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。目标 Activity 不存在
            // （设备上没有 DocumentsUI：极简 ROM / 无头自动化）、被策略拦下…都属"这次呈现没拿到结果"。
            return null;
        }
        finally
        {
            FileDialogActivityResults.Abandon(requestCode, completion);
            _isShowing = false;
        }
    }

    /// <summary>
    /// 启动那个"另一个界面"。
    ///
    /// <para>
    /// ⚠️ <b><c>StartActivityForResult</c> 在 Android 11（API 30）上被标记为过时</b>
    /// （官方推荐改用 <c>ActivityResultLauncher</c>），但本桥<b>只能用这一条路</b>：
    /// <c>ActivityResultLauncher</c> 要求在 <c>onStart</c> 之前注册，而桥接层拿不到那个时机
    /// —— 它是宿主的生命周期，不是桥的。替代品在这里不存在。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>为什么是就地抑制而不是 <c>[ObsoletedOSPlatform]</c></b>：
    /// 那个特性表达的是"<b>本成员</b>从某一档起不再受支持"，于是警告会<b>搬家</b>到调用方
    /// （CA1422 落在 <c>ShowCoreAsync</c> 那一行）—— 等于把同一个事实换个地方报，还多绕一层。
    /// 这里的事实是"<b>这一次调用</b>用了一个过时但仍是唯一可行的手段"，
    /// 所以用 <c>#pragma</c> 就地收在它该在的地方，并把理由写在这里。
    /// </para>
    ///
    /// <para>
    /// 真要在宿主侧迁到新 API，正确做法是宿主自己用 <c>ActivityResultLauncher</c> 包一层
    /// 再交给桥 —— 那属于将来的接口扩展，不在本轮范围内。
    /// </para>
    /// </summary>
#pragma warning disable CA1422 // 见上：过时但唯一可行，理由与范围都已写死在这里
    private static void LaunchForResult(Activity activity, Intent intent, int requestCode)
        => activity.StartActivityForResult(intent, requestCode);
#pragma warning restore CA1422

    // ★ 宿主解析（`IVirtualView? owner` → `Activity`）已搬到
    //   `AndroidOwnerActivityResolver`（2026-09-21，写消息框桥时抽出，**纯搬迁**）——
    //   消息框要的是同一个东西、理由也同一份，两处各写一遍迟早会漂。
    //   文件对话框那一侧的调用点在 `ShowCoreAsync` 里。

    // ======================= 取结果 =======================

    /// <summary>
    /// 把选中的 Uri 收成契约的结果。<b>三种模式三种收法</b>（这是本桥结果侧最需要看清单的地方）：
    /// <list type="bullet">
    /// <item><b>打开</b>：一项一条，元数据全部向 <c>ContentResolver</c> 要。</item>
    /// <item><b>选文件夹</b>：整次选择收成一项 —— 用户选的是一个<b>目录</b>，
    /// 不是它的内容；<c>Size</c> / <c>ContentType</c> 如实 <c>null</c>，
    /// <c>OpenReadAsync</c> 恒 <c>null</c>（目录不是可读的文件流）。</item>
    /// <item><b>保存</b>：provider 建好的那个文档一项一条，元数据照样能问出来
    /// （理由见类注释里那条 ⚠️）。</item>
    /// </list>
    /// </summary>
    private static FileDialogResult Collect(Activity activity, FileDialogMode mode, IReadOnlyList<Uri> uris, ActivityFlags grantFlags)
    {
        var resolver = SafeResolver(activity);

        if (mode == FileDialogMode.SelectFolder)
        {
            if (uris.Count == 0) return new FileDialogResult(Array.Empty<PickedFile>());

            var folder = uris[0];
            return new FileDialogResult(new[]
            {
                new PickedFile(
                    folder.ToString(),
                    ResolveFolderName(resolver, folder),
                    null,
                    null,
                    () => Task.FromResult<Stream?>(null), null,
                    resolver is null ? null : PickedFileBookmarkProvider.CreateAccess(resolver, folder, true, grantFlags)),
            });
        }

        var files = new List<PickedFile>(uris.Count);

        foreach (var uri in uris)
        {
            var name = AndroidContentMetadata.ReadDisplayName(resolver, uri) ?? uri.LastPathSegment ?? string.Empty;

            ReadMetadata(resolver, uri, out var size, out var contentType);

            files.Add(new PickedFile(
                uri.ToString(),
                name,
                size,
                contentType,
                () => OpenRead(resolver, uri),
                mode == FileDialogMode.Save && resolver is not null
                    ? (source, token) => PickedFileStorage.SaveStreamAsync(
                        () => resolver.OpenOutputStream(uri, "wt"), source, token)
                    : null, resolver is null ? null : PickedFileBookmarkProvider.CreateAccess(resolver, uri, false, grantFlags)));
        }

        return new FileDialogResult(files);
    }

    /// <summary>
    /// 取 <c>ContentResolver</c>。<b>取不到就是 <c>null</c></b>，
    /// 后面每一步都按"问不出来"降级 —— 那是一个可解释的状态，不是崩溃。
    /// </summary>
    private static ContentResolver? SafeResolver(Activity activity)
    {
        try
        {
            return activity.ContentResolver;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 目录名：先问 <c>DISPLAY_NAME</c>（tree Uri 上的查询会落到那棵树的根文档），
    /// 问不出来再从 <c>DocumentsContract.GetTreeDocumentId</c> 的文档 id 里取最后一段
    /// （id 形如 <c>primary:Documents/Sub</c>），最后退回路径末段。
    ///
    /// <para>
    /// <b>为什么要有后两手</b>：某些 provider 对 tree Uri 不实现查询，
    /// 而文件对话框在"选文件夹"上给不出名字就等于没给结果 —— 一层层退，
    /// 直到有一个能用的答案（都拿不到就交空串，见 <see cref="PickedFile.Name"/> 的契约）。
    /// </para>
    /// </summary>
    private static string ResolveFolderName(ContentResolver? resolver, Uri uri)
    {
        var name = AndroidContentMetadata.ReadDisplayName(resolver, uri);
        if (!string.IsNullOrEmpty(name)) return name;

        try
        {
            var documentId = DocumentsContract.GetTreeDocumentId(uri);
            if (!string.IsNullOrEmpty(documentId))
            {
                var separator = documentId.LastIndexOf('/');
                var segment = separator >= 0 ? documentId.Substring(separator + 1) : documentId;

                // "primary:Documents" 这种形式的最后一段是冒号之后那截。
                var colon = segment.LastIndexOf(':');
                if (colon >= 0) segment = segment.Substring(colon + 1);

                if (segment.Length > 0) return segment;
            }
        }
        catch (Exception)
        {
            // 不是 tree Uri（或 provider 不认）—— 落到路径末段。
        }

        return uri.LastPathSegment ?? string.Empty;
    }

    /// <summary>
    /// 大小与内容类型，两格都向 <c>ContentResolver</c> 要。
    ///
    /// <para>
    /// <b>大小</b>：<c>_size</c> 列。<c>-1</c>（provider 说"我不知道"）与"取不到"一样交 <c>null</c>
    /// —— 一个负数尺寸对调用方毫无用处，而 <c>0</c> 是"确实 0 字节"（真的分得开）。
    /// </para>
    ///
    /// <para>
    /// <b>内容类型</b>：<c>ContentResolver.GetType</c>。<b>目录恒为 <c>null</c></b> ——
    /// 与其余各桥同一条收敛规则（连"这是个目录"都没有统一的词）。
    /// </para>
    ///
    /// <para>
    /// 全程<b>绝不抛</b>：权限被撤、provider 崩了、Uri 已经失效……一律落成两个 <c>null</c>。
    /// </para>
    /// </summary>
    private static void ReadMetadata(ContentResolver? resolver, Uri uri, out long? size, out string? contentType)
    {
        size = null;
        contentType = null;

        if (resolver is null) return;

        var raw = AndroidContentMetadata.QueryString(resolver, uri, SizeColumn);
        if (raw is not null && long.TryParse(raw, out var parsed) && parsed >= 0) size = parsed;

        try
        {
            var type = resolver.GetType(uri);
            if (!string.IsNullOrWhiteSpace(type)) contentType = type.Trim();
        }
        catch (Exception)
        {
            // 拿不到内容类型不是错误 —— 契约里这一格本来就是可空的。
        }
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 Android 实现：<b>走 <c>ContentResolver</c> 开流</b>。
    ///
    /// <para>
    /// ★ <b>这里刻意不走 <c>File.OpenRead(path)</c></b>：本平台给出的 <c>Path</c> 是
    /// <c>content://</c> 而不是文件系统路径，<c>File</c> 那一套认不出来。
    /// SAF 的访问权由系统兑现（免存储权限），而兑现它的唯一入口就是这个方法。
    /// </para>
    ///
    /// <para>
    /// <b>每次调用开一条新流</b>（契约要求可重复调用），打不开时返回 <c>null</c>（契约是"绝不抛"）。
    /// </para>
    /// </summary>
    private static Task<Stream?> OpenRead(ContentResolver? resolver, Uri uri)
    {
        if (resolver is null) return Task.FromResult<Stream?>(null);

        try
        {
            return Task.FromResult(resolver.OpenInputStream(uri));
        }
        catch (Exception)
        {
            return Task.FromResult<Stream?>(null);
        }
    }

    // ======================= 过滤器拼装 =======================

    /// <summary>
    /// 把过滤器集合拼成 MIME 列表（同一份切面里重复的 MIME 去重）。
    ///
    /// <para>
    /// <b>只有 MIME 这一面能用</b>：<c>Intent</c> 收的是 MIME，
    /// 不认识扩展名 —— 扩展名要变成 MIME 得自己维护一张映射表，而那正是本框架
    /// 明确拒绝的东西（会过期的知识）。所以扩展名切面在这里<b>只要没有 MIME 就落空</b>，
    /// 而 <c>FileTypeFilter.FromExtensions</c> 那条捷径已经在 Core 里把 MIME 派生好了
    /// （查的是内置表），两条路正好接上。
    /// </para>
    ///
    /// <para>UTI 切面同样如实忽略（那是 Apple 平台的词汇）。</para>
    /// </summary>
    internal static List<string> BuildMimeTypes(FileTypeFilterCollection filters)
    {
        var result = new List<string>();

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            foreach (var mimeType in filter.MimeTypes)
            {
                if (string.IsNullOrWhiteSpace(mimeType)) continue;

                var trimmed = mimeType.Trim();
                if (!result.Contains(trimmed)) result.Add(trimmed);
            }
        }

        return result;
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> → <b>换 Intent</b>（三个 action 是三个构造期输入），
    /// 换完之后把其余配置重放一遍 —— 否则
    /// <c>{ SuggestedFileName = "x", Mode = Save }</c> 会丢掉那个名字，
    /// 而 <c>{ Mode = Save, SuggestedFileName = "x" }</c> 不会。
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
    /// 理由不是"没查到"：SAF 的界面是<b>系统自带的 DocumentsUI</b>，不是本应用的窗口 ——
    /// 应用能给的只有那几个 extras，里面没有"标题"这一项（有 <c>EXTRA_TITLE</c>，但那是
    /// <b>文档名</b>不是对话框标题，语义不同，见 <see cref="MapSuggestedFileName"/>）。
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedStartLocation"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// SAF 的起点只能表达成一个 <b>provider 的 <c>content://</c> Uri</b>，
    /// 而"下载目录 / 图片目录"这些抽象位置在本平台没有可直接使用的 Uri 写法
    /// （每个 provider 的文档 id 形状都是它自己的事）。<b>刻意不猜</b>一个
    /// <c>com.android.externalstorage.documents/root/primary</c> 那样的串 ——
    /// 那是把某个具体 provider 的内部约定写进通用框架，换一台设备就可能失效。
    /// </para>
    /// </summary>
    private static void MapSuggestedStartLocation(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>本平台如实无落地位，空映射</b>。
    /// 列表 / 网格是 DocumentsUI 自己的界面，应用没有入口去设它。
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/>：<b>本平台如实无落地位，空映射</b>。
    /// 确认按钮在 DocumentsUI 的界面里，app 碰不到。
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.InitialDirectory"/> → <c>DocumentsContract.EXTRA_INITIAL_URI</c>
    /// （<c>[实测]</c>：<c>Intent.EXTRA_INITIAL_URI</c> <b>不存在</b>，这个 extra 在
    /// <c>DocumentsContract</c> 上，值是 <c>android.provider.extra.INITIAL_URI</c>）。
    ///
    /// <para>
    /// ⚠️ <b>只在该值已经是一个 <c>content://</c> Uri 时才写</b>：SAF 的起点必须是
    /// provider 的 Uri，而文件系统路径（<c>/data/…</c>、<c>/storage/…</c>）与它之间
    /// <b>没有通用的换算</b>（要靠 provider 的文档 id 约定）。所以：
    /// <list type="bullet">
    /// <item>调用方给的是 <c>content://…</c> → 原样写进去（这就是本平台能表达精确起点的唯一形式）；</item>
    /// <item>调用方给的是文件系统路径 → <b>如实忽略</b>（契约对此有明文：部分平台忽略它不是错误）。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// 另外它<b>只是一条建议</b>：provider 可以无视它（官方文档明说）。所以"起点没生效"
    /// 在本平台永远不是一个缺陷，而是一种正常结果。
    /// </para>
    /// </summary>
    private static void MapInitialDirectory(IFileDialogHandler handler, IFileDialog dialog)
    {
        var intent = handler.PlatformView?.View?.Native;
        if (intent is null) return;

        // ⚠️ `DocumentsContract.ExtraInitialUri` 是 **API 26+** 的常量，而本桥的
        // `SupportedOSPlatformVersion` 是 24（`[实测]`：不判这一句要吃三条 CA1416）。
        // 24–25 上"起点"如实无落地位 —— 契约对此有明文：平台可以忽略它，那不是错误。
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;

        var value = dialog.InitialDirectory;

        if (string.IsNullOrWhiteSpace(value))
        {
            intent.RemoveExtra(DocumentsContract.ExtraInitialUri);
            return;
        }

        Uri? parsed;
        try
        {
            // Android.Net.Uri.Parse 对不认识的串不抛（只把能认的部分解析出来），
            // 所以这里包一层只是为了"别的进程给的输入"这种极端情形。
            parsed = Uri.Parse(value);
        }
        catch (Exception)
        {
            parsed = null;
        }

        if (parsed is null ||
            !string.Equals(parsed.Scheme, ContentResolver.SchemeContent, StringComparison.OrdinalIgnoreCase))
        {
            intent.RemoveExtra(DocumentsContract.ExtraInitialUri);
            return;
        }

        intent.PutExtra(DocumentsContract.ExtraInitialUri, parsed);
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>Intent.EXTRA_TITLE</c>（<b>仅保存模式</b>）。
    ///
    /// <para>
    /// <c>EXTRA_TITLE</c> 在 <c>ACTION_CREATE_DOCUMENT</c> 上的语义正是"建议新建的文档名"，
    /// 所以这是本桥对 Save 形态最准确的一处落地位。
    /// </para>
    ///
    /// <para>
    /// 其余模式下把这个 extra <b>删掉</b>（而不是留着上次的值）：打开 / 选文件夹时
    /// 用户选的是<b>已存在</b>的项，没有"建议新名字"这回事，那个 extra 对它们也没有意义。
    /// 删掉是<b>可观察的</b>落地位，比"什么都不做"更容易查。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        var intent = handler.PlatformView?.View?.Native;
        if (intent is null) return;

        var name = dialog.SuggestedFileName;

        if (dialog.Mode != FileDialogMode.Save || string.IsNullOrWhiteSpace(name))
        {
            intent.RemoveExtra(Intent.ExtraTitle);
            return;
        }

        intent.PutExtra(Intent.ExtraTitle, name);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> → <c>Intent.EXTRA_ALLOW_MULTIPLE</c>
    /// （<b>仅打开模式有效</b>）。
    ///
    /// <para>
    /// <c>ACTION_OPEN_DOCUMENT_TREE</c> 与 <c>ACTION_CREATE_DOCUMENT</c> 都<b>不支持多选</b>
    /// （前者一次只选一棵树，后者只有一个目标）—— 所以这两个形态下如实删掉这个 extra：
    /// 平台没有这个能力，不是桥漏了实现。契约也写着多选只在部分平台的部分模式生效。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        var intent = handler.PlatformView?.View?.Native;
        if (intent is null) return;

        if (dialog.AllowMultiple && dialog.Mode == FileDialogMode.Open)
        {
            intent.PutExtra(Intent.ExtraAllowMultiple, true);
            return;
        }

        intent.RemoveExtra(Intent.ExtraAllowMultiple);
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>type</c> 与 <c>EXTRA_MIME_TYPES</c>。
    ///
    /// <para>
    /// <b>两条规则</b>：
    /// </para>
    /// <list type="number">
    /// <item><b>恰好一个 MIME</b> → 直接写进 <c>type</c>（这是 SAF 最标准的用法，
    /// DocumentsUI 会按它预过滤）。</item>
    /// <item><b>零个或多个</b> → <c>type</c> 写 <c>*/*</c>，真正的要求放进
    /// <c>EXTRA_MIME_TYPES</c>。<c>ACTION_OPEN_DOCUMENT</c> 上 <c>type</c> <b>不能为空</b>，
    /// 而"多个类型"只能靠这个 extra 表达 —— 所以"一个"与"多个/零个"是两条不同的路，
    /// 不是同一条的两种写法。</item>
    /// </list>
    ///
    /// <para>
    /// <b>选文件夹形态</b>：<c>ACTION_OPEN_DOCUMENT_TREE</c> 要求无 MIME 类型。
    /// DocumentsUI 的目录选择入口不匹配带 <c>*/*</c> 的请求，因此清除 <c>type</c> 和 MIME extra。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        var intent = handler.PlatformView?.View?.Native;
        if (intent is null) return;

        if (dialog.Mode == FileDialogMode.SelectFolder)
        {
            intent.SetType(null);
            intent.RemoveExtra(Intent.ExtraMimeTypes);
            return;
        }

        var mimeTypes = BuildMimeTypes(dialog.Filters);

        if (mimeTypes.Count == 1)
        {
            intent.SetType(mimeTypes[0]);
            intent.RemoveExtra(Intent.ExtraMimeTypes);
            return;
        }

        intent.SetType(AnyMimeType);

        if (mimeTypes.Count == 0)
        {
            intent.RemoveExtra(Intent.ExtraMimeTypes);
            return;
        }

        intent.PutExtra(Intent.ExtraMimeTypes, mimeTypes.ToArray());
    }
}
