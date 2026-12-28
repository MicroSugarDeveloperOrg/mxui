using System.Windows.Forms;

// WinForms 侧的同名类型一律走别名。
//
// 本文件所在命名空间 MicroSugar.Mxui.WinForms 位于 MicroSugar.Mxui <b>之内</b>，
// 所以外层命名空间里的类型会优先匹配到裸名（ButtonHandler 的 Size / Point 就是这么被抢走的）。
// 眼下 Core 里没有 OpenFileDialog / SaveFileDialog 这类名字（它们住在 Core/Controls，
// 而 Bridge 只引用 Core / 见 README 的分层约束），所以裸名今天能解析对 ——
// 但"把 Controls 的 OpenFileDialog 改名"曾经讨论过，
// 那件事的根因就是本平台这几个同名类。写别名是让"将来有人给本工程加上 Controls 引用"时
// 不会得到一片 CS0104。
using WinFormsFileDialog = System.Windows.Forms.FileDialog;
using WinFormsOpenFileDialog = System.Windows.Forms.OpenFileDialog;
using WinFormsSaveFileDialog = System.Windows.Forms.SaveFileDialog;
using WinFormsFolderBrowserDialog = System.Windows.Forms.FolderBrowserDialog;
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.WinForms.FileDialogPlatform>>;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="IFileDialog"/> 的 WinForms 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择，三种模式分别落到三个原生类上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：三个对话框入口
/// （<c>OpenFileDialog</c> / <c>FolderBrowserDialog</c> / <c>SaveFileDialog</c>）
/// 全在 <c>System.Windows.Forms</c> 这个主场 TFM 内，没有额外的包要拖进来。
/// 所以 <c>ViewHandlerProvider</c> 直接登记它，不另开子 Provider。
/// </para>
///
/// <para>
/// <b>平台元素是 <see cref="FileDialogPlatform"/></b>（而不是某个原生对话框类型的
/// <c>PlatformView</c>）：三种模式是三个互不继承的类，而 <c>PlatformView</c> 建好之后换不掉。
/// 该持有物负责"按 Mode 给出当前原生对象"，本类负责把配置映射上去、把结果取回来。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（这是本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><see cref="IFileDialog.Mode"/> / <c>Title</c> / <c>Filters</c> /
/// <c>AllowMultiple</c> / <c>InitialDirectory</c> / <c>SuggestedStartLocation</c> /
/// <c>SuggestedFileName</c>（仅 Save）</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>ViewMode</c>（WinForms 不暴露 <c>FOLDERVIEWMODE</c>）、
/// <c>CommitButtonText</c>（<c>FileDialog</c> 上没有这个属性，Vista 对话框的
/// <c>IFileDialog::SetOkButtonLabel</c> 没被 WinForms 暴露）——
/// 两者都用空映射登记，见 <see cref="MapViewMode"/> 与 <see cref="MapCommitButtonText"/></description></item>
/// </list>
///
/// <para>
/// <b>结果一侧</b>：<see cref="PickedFile"/> 的 <c>Size</c> <b>真的落地</b>（<c>FileInfo</c> 读一次元数据，
/// 目录与不存在的路径如实给 <c>null</c>）；而 <c>ContentType</c> <b>恒为 <c>null</c></b> ——
/// shell 对话框只回路径，<b>没有内容类型可给</b>，本桥刻意不按扩展名去猜
///（那需要一份必然过期的"扩展名 → MIME"镜像表）。这是"如实无落地位"，不是漏实现，
/// 见 <see cref="Add"/> 与 <see cref="ReadSize"/>。
/// </para>
///
/// <para>
/// <b>呈现方式</b>：<c>ShowDialog</c> 在 UI 线程上是"阻塞但泵消息"的
/// （WinForms 模态对话框的固有形态），跨线程调用则先封送到 UI 线程。
/// 完整取舍写在 <see cref="ShowAsync"/> 上。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileDialogPlatform>>, IFileDialogHandler, IFileDialogPresenter
{
    public FileDialogHandler() : base(FileDialogMapper, FileDialogCommandMapper) { }

    /// <summary>
    /// 配置 → 原生对象。链在全局 <c>ViewHandler.ViewMapper</c> 之上
    /// （与托盘、容器等非布局对象同一处理）：上游那两个键（背景 / 裁剪）对
    /// 不是 <c>IView</c> 的虚拟视图是空操作，链上来是为了让本对象也能被
    /// 全局规则覆盖，而不是另起一套生命周期。
    /// </summary>
    public static readonly IPropertyMapper<IFileDialog, IFileDialogHandler> FileDialogMapper =
        new PropertyMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewMapper)
        {
            // —— 真的落下去的那些 ——
            [nameof(IFileDialog.Mode)] = MapMode,
            [nameof(IFileDialog.Title)] = MapTitle,
            [nameof(IFileDialog.Filters)] = MapFilters,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,
            // 两个键指向同一个映射：初始位置在两个属性上表达（精确路径 / 抽象位置），
            // 但落到原生对象上只有一个 InitialDirectory —— 谁变化都重算一次同一个值。
            [nameof(IFileDialog.InitialDirectory)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,

            // —— 如实无落地位的那些（登记空映射 = "本桥考虑过这件事"，见各自注释）——
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// 空映射照旧链在全局上游之上，理由与 <see cref="FileDialogMapper"/> 一致。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> 之外的全部配置键 —— Mode 换原生对象之后要重放的就是它们。
    ///
    /// <para>
    /// <b>为什么从映射表里推导而不是手写一份</b>：手写的清单会在"有人往
    /// <see cref="FileDialogMapper"/> 加了一个键"时静默过期，而那正是本清单唯一要跟上的东西
    /// （要重放的就是"本桥写进原生对象的全部配置"）。推导出来的清单不可能漏，
    /// 也就没有"加了键忘了重放"这种只在 Mode 切换时复现的半死状态。
    /// 多出来的四个上游键（背景 / 裁剪 / 光标 / 可聚焦）对本对象是空操作，重放它们没有任何代价。
    /// </para>
    ///
    /// <para><b>顺序</b>：用映射表自己的键序。这里没有互相依赖的键（两个初始位置相关的键读的是同一份虚拟视图状态），所以顺序无意义。</para>
    /// </summary>
    private static readonly string[] KeysReplayedOnModeSwitch = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// 建立平台元素。<see cref="FileDialogPlatform"/> 此时<b>不建原生对话框</b> ——
    /// 它按需创建，于是第一个真正读配置的映射会一次建对模式对应的那个类
    /// （理由见该类型的 <c>Native</c> 注释）。
    /// </summary>
    protected override PlatformView<FileDialogPlatform> CreatePlatformElement()
    {
        var platform = new FileDialogPlatform();
        return new PlatformView<FileDialogPlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：原生对话框对象建好即用，事件的接线在 <see cref="ShowAsync"/> 内部完成。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：原生对象的释放由 <see cref="CreatePlatformElement"/> 交给
    /// <c>PlatformView</c> 的释放动作（基类在断开时会调它），这里再写一遍是重复。
    /// </summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileDialogPlatform> platformView) { }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的对话框。用来挡掉重入（见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// 呈现对话框并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：<c>ShowDialog</c> 必须在 UI 线程上调用，所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接呈现，返回一个已完成的任务。
    /// 这是 WinForms 模态对话框的固有形态 —— <c>ShowDialog</c> <b>阻塞当前线程但持续泵消息</b>，
    /// 所以它并没有"卡死 UI"，只是"UI 线程此刻停留在这一帧上"。
    /// 本框架的其余异步契约（<c>IBackgroundSetter</c> 等）之所以强调"不得阻塞调用线程"，
    /// 是因为那些动作可以在别的线程上做完再回来；<b>模态呈现没有这个选项</b> ——
    /// 消息循环不跑，对话框上的一切（含系统自身的绘制）都不会发生。</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher</c> 封送 ——
    /// 那条路是真的异步（投递后立即返回未完成的任务，由 UI 线程跑完后收官），
    /// 于是"后台线程调 <see cref="ShowAsync"/> 不会把后台线程也钉死"这条成立。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 原因是平台层面的 —— WinForms 的 <c>CommonDialog</c> 复用同一份 <c>OPENFILENAME</c> 结构，
    /// 对它并发调用 <c>ShowDialog</c> 的行为没有定义。
    /// 这个位不能用"用户点击不到"来省：<c>ShowDialog</c> 泵消息，所以定时器 / 异步续体
    /// 完全可能在对话框开着的时候再调进来。
    /// 返回值是 <c>null</c>（"这次呈现起不来"），不是空结果 ——
    /// 后者会被当成"用户取消"，那是个假话。
    /// </para>
    /// </summary>
    public Task<FileDialogResult?> ShowAsync(IVirtualView? owner)
    {
        if (PlatformView?.View is null) return Task.FromResult<FileDialogResult?>(null);

        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;

        // 已在 UI 线程（或应用没接调度器 —— 那种情况下"在哪个线程调"由调用方负责，
        // 契约本来就写着"必须在 UI 线程上调用"）：直接呈现。
        if (dispatcher is null || !dispatcher.IsInvokeRequired)
            return Task.FromResult(Show(owner));

        // 跨线程：封送到 UI 线程，调用方拿到一条未完成的任务 —— 不阻塞它。
        return dispatcher.InvokeAsync(() => Show(owner));
    }

    /// <summary>
    /// 真正弹一次。必须在 UI 线程上跑（两条调用路径都已保证）。
    /// <b>绝不抛</b>：起不来就是 <c>null</c>。
    /// </summary>
    private FileDialogResult? Show(IVirtualView? owner)
    {
        if (_isShowing) return null;

        var platform = PlatformView?.View;
        var native = platform?.Native;
        if (native is null) return null;

        _isShowing = true;
        try
        {
            var host = ResolveHost(owner);

            // 宿主给不出来时退回"无宿主的模态呈现"，而不是失败 ——
            // owner 在契约里是"归属提示"而非必需输入（见 IFileDialogPresenter.ShowAsync）。
            var answer = host is null ? native.ShowDialog() : native.ShowDialog(host);

            // 除 OK 以外的一切（Cancel / Abort / None / 窗口被关闭）都是"用户没选"。
            // 契约把这一档和"平台不支持"分得很开，所以这里不返回 null。
            if (answer != DialogResult.OK) return new FileDialogResult(Array.Empty<PickedFile>());

            return new FileDialogResult(Collect(VirtualView, native));
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。原生对话框起不来
            // （宿主已销毁、会话被锁、没有交互式桌面…）属于"这次呈现没拿到结果"，
            // 不是"平台不支持"—— 两者都落在 null 上，调用方用 IsSupported 区分大类。
            return null;
        }
        finally
        {
            _isShowing = false;
        }
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 Win32 意义上的 owner 窗口。
    ///
    /// <para>
    /// <b>为什么多一步 <c>FindForm()</c></b>：shell 的 owner 必须是<b>顶层窗口</b>。
    /// 调用方传进来的可能是窗口里的某个视图（其原生对象是子控件），直接把它当 owner
    /// 会让模态归属挂在一个子窗口上 —— 表现为对话框不跟随宿主窗口、宿主也不会被正确禁用。
    /// <c>FindForm()</c> 对本身就是 Form 的宿主返回它自己，所以这一条对两种情况都成立。
    /// </para>
    ///
    /// <para>宿主给不出时返回 <c>null</c>，由调用方退回无宿主模态。</para>
    /// </summary>
    private static IWin32Window? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is Control control) return control.FindForm() ?? control;
        if (platformView is IWin32Window window) return window;
        return null;
    }

    // ======================= 取结果 =======================

    /// <summary>
    /// 从原生对象上把选中的项取出来。三种模式读的是三个不同的成员（这是平台事实）：
    /// <c>OpenFileDialog.FileNames</c> / <c>SaveFileDialog.FileName</c> /
    /// <c>FolderBrowserDialog.SelectedPaths</c>（多选）与 <c>SelectedPath</c>（单选）。
    /// </summary>
    private static List<PickedFile> Collect(IFileDialog dialog, CommonDialog native)
    {
        var files = new List<PickedFile>();

        switch (native)
        {
            case WinFormsOpenFileDialog open:
                foreach (var path in open.FileNames) Add(files, path);
                // 用户点了 OK、却一条都没取到 —— 退回单值那一份，而不是交出一个空结果。
                // 空结果在契约里<b>唯一</b>对应"用户取消"，把"选中了"报成"取消"是最坏的误报。
                if (files.Count == 0) Add(files, open.FileName);
                break;

            case WinFormsSaveFileDialog save:
                // 保存目标可以**尚不存在**（这正是新建文件的情形）——
                // 路径照给，OpenReadAsync 那时如实返回 null（见那里的契约）。
                Add(files, save.FileName, canSave: true);
                break;

            case WinFormsFolderBrowserDialog folder:
                // 多选读 SelectedPaths；单选读 SelectedPath。
                // 单选时刻意不读 SelectedPaths：它的契约是"Multiselect 为 true 时给出全部选中项"，
                // 单选下有没有值不在契约里，靠它就是把单选路径押在一个未承诺的行为上。
                if (folder.Multiselect)
                {
                    foreach (var path in folder.SelectedPaths) Add(files, path);
                    if (files.Count == 0) Add(files, folder.SelectedPath);
                }
                else
                {
                    Add(files, folder.SelectedPath);
                }
                break;
        }

        return files;
    }

    /// <summary>把一条路径收成 <see cref="PickedFile"/>（空路径直接丢，它不构成"选中了一项"）。</summary>
    private static void Add(List<PickedFile> files, string? path, bool canSave = false)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        // ContentType 恒为 null：WinForms 的 shell 对话框只回路径，**没有内容类型可给**。
        // 这里刻意不按扩展名去猜 —— 那需要一份"扩展名 → MIME"的镜像表，而它必然过期
        // （同一段理由见 PickedFile.ContentType 与 FileTypeFilter.FromExtensions）。
        // 这是"如实无落地位"，不是漏实现。
        files.Add(new PickedFile(path, GetName(path), ReadSize(path), null, () => OpenRead(path),
            canSave ? (source, token) => PickedFileStorage.SavePathAsync(path, source, token) : null,
            PickedFileStorage.CreateAccess(path, Directory.Exists(path), canSave)));
    }

    /// <summary>
    /// 取 <see cref="PickedFile.Size"/>。
    ///
    /// <para>
    /// 走 <c>FileInfo</c>（只读元数据）而不是把文件真的打开一遍取 <c>Length</c>。
    /// <c>FileInfo.Exists</c> 对<b>目录</b>返回 <c>false</c>（这是 .NET 的定义），
    /// 于是"选文件夹"与"Save 到还不存在的新文件"两条路都自然落在 <c>null</c> 上 ——
    /// 正好与 <see cref="PickedFile.Size"/> 的契约一致，不需要额外的分支。
    /// </para>
    /// </summary>
    private static long? ReadSize(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : null;
        }
        catch (Exception)
        {
            // 无权限 / 路径非法等 —— 契约里这个值可空，如实给 null。
            return null;
        }
    }

    /// <summary>文件名（不含目录）。</summary>
    private static string GetName(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);

        // 盘根（"C:\"）与 UNC 根这类路径拿不到末段。退回整条路径 ——
        // PickedFile.Name 的契约是"八平台都能给文件名"，交一个空串在契约下没有意义。
        return name.Length == 0 ? path : name;
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 WinForms 实现：就是<b>打开那个路径</b>。
    ///
    /// <para>
    /// <b>每次调用开一条新流</b>（契约要求可重复调用），文件不存在（Save 模式下的新建目标）
    /// 或读不了时返回 <c>null</c> —— 契约是"绝不抛"，所以这里把异常收在内部。
    /// <c>FileShare.Read</c> 是只读共享：别的读者能同时看，写者会被挡住
    /// （与 <c>File.OpenRead</c> 同一口径）。
    /// </para>
    /// </summary>
    private static Task<Stream?> OpenRead(string path)
    {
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

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> → <b>换原生对象</b>。
    ///
    /// <para>
    /// 三种模式在 WinForms 上是三个类（这是本平台与其余七桥最大的不同），所以 Mode 变化
    /// 既不是"写一个属性"，也不是"可以忽略的变化"：它是换对象。换完之后
    /// <b>必须把其余配置重放一遍</b> —— 属性映射只在属性<b>变化</b>时跑，
    /// 而 Mode 变化本身不会让任何别的属性再变一次，旧对象上写过的值也就不会自己搬过去。
    /// 漏了这一步的症状很隐蔽：<c>{ Title = "x", Mode = Save }</c> 在保存对话框上没有标题，
    /// 而 <c>{ Mode = Save, Title = "x" }</c> 有 —— 完全取决于对象初始化器的书写顺序。
    /// </para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;
        if (h.PlatformView?.View is not { } platform) return;

        if (!platform.AlignTo(dialog.Mode)) return;

        foreach (var key in KeysReplayedOnModeSwitch) h.UpdateValue(key);
    }

    /// <summary>
    /// <see cref="IFileDialog.Title"/> → <c>Title</c>（打开 / 保存）或
    /// <c>Description</c> + <c>UseDescriptionForTitle</c>（选文件夹）。
    ///
    /// <para>
    /// <b>选文件夹这一支为什么要绕一下</b>：<c>FolderBrowserDialog</c> <b>没有 <c>Title</c> 属性</b>
    /// （探针实测：它的成员里只有 <c>Description</c> / <c>UseDescriptionForTitle</c>）。
    /// <c>UseDescriptionForTitle = true</c> 时 <c>Description</c> 就是对话框标题 ——
    /// 这是 Vista 形态下把标题设进文件夹对话框的唯一通路。
    /// 代价如实写下来：那条"描述文字"的区域会被标题占用（两者是同一份文本）。
    /// </para>
    ///
    /// <para>
    /// <b>为 <c>null</c> 时两个成员都不写</b>：把空的 <c>Description</c> 配上
    /// <c>UseDescriptionForTitle = true</c> 会得到一个<b>空白标题</b>，比平台默认标题更糟。
    /// "不干预"就该是彻底的沉默 —— 与全框架对可降级项的态度一致。
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is not { } native) return;

        var title = dialog.Title;

        switch (native)
        {
            case WinFormsFileDialog fileDialog:
                // FileDialog.Title 的默认值就是空串：写 "" 等价于"用平台默认标题"。
                fileDialog.Title = title ?? string.Empty;
                break;

            case WinFormsFolderBrowserDialog folder:
                if (string.IsNullOrEmpty(title))
                {
                    folder.Description = string.Empty;
                    folder.UseDescriptionForTitle = false;
                }
                else
                {
                    folder.Description = title;
                    folder.UseDescriptionForTitle = true;
                }
                break;
        }
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → WinForms 的 <c>Filter</c> 串
    /// （形如 <c>"图片|*.png;*.jpg|所有文件|*.*"</c>）。
    ///
    /// <para>
    /// <b>只对打开 / 保存两种模式有效</b>：<c>FolderBrowserDialog</c> 不是 <c>FileDialog</c>、
    /// 没有 <c>Filter</c>，而且"选文件夹"本来就没有文件类型这个概念。这里靠类型判断
    /// （<c>is WinFormsFileDialog</c>）自然分流，不需要再读一次 Mode。
    /// </para>
    ///
    /// <para>
    /// <b>不碰 <c>FilterIndex</c></b>：契约里没有"默认选中哪一条过滤器"这个概念，
    /// 而平台默认（第 1 条）就是唯一说得通的答案。凭空挑一条反而是发明语义。
    /// </para>
    ///
    /// <para>拼装规则（含"表达不了就丢弃"）写在 <see cref="BuildFilterText"/> 上。</para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is not WinFormsFileDialog native) return;

        var (text, multiDotted) = BuildFilterText(dialog.Filters);
        native.Filter = text;

        // 多后缀（"*.tar.gz"）要显式打开：默认关着时 WinForms 只按最后一个后缀理解过滤串，
        // 于是"*.tar.gz"退化成"*.gz"。只在真的出现多后缀时才碰它 —— 其余情况
        // 保持平台默认，不去改一件与本次配置无关的事。
        native.SupportMultiDottedExtensions = multiDotted;
    }

    /// <summary>
    /// 把过滤器集合拼成 WinForms 的 <c>Filter</c> 串，并报告是否需要多后缀支持。
    ///
    /// <para>
    /// <b>三条规则</b>：
    /// </para>
    /// <list type="number">
    /// <item><b>集合为空 → 空串</b>。WinForms 对空 <c>Filter</c> 的行为就是"显示所有文件"，
    /// 与契约的"不过滤"一致。<b>刻意不拼 <c>"|*.*"</c> 这类畸形串</b> ——
    /// 那会让过滤掉一切，比不过滤更糟。</item>
    /// <item><b>扩展名切面为空</b>：三面皆空 = 不过滤，落成 <c>"名称|*.*"</c>（契约的
    /// "等价于 <c>*</c>"）；只有 MIME / UTI 没有扩展名 = <b>本平台表达不了</b>，
    /// 整条丢弃。丢弃是如实降级：WinForms 的过滤语法只认扩展名，
    /// 我们没有别的办法把"只要 <c>image/png</c>"说出口。</item>
    /// <item><b>显示名为空</b>：WinForms 的过滤条目必须有标签（语法就是"标签|模式"，
    /// 没有"不带标签"的写法），空标签会在下拉里显示成一行空白。
    /// 这时用<b>模式串本身</b>当标签（<c>*.png;*.jpg</c>）—— 它如实描述了这一条过滤什么，
    /// 比一行空白有用，也没有改变任何过滤语义（同 TrayIconHandler 截断超长 ToolTip 的姿态：
    /// 桥为平台的表达限制做适配，而不是把限制原样透传给用户）。</item>
    /// </list>
    /// </summary>
    private static (string Text, bool MultiDotted) BuildFilterText(FileTypeFilterCollection filters)
    {
        if (filters.Count == 0) return (string.Empty, false);

        var parts = new List<string>();
        var multiDotted = false;

        foreach (var filter in filters)
        {
            if (filter is null) continue;

            var patterns = BuildPatterns(filter, out var dotted);
            if (patterns is null) continue;

            multiDotted |= dotted;
            parts.Add(GetLabel(filter, patterns));
            parts.Add(patterns);
        }

        return (string.Join("|", parts), multiDotted);
    }

    /// <summary>
    /// 一条过滤器的扩展名切面 → 分号分隔的 WinForms 模式串；返回 <c>null</c> 表示本条表达不了。
    /// </summary>
    private static string? BuildPatterns(FileTypeFilter filter, out bool multiDotted)
    {
        multiDotted = false;

        if (filter.Extensions.Count == 0)
            return filter.IsUnrestricted ? "*.*" : null;

        var patterns = new List<string>();

        foreach (var extension in filter.Extensions)
        {
            var normalized = NormalizeExtension(extension);
            if (normalized.Length == 0) continue;

            // 多后缀的判据：第一个点之后还有没有点（".tar.gz" 有，".png" 没有）。
            if (normalized.IndexOf('.', 1) >= 0) multiDotted = true;

            var pattern = "*" + normalized;
            if (!patterns.Contains(pattern)) patterns.Add(pattern);
        }

        // 切面里全是空白项：与"切面为空"同一条出路 —— 三面皆空则不过滤，否则丢弃。
        if (patterns.Count == 0) return filter.IsUnrestricted ? "*.*" : null;

        return string.Join(";", patterns);
    }

    /// <summary>
    /// 归一化一个扩展名：去掉首尾空白，补上<b>前导点</b>。
    ///
    /// <para>
    /// <b>为什么这里要归一化，而 Core 的切面刻意不归一化</b>：前导点是 <b>WinForms 过滤语法的一部分</b>
    /// （模式必须是 <c>*.png</c>），由拼接方负责补 —— 不补就会得到一个匹配不到任何文件的
    /// <c>*png</c>，表现为"过滤器一选就空了"，而不是报错。
    /// 归一化口径与 Core 的 <c>FileTypeFilter.FromExtensions</c> 完全一致
    /// （"<c>.png</c> 与 <c>png</c> 都接受"），所以这不是另一套规则，是同一条规则被落实在唯一
    /// 需要它的地方。切面本身仍然"你写什么就是什么"（Core 的立场没变）。
    /// </para>
    /// </summary>
    private static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension)) return string.Empty;

        var trimmed = extension.Trim();
        return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed;
    }

    /// <summary>过滤条目的显示名（空则用模式串，理由见 <see cref="BuildFilterText"/>）。</summary>
    private static string GetLabel(FileTypeFilter filter, string patterns)
        => string.IsNullOrWhiteSpace(filter.Name) ? patterns : filter.Name;

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> → <c>Multiselect</c>（打开 / 选文件夹）。
    ///
    /// <para>
    /// <b>保存模式没有这个属性，如实忽略</b>（契约也写着"Save 下无意义"）：
    /// 保存永远是单个目标，<c>SaveFileDialog</c> 上根本没有 <c>Multiselect</c>。
    /// 这个分流同样靠类型判断，不读 Mode。
    /// </para>
    ///
    /// <para>
    /// <c>FolderBrowserDialog</c> 的多选需要 Vista 形态（<c>AutoUpgradeEnabled</c>，
    /// 平台默认就是打开的），所以本桥不额外去设它 —— 默认形态下多选可用。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        switch (handler.PlatformView?.View?.Native)
        {
            case WinFormsOpenFileDialog open:
                open.Multiselect = dialog.AllowMultiple;
                break;

            case WinFormsFolderBrowserDialog folder:
                folder.Multiselect = dialog.AllowMultiple;
                break;
        }
    }

    /// <summary>
    /// 初始位置：<see cref="IFileDialog.InitialDirectory"/> 与
    /// <see cref="IFileDialog.SuggestedStartLocation"/> 落到同一个原生 <c>InitialDirectory</c>。
    ///
    /// <para>
    /// <b>优先路径</b>（契约里定的："路径更具体，优先它"）：给了文件系统路径就用它；
    /// 没给才把抽象位置解析成路径。
    /// </para>
    ///
    /// <para>
    /// <b>抽象位置为什么是"解析成路径"而不是别的</b>：WinForms 的对话框吃的就是路径
    /// （<c>InitialDirectory</c>），没有"位置枚举"这种输入。而把抽象位置解析成路径在 WinForms 上
    /// 是<b>免费的</b> —— 它跑在 Windows 上，<c>Environment.GetFolderPath</c> 就是答案本身。
    /// （WinUI 那份"给不了任意路径、只能退到抽象位置"的困境在这里不存在，方向正好相反。）
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>刻意不用 <c>FolderBrowserDialog.RootFolder</c></b>：它名字像是"起点"，实际是
    /// <b>限制</b> —— 设了之后用户<b>不能</b>向上浏览出那棵子树。契约给的是"建议起点"，
    /// 用 RootFolder 去实现它会把一个建议悄悄升级成一道围墙。
    /// </para>
    /// </summary>
    private static void MapStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        var path = ResolveStartDirectory(dialog) ?? string.Empty;

        switch (handler.PlatformView?.View?.Native)
        {
            case WinFormsFileDialog fileDialog:
                fileDialog.InitialDirectory = path;
                break;

            case WinFormsFolderBrowserDialog folder:
                folder.InitialDirectory = path;
                break;
        }
    }

    /// <summary>
    /// 算出要写进原生 <c>InitialDirectory</c> 的路径；<c>null</c> 表示"不干预"。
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
    /// <b>Downloads 为什么要手算</b>：<c>Environment.SpecialFolder</c> <b>没有 Downloads 这一档</b>
    /// （枚举里就是找不到）。它在磁盘上的真实名字恒为 <c>Downloads</c>（显示名才随系统语言变），
    /// 所以"用户配置目录下的 Downloads"就是正确答案 —— 且只在它<b>确实存在</b>时才采纳，
    /// 否则交出一个不存在的路径等于什么都没说。
    /// </para>
    ///
    /// <para>
    /// <c>Computer</c>（本机 / 卷入口）在现代 Windows 上 <c>GetFolderPath</c> 给的是空串 ——
    /// 那一档在 WinForms 的"打开 / 保存"里本来就<b>没有对应物</b>（只有文件夹对话框的
    /// <c>RootFolder</c> 能表达"从计算机开始"，而那是限制而非建议，理由见
    /// <see cref="MapStartLocation"/>）。所以它<b>如实降级为"不干预"</b>，绝不抛。
    /// </para>
    /// </summary>
    private static string? ResolveLocation(FilePickerLocation location)
    {
        if (location == FilePickerLocation.Downloads)
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(profile)) return null;

            var downloads = Path.Combine(profile, "Downloads");
            return Directory.Exists(downloads) ? downloads : null;
        }

        var folder = Environment.GetFolderPath(location switch
        {
            // DesktopDirectory 而不是 Desktop：后者是虚拟桌面（"所有用户的桌面"那个合成视图），
            // 文件对话框要的是磁盘上那个真正的桌面目录。
            FilePickerLocation.Desktop => Environment.SpecialFolder.DesktopDirectory,
            FilePickerLocation.Documents => Environment.SpecialFolder.MyDocuments,
            FilePickerLocation.Pictures => Environment.SpecialFolder.MyPictures,
            FilePickerLocation.Music => Environment.SpecialFolder.MyMusic,
            FilePickerLocation.Videos => Environment.SpecialFolder.MyVideos,
            FilePickerLocation.Computer => Environment.SpecialFolder.MyComputer,
            _ => Environment.SpecialFolder.MyComputer,
        });

        return string.IsNullOrEmpty(folder) ? null : folder;
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>SaveFileDialog.FileName</c>。
    ///
    /// <para>
    /// <b>只在保存模式生效</b>（契约如此）：打开 / 选文件夹时用户选的是<b>已存在</b>的项，
    /// 没有"建议一个新名字"这回事。所以这里同样靠类型判断分流。
    /// </para>
    ///
    /// <para>
    /// 给的可以是<b>不存在的路径</b>（保存就是新建）—— 原生对话框把它的目录当起点、
    /// 文件名当待填内容，这正是想要的行为。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is not WinFormsSaveFileDialog native) return;

        native.FileName = dialog.SuggestedFileName ?? string.Empty;
    }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>WinForms 上如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"，而是查清了：WinForms 的 <c>FileDialog</c> 没有暴露 shell 的
    /// <c>IFileDialog::SetViewMode</c>（那个 <c>FOLDERVIEWMODE</c> 才是列表 / 缩略图的开关）。
    /// 它有的几个兄弟都不是这件事 —— <c>OpenFileDialog.ShowPreview</c> 是<b>预览窗格</b>，
    /// <c>ShowPinnedPlaces</c> / <c>ShowHiddenFiles</c> 是"显示哪些东西"而不是"怎么显示"。
    /// 走 P/Invoke 自己造 Vista 对话框能拿到它，但那等于放弃 WinForms 的对话框实现
    /// （连带丢掉 <c>FileOk</c>、<c>RestoreDirectory</c> 等一整套既有行为），代价与收益不成比例。
    /// </para>
    ///
    /// <para>
    /// 保留这个空映射是<b>有意的</b>：它让"本桥考虑过这个键"在代码里可查 ——
    /// 遇到"设了没效果"时，先看这里有没有映射，比去猜"是不是漏了"高效得多。
    /// 契约对此的态度也是明确的：视图模式是纯外观偏好，不支持的平台静默忽略。
    /// </para>
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/>：<b>WinForms 上如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 同上，理由也是查清的：<c>FileDialog</c> 上没有按钮文案属性
    /// （Vista 对话框的 <c>IFileDialog::SetOkButtonLabel</c> 没被 WinForms 暴露），
    /// 而 <c>FolderBrowserDialog</c> 里唯一能改的那处文字是标题（见 <see cref="MapTitle"/>），
    /// 把"按钮文案"画到"标题"上是两个语义的混用 —— 与设计文档里"WinUI 忽略 Title、
    /// 刻意不兜底成按钮文案"是同一处取舍，方向反过来而已。
    /// </para>
    ///
    /// <para>保留空映射的理由同 <see cref="MapViewMode"/>。</para>
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog) { }
}
