using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
// ⚠️ 别名写在 namespace 之前 = 在**全局**命名空间里解析，认不出 `MicroSugar.Mxui` 下的短名
// （类声明处的 `ViewHandler<...>` 能写短名，是因为 namespace 嵌套在那儿生效；文件级 using 不在其中）。
// 所以这里与其余各桥一样写全限定名。
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Wasm.FileDialogPlatform>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="IFileDialog"/> 的 Wasm（浏览器）实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：承载它的
/// <c>&lt;input type="file"&gt;</c> 是 DOM 自带的东西，入口就在本工程自己的
/// <c>mxui.js</c> / <c>DocApiInterop</c> 里，没有额外的包要拖进来。
/// </para>
///
/// <para>
/// <b>它是八个桥里能力最少的一档</b>，而本桥的立场是<b>如实少给能力</b>而不是把缺口糊上：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Filters</c> → <c>accept</c> 属性（扩展名与 MIME <b>两者都吃</b>）、
/// <c>AllowMultiple</c> → <c>multiple</c> 属性、<c>Mode</c> → <c>webkitdirectory</c> 属性、
/// <c>SuggestedFileName</c> → 持有物上的下载名（仅 Save）</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>Title</c>（浏览器没有对话框标题这回事）、<c>InitialDirectory</c> 与
/// <c>SuggestedStartLocation</c>（<c>&lt;input&gt;</c> 收不了"从哪个目录开始"）、
/// <c>ViewMode</c>（呈现方式完全由浏览器与用户决定）、<c>CommitButtonText</c>
/// （按钮在浏览器自己的界面里，网页碰不到）—— 五者都用空映射登记，
/// 让"本桥考虑过这个键"在代码里可查</description></item>
/// <item><term>降级</term>
/// <description><see cref="FileDialogMode.Save"/>：浏览器没有原生保存对话框
/// （<c>showSaveFilePicker</c> 仅 Chromium 且有用户手势的前置条件），
/// <b>如实降级为提交真实内容后请求下载</b>；ShowAsync 返回惰性目标，SaveAsync 才提交。
/// 这不是"假装有一个保存对话框"—— 返回的那一项里 <c>Path</c>/<c>Size</c>/<c>ContentType</c>
/// 全为 <c>null</c>，因为浏览器不回传落地位置、也没有读回通道。</description></item>
/// </list>
///
/// <para>
/// <b>结果一侧</b>：<c>Size</c> 与 <c>ContentType</c> <b>都真的落地</b> ——
/// 它们是 <c>File.size</c> / <c>File.type</c>，<b>免费属性</b>（不用额外查询，也没有代价）。
/// <b>路径恒为 <c>null</c></b>：浏览器不给路径，这是本平台最硬的一条限制，
/// 所以"取内容"只能走 <see cref="PickedFile.OpenReadAsync"/>。
/// </para>
///
/// <para>
/// ⚠️ <b>一条仍未定论的桥内细节（<c>[待验]</c>）</b>：
/// 承载选择的 <c>&lt;input&gt;</c> 每次选取后必须重建，而"旧元素交出的 <c>Blob</c>
/// 在元素被摘掉之后是否仍可读"要实测。本桥按文档给的<b>最稳做法</b>实现 ——
/// JS 侧把 <c>File</c> 对象登记在自己的表里（<b>与元素的 DOM 生命周期无关</b>），
/// 内容在 <see cref="PickedFile.OpenReadAsync"/> 被调用时才真正读出来。
/// 于是无论那条实测结论是哪一边，本桥返回的流都不依赖元素是否还在文档里。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    /// <summary>
    /// 平台用来表示"<b>我不知道这是什么类型</b>"的 MIME。
    ///
    /// <para>
    /// 它与 WinUI 桥的 <c>UnknownContentType</c> 是同一条跨平台口径：
    /// "像答案的非答案"必须落成 <c>null</c>，否则同一种"平台答不出"在不同桥里会得到两个词。
    /// 浏览器给未知类型时通常交<b>空串</b>，但也可能交这个值（沿袭系统类型推断），两条都收。
    /// </para>
    /// </summary>
    private const string UnknownContentType = "application/octet-stream";

    /// <summary>
    /// 已交给 JS、尚未回调的两组回调（pick 一份、read 一份）。
    ///
    /// <para>
    /// <b>read 那一份真的会同时有多项</b>：<see cref="PickedFile.OpenReadAsync"/> 是交给调用方的，
    /// 对多个 <see cref="PickedFile"/> 同时读（<c>Task.WhenAll</c>）或对同一个连读两次都是正当用法。
    /// <b>pick 那一份正常最多一项</b>（<see cref="_isShowing"/> 挡掉了并发呈现），
    /// 但它与 read 共用同一套装置 —— 两处形状不同才是日后出错的地方。
    /// </para>
    ///
    /// <para>
    /// 装置本身（为什么是集合而不是一个槽、为什么必须留强引用）见
    /// <see cref="PendingJsCallbacks"/>。
    /// </para>
    /// </summary>
    private readonly PendingJsCallbacks _pendingPicks = new();
    private readonly PendingJsCallbacks _pendingReads = new();

    /// <summary>
    /// 没给建议文件名时，交给浏览器的下载名。
    ///
    /// <para>
    /// Save 的降级路径<b>必须有一个名字</b>（<c>&lt;a download&gt;</c> 没有名字就用浏览器的
    /// 默认名 <c>"download"</c>）。这里显式写出来，是为了让"用户没给名字"这情形下
    /// 落到文件名上的东西是<b>本框架选的、写在代码里的</b>，而不是浏览器随手给的。
    /// </para>
    /// </summary>
    private const string DefaultDownloadName = "download";

    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘等非布局对象同一处理：上游那几个键对不是 <c>IView</c> 的虚拟视图是空操作，
    /// 链上来是为了让本对象也能被全局规则覆盖，而不是另起一套生命周期）。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Filters)] = MapFilters,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            [nameof(IFileDialog.Mode)] = MapMode,

            // —— 如实无落地位的五个 ——
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.InitialDirectory)] = MapInitialDirectory,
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
    /// 元素重建之后要重放的全部配置键。
    ///
    /// <para>
    /// <b>为什么这里需要重放，而别处只在 Mode 变化时需要</b>：本桥的原生对象<b>每次呈现前都要换一个</b>
    /// （<c>&lt;input&gt;</c> 选取过就不能再用，见 <c>FileDialogPlatform</c> 的类注释），
    /// 而写在元素属性上的配置会随旧元素一起消失。属性映射只在属性<b>变化</b>时跑，
    /// 所以"重建之后不重放"的症状是：<b>第一次呈现过滤器是对的，第二次就没了</b>
    /// —— 一个只在第二次可见的缺陷。
    /// </para>
    ///
    /// <para>
    /// 清单<b>从映射表里推导</b>而不是手写（手写的会在"有人往映射里加了键"时静默过期）。
    /// </para>
    ///
    /// <para>
    /// ★ <b><see cref="IFileDialog.Mode"/> 不在这张清单里，但它照样必须被重放</b> ——
    /// 它由 <see cref="AlignElement"/> 亲自写回元素。**不能**靠
    /// <c>UpdateValue(nameof(Mode))</c> 重放：那条路会由 <see cref="MapMode"/> 再进一次
    /// <see cref="AlignElement"/>，而后者又要重放这张清单 —— 递归。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这条"排除 Mode"的注记原先写的是"Mode 在本桥只影响哪些键有落地位"，
    /// 那是错的</b>（2026-09-22 订正）：<see cref="MapMode"/> 自己就<b>往元素上写
    /// <c>webkitdirectory</c></b>。照那句错话实现的后果实测到了 ——
    /// 只重放键清单、不重放 Mode ⇒ 元素每次重建都丢掉目录属性 ⇒
    /// <b>选文件夹形态每次都退化成选文件</b>（见 <see cref="AlignElement"/>）。
    /// </para>
    /// </summary>
    private static readonly string[] KeysReplayedOnRebuild = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// 建立平台元素。<see cref="FileDialogPlatform"/> 此时<b>不建 DOM 元素</b> ——
    /// 它按需创建（第一次映射或第一次呈现），所以一个从没被映射过、也没被呈现过的
    /// 对话框不会在页面上留下一个隐藏的 <c>&lt;input&gt;</c>。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, nint.Zero, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：DOM 元素用得着时才建，接线在呈现那一步完成。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：断开时由 <c>PlatformView</c> 的释放动作通知持有物把元素摘掉
    /// （理由见该类型注释 —— 摘元素不影响已经交出去的 <c>File</c>）。
    /// </summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的选择器。用来挡掉重入（理由见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：本平台是<b>单线程</b>的（浏览器端的 .NET 只有一条线程，
    /// C# 代码与 JS 事件回调共用它，见 <c>MxuiDispatcher</c>），
    /// 所以不存在"跨线程触碰 DOM"这回事，<c>IsInvokeRequired</c> 恒为 <c>false</c>。
    /// 下面仍然写了一次调度器判断：它在本平台<b>永远走不到那条分支</b>，
    /// 但保持与其余七桥同一形状，是为了将来若开启 WASM 多线程（<c>WasmEnableThreads</c>），
    /// 这里不需要改结构就已经是对的。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 返回值是 <c>null</c>（"这次呈现起不来"）而不是空结果 —— 后者会被当成"用户取消"，
    /// 那是个假话。这个位不能靠"用户点不到"来省：<c>await</c> 期间事件循环是活的，
    /// 定时器 / 续体完全可能再调进来。
    /// </para>
    ///
    /// <para>
    /// ★★ <b>浏览器还要求"打开选择器的那一刻有有效的用户手势"</b>，这是本平台最硬的一条限制，
    /// 而且它<b>不是本桥能绕过的</b>：Chromium 的 transient activation 只活 5 秒，
    /// 过期之后 <c>input.click()</c> 会被<b>静默丢弃</b>（没有 <c>change</c>、没有 <c>cancel</c>）。
    /// 于是 <c>await ShowAsync(); await ShowAsync();</c> 这种写法在浏览器上<b>第二次起不来</b> ——
    /// 用户在第一个对话框里挑文件花掉的时间早就超过 5 秒了。
    /// </para>
    ///
    /// <para>
    /// <b>本桥对这种情况的处理是如实返回 <c>null</c></b>（"这次呈现起不来"，不是"用户取消"），
    /// 而不是让调用方永远等下去。判据取 <c>navigator.userActivation.isActive</c> ——
    /// 它正是浏览器打开选择器时检查的那个前提，不是猜的（见 <c>mxui.js</c> 的 <c>pickFile</c>）。
    /// </para>
    ///
    /// <para>
    /// 想连续呈现两次，<b>唯一诚实的做法是让第二次也落在一次新的用户手势里</b>
    /// （例如用户再点一次按钮）。浏览器不给"凭代码凭空打开第二次"这条路。
    /// </para>
    ///
    /// <para>
    /// <b>owner 被整体忽略</b>（契约里点名的唯一一处）：浏览器里没有"模态对话框依附某窗口"
    /// 这回事 —— <c>&lt;input type="file"&gt;</c> 是 DOM 元素，没有宿主窗口的概念。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<FileDialogResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        if (dispatcher is null || !dispatcher.IsInvokeRequired) return ShowCoreAsync();

        return dispatcher.InvokeAsync(() => ShowCoreAsync());
    }

    /// <summary>
    /// 真正弹一次。<b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private async Task<FileDialogResult?> ShowCoreAsync()
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        if (platform is null) return null;

        IFileDialog? dialog;
        try
        {
            // ⚠️ 泛型 ViewHandler 的 VirtualView 在未装配时是**抛异常**而非返回 null
            // （既有事实，见 WindowHandler 的 UpdateClientSize 注释），所以这里包在 try 里。
            dialog = VirtualView;
        }
        catch (Exception)
        {
            return null;
        }

        if (dialog is null) return null;

        _isShowing = true;
        try
        {
            return dialog.Mode == FileDialogMode.Save
                ? SaveByDownload(dialog, platform)
                : await PickAsync(dialog, platform).ConfigureAwait(true);
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。这里兜住的都是
            // DOM / JS 互操作层的意外（元素被宿主脚本挪走、跨域隔离策略拦下 FileReader…）。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// Save 模式返回惰性下载目标；ShowAsync 不下载空文件。
    /// 应用在独立用户操作中调用 PickedFile.SaveAsync，分块传入真实内容后才请求下载。
    /// 浏览器不返回实际落盘路径或确认，只能报告 DownloadRequested；无读回通道。
    /// </summary>
    private static FileDialogResult? SaveByDownload(IFileDialog dialog, FileDialogPlatform platform)
    {
        var name = platform.SuggestedName;
        if (string.IsNullOrEmpty(name)) name = DefaultDownloadName;

        var contentType = FirstMimeType(dialog.Filters);
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        return new FileDialogResult(new[]
        {
            new PickedFile(null, name, null, null, () => Task.FromResult<Stream?>(null), (source, token) =>
            {
                Task<PickedFileSaveStatus> Save() => DownloadContentWriter.SaveAsync(source, token,
                    () => DomApiInterop.BeginDownload(name, contentType ?? string.Empty),
                    DomApiInterop.AppendDownload, DomApiInterop.CommitDownload, DomApiInterop.AbortDownload);
                return dispatcher is not null && dispatcher.IsInvokeRequired
                    ? dispatcher.InvokeAsync(Save, token) : Save();
            }),
        });
    }

    /// <summary>
    /// 打开 / 选文件夹：<b>先重建元素、重放配置，再点开并等结果</b>。
    ///
    /// <para>
    /// 顺序不能反：重建会把写在属性上的配置抹掉，所以"重建 → 重放 → 点"是唯一正确的次序
    /// （见 <see cref="KeysReplayedOnRebuild"/>）。
    /// </para>
    /// </summary>
    private async Task<FileDialogResult?> PickAsync(IFileDialog dialog, FileDialogPlatform platform)
    {
        platform.Rebuild();

        // ★ 重建之后必须把"当前形态"**完整**重新对齐到新元素上 —— 见 AlignElement。
        //   它一次做完两件事：写回 Mode 自己的落地位（webkitdirectory）+ 重放其余全部配置键。
        //   ⚠️ 少了前者是个**静默**缺陷：选文件夹形态会退化成选文件，而返回值照样"有内容"
        //   （一个名字为空的项），看起来只像"目录名没拿到"，不像"形态没生效"。
        AlignElement(this, dialog);

        var input = platform.Input;
        if (input is null) return null;

        var payload = await PickJsonAsync(input).ConfigureAwait(true);
        if (payload is null) return null;

        return BuildResult(dialog, payload);
    }

    /// <summary>
    /// 点开选择器并等那段 JSON。返回 <c>null</c> 表示"这次呈现没拿到结果"。
    ///
    /// <para>
    /// 回调装置（为什么用 <c>TaskCompletionSource</c> 接 JS 的异步回调、
    /// 为什么每次调用各持一份委托）见 <see cref="PendingJsCallbacks"/>。
    /// </para>
    /// </summary>
    private async Task<string?> PickJsonAsync(JSObject input)
        => await _pendingPicks
            .Await(callback => DomApiInterop.PickFile(input, callback))
            .ConfigureAwait(true);

    /// <summary>
    /// 把 JS 交回来的那段 JSON 翻成契约的结果。
    ///
    /// <para>
    /// <b>三条出路必须分开</b>（判定集中在 <see cref="PickStatus"/>，那里有理由）：
    /// <c>picked</c> → 正常结果；<c>canceled</c> → <b>空结果</b>（"用户取消"，一句真话）；
    /// 其余（含 <c>blocked</c>）→ <b><c>null</c></b>（"这次呈现没拿到结果"）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b><c>blocked</c> 绝不能落成空结果</b>：空结果在契约里的意思是"用户取消了"，
    /// 而 <c>blocked</c> 是<b>选择器连界面都没出现过</b>（浏览器因为缺少有效的用户手势
    /// 拒绝了这次打开，见 <c>mxui.js</c> 的 <c>pickFile</c>）—— 那是把没发生的事说成发生了。
    /// 这与 <c>ShowAsync</c> 里"重入被挡时返回 <c>null</c> 而不是空结果"是同一条口径。
    /// </para>
    /// </summary>
    private FileDialogResult? BuildResult(IFileDialog dialog, string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var status = root.TryGetProperty("status", out var statusElement)
                ? statusElement.GetString()
                : null;

            switch (PickStatus.Classify(status))
            {
                // "用户取消"是正常答案（空结果），不是失败（null）。
                case PickOutcome.Canceled:
                    return new FileDialogResult(Array.Empty<PickedFile>());

                // blocked（浏览器拒绝打开）与认不出来的 status 都走这里。
                case PickOutcome.Unavailable:
                    return null;

                default:
                    return dialog.Mode == FileDialogMode.SelectFolder
                        ? BuildFolderResult(root)
                        : BuildFileResult(root);
            }
        }
        catch (Exception)
        {
            // JSON 走样 = 这次呈现没拿到结果。刻意不当作"取消"：那是另一种假话。
            return null;
        }
    }

    /// <summary>
    /// 打开文件形态：<b>一项一条</b>，源数据就是 <c>File</c> 的三个免费属性。
    ///
    /// <para>
    /// <c>Path</c> 恒为 <c>null</c>（浏览器不给路径，见 <see cref="PickedFile.Path"/> 的说明）。
    /// </para>
    /// </summary>
    private FileDialogResult BuildFileResult(JsonElement root)
    {
        var files = new List<PickedFile>();

        if (root.TryGetProperty("files", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var id = GetInt32(item, "id");
                if (id <= 0) continue;

                var name = GetString(item, "name") ?? string.Empty;
                var size = ToNullableSize(GetDouble(item, "size"));

                files.Add(new PickedFile(
                    null,
                    name,
                    size,
                    NormalizeContentType(GetString(item, "type")),
                    () => ReadAsync(id)));
            }
        }

        return new FileDialogResult(files);
    }

    /// <summary>
    /// 选文件夹形态：<b>整次选择收成一项</b>（用户选的是一个目录，不是目录里的文件）。
    ///
    /// <para>
    /// <b>目录名从哪来</b>：优先读 <c>input.webkitEntries[0].name</c>
    /// （Chrome / Edge 给得出，JS 侧放在 <c>dir</c> 字段里）；拿不到就用第一个文件的
    /// <c>webkitRelativePath</c> 的第一段推 —— 那个路径<b>本来就是相对被选目录的</b>，
    /// 所以它的首段就是目录名。两条都拿不到时交<b>空名字</b>：
    /// <see cref="PickedFile.Name"/> 的契约是"不为 null"，而空串在"连名字都问不出来"
    /// 这个（真实的）情形下是唯一诚实的答案。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>如实记一条平台局限</b>：一个既空又没有 <c>webkitEntries</c> 的目录
    /// （例如 Firefox 上选了空目录）会让本次选择看起来什么都没发生 ——
    /// 这是浏览器在该形态下不给目录名的结果，不是本桥把结果吞了。
    /// </para>
    ///
    /// <para>
    /// <c>Size</c> / <c>ContentType</c> 一律 <c>null</c>（目录不是文件，
    /// 与其余七桥同一条收敛规则），<c>OpenReadAsync</c> 恒 <c>null</c>
    /// （目录不是可读的文件流）。
    /// </para>
    /// </summary>
    private static FileDialogResult BuildFolderResult(JsonElement root)
    {
        var name = GetString(root, "dir") ?? string.Empty;

        if (name.Length == 0 &&
            root.TryGetProperty("files", out var list) &&
            list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var relative = GetString(item, "rel");
                if (string.IsNullOrEmpty(relative)) continue;

                var separator = relative.IndexOf('/');
                name = separator > 0 ? relative.Substring(0, separator) : relative;
                break;
            }
        }

        return new FileDialogResult(new[]
        {
            new PickedFile(null, name, null, null, () => Task.FromResult<Stream?>(null)),
        });
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 Wasm 实现：<b>回头向 JS 要那份已登记的文件内容</b>。
    ///
    /// <para>
    /// <b>每次调用重新取一遍</b>（契约要求可重复调用，每次返回新流），拿到的是一个
    /// <c>MemoryStream</c> —— 调用方各自 <c>Dispose</c> 互不影响。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>内容是一次性全读进内存的</b>（JS 侧 <c>readFileAsBase64</c> 交回整份 base64）。
    /// 这不是偷懒：浏览器里<b>没有同步读取 Blob 的手段</b>（<c>FileReaderSync</c> 只在 Worker 里可用），
    /// 而本平台单线程 ——「交一个惰性流、读的时候再等 JS」会在单线程上直接死锁。
    /// 所以内容必须在"可以 await 的那一刻"整体取回来，代价是大文件会整份驻留内存。
    /// 这样能及时保留数据（"立刻把 Blob 的内容抓下来"），
    /// 也是那条 <c>[待验]</c> 出结论之前本桥必须守住的形状。
    /// </para>
    /// </summary>
    private async Task<Stream?> ReadAsync(int id)
    {
        try
        {
            // ★ 走 _pendingReads（一个集合）而不是自己拿一个字段存回调：本方法**可以**被并发调用
            //   （对多个 PickedFile 同时 OpenReadAsync、或对同一个连读两次都是正当用法），
            //   单槽字段会让先来的那条永远等不到结果 —— 挂死，且没有任何异常可查。
            var base64 = await _pendingReads
                .Await(callback => DomApiInterop.ReadFileAsBase64(id, callback))
                .ConfigureAwait(true);

            // 空串 = JS 侧说"拿不到"（id 不在登记表里 / 读取失败）。
            if (string.IsNullOrEmpty(base64)) return null;

            return new MemoryStream(Convert.FromBase64String(base64), writable: false);
        }
        catch (Exception)
        {
            // 契约是"绝不抛"：读不了就返回 null。
            return null;
        }
    }

    /// <summary>
    /// 过滤器里第一条 MIME，供 Save 的下载降级用（Blob 的 type）。
    /// 一条都没有时返回 <c>null</c> —— 那表示"不说"，而不是"猜一个"。
    /// </summary>
    private static string? FirstMimeType(FileTypeFilterCollection filters)
    {
        foreach (var filter in filters)
        {
            if (filter is null) continue;

            foreach (var mimeType in filter.MimeTypes)
            {
                if (string.IsNullOrWhiteSpace(mimeType)) continue;
                return mimeType.Trim();
            }
        }

        return null;
    }

    // ======================= 归一化 =======================

    /// <summary>
    /// JS 的 number → <c>long?</c>。<c>null</c> = "这个值不可用"。
    ///
    /// <para>
    /// 越界（负数 / 超过 <c>long.MaxValue</c> / 非整数）一律交 <c>null</c>：
    /// 交一个钳过的值会让调用方看到一个<b>没发生过的大小</b>，比"不知道"更坏。
    /// </para>
    /// </summary>
    internal static long? ToNullableSize(double? size)
    {
        if (size is not { } value) return null;
        if (double.IsNaN(value) || double.IsInfinity(value)) return null;
        if (value < 0d) return null;
        if (value > long.MaxValue) return null;

        return (long)value;
    }

    /// <summary>内容类型归一：空 → <c>null</c>；<c>application/octet-stream</c> → <c>null</c>（理由见该常量）。</summary>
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
    /// 把过滤器集合拼成 <c>accept</c> 属性的值。
    ///
    /// <para>
    /// <b>两个切面都放进去</b>（扩展名与 MIME，逗号分隔）：<c>accept</c> 本来就<b>两种都吃</b>
    /// （这是 Wasm 唯一同时吃两面的一档）。
    /// </para>
    ///
    /// <para>
    /// <b>三面皆空的过滤器不加任何东西</b>（它表示"不限制"，而"不限制"在本平台的表达
    /// 恰恰就是<b>没有 accept 条目</b>）。这一点与 WinUI 桥相反 —— 那边必须凑出一个
    /// <c>"*"</c>，因为 <c>FileTypeFilter</c> 空列表会让 <c>Pick*Async</c> 以
    /// <c>E_INVALIDARG</c> 失败（平台的硬要求）；本平台没有这个要求，
    /// 所以<b>不为迎合平台去发明一条过滤条件</b>。
    /// </para>
    ///
    /// <para>
    /// UTI 切面如实忽略（<c>accept</c> 不认识 UTI，那是 Apple 平台的词汇）。
    /// </para>
    /// </summary>
    internal static string BuildAccept(FileTypeFilterCollection filters)
    {
        var entries = new List<string>();

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            foreach (var extension in filter.Extensions)
            {
                if (string.IsNullOrWhiteSpace(extension)) continue;
                var trimmed = extension.Trim();
                if (!entries.Contains(trimmed)) entries.Add(trimmed);
            }

            foreach (var mimeType in filter.MimeTypes)
            {
                if (string.IsNullOrWhiteSpace(mimeType)) continue;
                var trimmed = mimeType.Trim();
                if (!entries.Contains(trimmed)) entries.Add(trimmed);
            }
        }

        return string.Join(",", entries);
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// 把<b>当前形态</b>完整对齐到（当前那个）元素上：先写形态自己的落地位，再重放其余全部配置键。
    ///
    /// <para>
    /// <b>为什么单独成一个方法</b>：有两处需要"把当前状态向元素对齐一遍"，而它们的语义完全相同 ——
    /// ① <see cref="MapMode"/>（<c>Mode</c> 变化时）；② <see cref="PickAsync"/>（元素被重建之后）。
    /// 分成两份写的后果<b>已经实测到过一次</b>：<see cref="PickAsync"/> 只重放了键清单、
    /// 漏了 <c>webkitdirectory</c>，于是<b>选文件夹形态在每次呈现时都退化成选文件</b>
    /// —— 症状是"弹是弹出来了，但交回的目录名恒为空"（2026-09-22 用真浏览器抓图 + 读
    /// <c>&lt;input&gt;</c> 属性定到的：呈现前 <c>webkitdirectory=true</c>，呈现后 <c>false</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 <c>Mode</c> 不走 <c>UpdateValue</c></b>：<see cref="MapMode"/> 就是
    /// <c>Mode</c> 的映射器，它会调回本方法 —— 那就是递归。所以本方法把"写形态属性"
    /// 与"重放键清单"一起做完，调用方只管调它一次。
    /// </para>
    ///
    /// <para>
    /// <b>幂等</b>：两个方向都显式写（选文件夹 ⇒ 加属性；其余 ⇒ 删属性），
    /// 所以重复调用只是把"当前状态"再向元素对齐一遍，没有副作用。
    /// </para>
    /// </summary>
    private static void AlignElement(FileDialogHandler handler, IFileDialog dialog)
    {
        // 形态决定"选文件"还是"选目录"，这是本平台唯一一处 Mode 真的写到属性上的地方。
        // webkitdirectory 是布尔属性：存在即"选择目录"，所以两个方向都要显式处理。
        var input = handler.PlatformView?.View?.Input;
        if (input is not null)
        {
            if (dialog.Mode == FileDialogMode.SelectFolder)
                DomApiInterop.SetAttribute(input, "webkitdirectory", string.Empty);
            else
                DomApiInterop.RemoveAttribute(input, "webkitdirectory");
        }

        // 另有两个键的落地位跟着形态走（Filters 在选文件夹时无落地位、AllowMultiple
        // 只在打开文件时有效），而属性映射只在属性**变化**时跑 —— 所以必须在这里重放。
        foreach (var key in KeysReplayedOnRebuild) handler.UpdateValue(key);
    }

    /// <summary>
    /// <see cref="IFileDialog.Mode"/>：本桥<b>没有可写的属性</b>（三个形态共用同一个
    /// <c>&lt;input&gt;</c> 元素），但它有两处真实影响 —— <b>自己往元素上写
    /// <c>webkitdirectory</c></b>，以及决定<b>哪些键有落地位</b>。
    /// 两件事都归 <see cref="AlignElement"/> 管（那里也是 <see cref="PickAsync"/> 重建后走的同一条路）。
    ///
    /// <para>
    /// 而属性映射只在属性<b>变化</b>时跑，于是 <c>{ Filters = …, Mode = SelectFolder }</c>
    /// 会留下上一次写进去的 <c>accept</c>，<c>{ Mode = SelectFolder, Filters = … }</c> 不会
    /// —— 一个完全取决于对象初始化器书写顺序的隐蔽缺陷（WinForms / GTK4 两桥都实测抓到过同源问题）。
    /// 修法与那两桥一致：<b>重放全部配置键</b>（<see cref="AlignElement"/> 的后半段）。
    /// </para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;

        AlignElement(h, dialog);
    }

    /// <summary>
    /// <see cref="IFileDialog.Title"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"：<c>&lt;input type="file"&gt;</c> 弹出的选择器是<b>浏览器自己的界面</b>，
    /// 页面拿不到它的标题栏，也没有任何属性可以影响它。所以这里连"兜底成别的什么"都无从谈起。
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.InitialDirectory"/>：<b>本平台如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 出于隐私考虑，浏览器<b>根本不接受网页指定"从哪个目录开始"</b> ——
    /// <c>&lt;input&gt;</c> 上没有任何相关属性。契约对此的态度是明确的：
    /// 部分平台忽略它不是错误（见该属性的说明，Wasm 被点名）。
    /// </para>
    /// </summary>
    private static void MapInitialDirectory(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedStartLocation"/>：<b>本平台如实无落地位，空映射</b>。
    /// 与 <see cref="MapInitialDirectory"/> 同因 —— 抽象的起点也表达不了，本平台两个键都收下不了。
    /// </summary>
    private static void MapSuggestedStartLocation(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>本平台如实无落地位，空映射</b>。
    /// 列表 / 缩略图在本平台是<b>浏览器界面的用户偏好</b>（用户自己在选择器里切），
    /// 网页没有入口去设它。
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/>：<b>本平台如实无落地位，空映射</b>。
    /// 确认按钮属于浏览器自己的界面（通常是"打开"/"上传"），页面碰不到它。
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → <c>accept</c> 属性；<b>选文件夹形态下如实无落地位</b>。
    ///
    /// <para>
    /// 选文件夹时把这个属性<b>清掉</b>（而不是留着上次的值）：用户选的是<b>目录</b>，
    /// "哪些文件类型可选"在该形态下本就没有要表达的东西 —— 与 GTK3 / WinUI 两桥那条
    /// 已拍板的口径一致。清掉是<b>可观察的</b>落地位，
    /// 比"什么都不做、留着上一次的值"更容易查。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        var input = handler.PlatformView?.View?.Input;
        if (input is null) return;

        if (dialog.Mode == FileDialogMode.SelectFolder)
        {
            DomApiInterop.RemoveAttribute(input, "accept");
            return;
        }

        var accept = BuildAccept(dialog.Filters);

        // 空 = 不过滤。删掉属性而不是写空串 —— "没有 accept 条目"与"accept="""
        // 在 HTML 里语义相同，但删掉之后从 DOM 上看不出这里曾经被写过什么。
        if (accept.Length == 0) DomApiInterop.RemoveAttribute(input, "accept");
        else DomApiInterop.SetAttribute(input, "accept", accept);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> → <c>multiple</c> 属性；<b>仅打开文件形态有效</b>。
    ///
    /// <para>
    /// 选文件夹形态下本平台<b>选不了多个目录</b>（<c>webkitdirectory</c> 一次只交一个目录的内容），
    /// 所以那边如实不写这个属性 —— 但那是"平台没有这个能力"，不是桥漏了实现。
    /// </para>
    ///
    /// <para>
    /// <c>multiple</c> 是布尔属性：<b>存在即真、不存在即假</b>。所以"不允许多选"要
    /// <b>删掉属性</b>而不是写 <c>"false"</c> —— 后者在 HTML 里同样<b>存在</b>，
    /// 也就是"允许多选"（一个典型的、读起来完全正确的错误）。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        var input = handler.PlatformView?.View?.Input;
        if (input is null) return;

        var selectable = dialog.AllowMultiple && dialog.Mode == FileDialogMode.Open;

        if (selectable) DomApiInterop.SetAttribute(input, "multiple", string.Empty);
        else DomApiInterop.RemoveAttribute(input, "multiple");
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/>：<b>记在持有物上，供 Save 的下载降级使用</b>。
    ///
    /// <para>
    /// ⚠️ <b>它是本桥唯一一个不落到 DOM 上的配置键</b>，因为 Save 形态根本没有元素
    /// （那条路是触发下载）。但它的落地点仍在<b>平台这一侧</b>（持有物的字段），
    /// 而不是"呈现时回头去读虚拟视图" —— 后者会打破全框架一致的那条形状
    /// （配置先落到平台，呈现只读平台）。
    /// </para>
    ///
    /// <para>
    /// 只在 <see cref="FileDialogMode.Save"/> 下被读到，但这里<b>不做模式分流</b>：
    /// 别的模式下它只是一段没人读的字符串，而做分流反而要在模式变化时补一次重放
    /// （这一段已经在 <see cref="MapMode"/> 里统一做了）。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        var platform = handler.PlatformView?.View;
        if (platform is null) return;

        var name = dialog.SuggestedFileName;
        platform.SuggestedName = string.IsNullOrWhiteSpace(name) ? null : name;
    }

    // ======================= JSON 小工具 =======================

    /// <summary>
    /// 读一个字符串字段。字段不存在 / 类型不对 / 值是 <c>null</c> 一律交 <c>null</c> ——
    /// 调用方按"平台没给"处理。<b>刻意不交空串</b>：那是"平台给了一个空值"，
    /// 与本平台这几处的语义不同（<see cref="NormalizeContentType"/> 那条"空串也算没给"
    /// 是<b>那一个字段</b>的收敛规则，不是通例）。
    /// </summary>
    private static string? GetString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return null;
        return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    /// <summary>读一个数值字段。缺失 / 非数值交 <c>null</c>。</summary>
    private static double? GetDouble(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return null;
        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? number
            : null;
    }

    /// <summary>读一个整数字段。缺失 / 非整数交 <c>0</c>（id 从 1 开始，所以 0 天然是"没有"）。</summary>
    private static int GetInt32(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : 0;
    }
}
