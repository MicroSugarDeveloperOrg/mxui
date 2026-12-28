using System.IO;
using MicroSugar.Mxui.GTK.Native.Gtk;

// GTK3 侧的原生类型一律走别名。
//
// 本文件所在命名空间 MicroSugar.Mxui.GTK 位于 MicroSugar.Mxui <b>之内</b>，
// 外层命名空间的类型会优先匹配到裸名。眼下 Core 里没有 Window / FileChooser /
// FileFilter 这类名字（它们住在 Core 与 Core/Controls，而 Bridge 只引用 Core），
// 但写别名能让"将来有人给本工程加上 Controls 引用"时不会得到一片 CS0104 ——
// 与 WinForms 桥对 System.Windows.Forms.* 的处理同一个理由。
using GtkFileChooserNative = MicroSugar.Mxui.GTK.Native.Gtk.FileChooserNative;
using GtkFileFilter = MicroSugar.Mxui.GTK.Native.Gtk.FileFilter;
using GtkWindow = MicroSugar.Mxui.GTK.Native.Gtk.Window;
using IFileDialogHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IFileDialog, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.FileChooserNativePlatform>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="IFileDialog"/> 的 GTK3 实现：<b>打开文件 / 选择文件夹 / 保存文件</b>，
/// 由 <see cref="IFileDialog.Mode"/> 选择 —— 形态落在 <c>Gtk.FileChooserNative</c> 的
/// <c>FileChooserAction</c> 上。
///
/// <para>
/// <b>它是主桥的一部分，不是子桥</b>：<c>Gtk.FileChooserNative</c>
/// 就在主桥依赖的 <c>Mxui.GTK.Native</c> 里，没有额外的包要拖进来。
/// </para>
///
/// <para>
/// <b>为什么用 <c>FileChooserNative</c> 而不是 <c>FileChooserDialog</c></b>：
/// 后者<b>自身就是 <c>Gtk.Window</c></b>（<c>[实测]</c> 基类链
/// <c>FileChooserDialog : Dialog : Window : Bin : Container : Widget</c>），
/// 那是 GTK 自绘的控件树、不是系统原生外观；而 <c>FileChooserNative</c> 是
/// <c>NativeDialog</c>（<b>不是</b> <c>Widget</c>），由平台后端提供真正的系统对话框。
/// 那正是契约想要的"系统文件对话框"。
/// </para>
///
/// <para>
/// <b>平台元素是 <see cref="FileChooserNativePlatform"/></b>（持有物），
/// 而不是 <c>PlatformView&lt;Gtk.FileChooserNative&gt;</c> —— 原因<b>不是</b>
/// "四形态是四个类"（GTK3 一个类就装得下），而是 <c>accept_label</c> 与 <c>parent</c>
/// 只能在构造函数里给。完整论证写在该类型的注释上。
/// </para>
///
/// <para>
/// <b>配置键的处理分三档</b>（本桥最需要看清单的地方）：
/// </para>
/// <list type="table">
/// <item><term>真的落下去</term>
/// <description><c>Title</c> / <c>Filters</c>（<b>仅非 <c>SelectFolder</c></b>，见"如无落地位"一档）/
/// <c>InitialDirectory</c> /
/// <c>SuggestedStartLocation</c>（以上两者都落到 <c>SetCurrentFolder</c>）/
/// <c>SuggestedFileName</c>（仅 <c>Save</c> → <c>CurrentName</c>）/
/// <c>AllowMultiple</c>（→ <c>SelectMultiple</c>，仅打开与选文件夹）/
/// <c>CommitButtonText</c>（→ 构造期的 <c>accept_label</c>）</description></item>
/// <item><term>通过"对齐构造期输入"落地</term>
/// <description><c>Mode</c> → <c>FileChooserAction</c>，
/// 与 <c>CommitButtonText</c>、宿主一起构成 <see cref="Realign"/> 的三个输入</description></item>
/// <item><term>如实无落地位</term>
/// <description><c>ViewMode</c> —— <c>Gtk.FileChooser</c> 的属性/方法表里<b>没有任何视图模式项</b>
///（<c>[实测]</c> 见探针 dump 第 2/3 节），用空映射登记，见 <see cref="MapViewMode"/>；
/// 另有<b>按模式分流</b>的两处：<c>Filters</c> 在 <c>SelectFolder</c> 形态下（见 <see cref="MapFilters"/>）、
/// <c>AllowMultiple</c> 在 <c>Save</c> 形态下（见 <see cref="MapAllowMultiple"/>）</description></item>
/// </list>
///
/// <para>
/// <b>结果一侧</b>：<see cref="PickedFile"/> 的 <c>Size</c> 与 <c>ContentType</c> <b>都真的落地</b> ——
/// 收口时向 GIO 查一次 <c>standard::type,standard::size,standard::content-type</c>
///（<c>[实测]</c>：1234 字节的 <c>.png</c> 给出 <c>Size=1234</c>、<c>ContentType="image/png"</c>）。
/// ⚠️ <c>standard::content-type</c> <b>必须写进属性表</b>：不请求就去读，GLib 会往
/// <b>stderr</b> 刷两行 <c>GLib-GIO-CRITICAL</c>（它不抛异常、只脏日志，
/// 正好会破坏本桥"stderr 必须为空"的验收口径）。
/// 目录、"取不到"、以及 Save 模式那个<b>尚不存在</b>的目标一律如实给 <c>null</c> ——
/// 见 <see cref="ReadMetadata"/> 与 <see cref="Native.FileMetadata.Read"/>。
/// </para>
///
/// <para>
/// <b>呈现方式</b>：<c>Gtk.NativeDialog.Run()</c> 是<b>同步阻塞</b>的 ——
/// 它跑一个内层主循环直到对话框给出 response，返回 <c>int</c>。
/// ★ <b>注意区分平台的响应方式</b>：文档曾写"GTK3 走 <c>OnResponse</c> 事件、
/// 所以需要 <c>TaskCompletionSource</c>"。前半句在 GTK 的 <b>C API</b> 上成立
///（<c>GtkNativeDialog</c> 确实有一个 <c>response</c> 信号），但
/// <b>旧版 GtkSharp 3.24.24.95 没有绑定那个信号</b> ——
/// <c>[实测]</c> <c>Gtk.NativeDialog</c> 的事件表是空的，它<b>只</b>暴露
/// <c>Run()</c>/<c>Show()</c>/<c>Hide()</c>/<c>Destroy()</c> 与
/// <c>Modal</c>/<c>Title</c>/<c>Visible</c> 三个属性。
/// 所以本桥用 <c>Run()</c>，<b>不需要</b> <c>TaskCompletionSource</c>
///（理由见 <see cref="ShowAsync"/>）。
/// </para>
///
/// <para>
/// <b>平台差异</b>：<b>GTK3 在 Windows 上同样不自绘选择器</b> —— 它把对话框交给 Win32 的
/// shell 文件对话框（<c>[实测]</c>：对话框在场时进程里是个 <c>#32770</c>，
/// 子窗口是 <c>SHELLDLL_DefView</c> / <c>DirectUIHWND</c> / <c>NamespaceTreeControl</c> /
/// <c>ComboBoxEx32</c> 那一套，而<b>没有任何 GTK 自绘的选择器窗口</b>）
/// —— 与 GTK4 桥那处的结论同一个机制。Linux 桌面才是本桥真正的主场。
/// 这条差异与"能不能验收"无关：呈现、取消、以及按钮文案/建议文件名/起始目录
/// 都已在本机脚本驱动下真机观察到。
/// </para>
/// </summary>
public sealed class FileDialogHandler : ViewHandler<IFileDialog, PlatformView<FileChooserNativePlatform>>, IFileDialogHandler, IFileDialogPresenter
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
            // 但落到原生对象上只有一处 SetCurrentFolder —— 谁变化都重算一次同一个值。
            [nameof(IFileDialog.InitialDirectory)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedStartLocation)] = MapStartLocation,
            [nameof(IFileDialog.SuggestedFileName)] = MapSuggestedFileName,
            [nameof(IFileDialog.AllowMultiple)] = MapAllowMultiple,

            // —— 落在"构造期输入"上的那两个 ——
            [nameof(IFileDialog.Mode)] = MapMode,
            [nameof(IFileDialog.CommitButtonText)] = MapCommitButtonText,

            // —— 如实无落地位的那个 ——
            [nameof(IFileDialog.ViewMode)] = MapViewMode,
        };

    /// <summary>
    /// 本桥没有命令（弹出/取消都不是"请平台做一件事"，而是 <see cref="ShowAsync"/> 那次调用本身）。
    /// 空映射照旧链在全局上游之上，理由与 <see cref="FileDialogMapper"/> 一致。
    /// </summary>
    public static readonly ICommandMapper<IFileDialog, IFileDialogHandler> FileDialogCommandMapper =
        new CommandMapper<IFileDialog, IFileDialogHandler>(ViewHandler.ViewCommandMapper);

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> 之外的全部配置键 —— "换了原生对象"之后要重放的就是它们。
    ///
    /// <para>
    /// <b>为什么从映射表里推导而不是手写一份</b>：手写的清单会在"有人往
    /// <see cref="FileDialogMapper"/> 加了一个键"时静默过期，而那正是本清单唯一要跟上的东西。
    /// 多出来的两个上游键（背景 / 裁剪）对本对象是空操作，重放它们没有代价。
    /// </para>
    /// </summary>
    private static readonly string[] KeysReplayedAfterRebuild = FileDialogMapper
        .GetKeys()
        .Where(key => !string.Equals(key, nameof(IFileDialog.Mode), StringComparison.Ordinal))
        .ToArray();

    /// <summary>
    /// 最近一次解析出来的宿主窗口。
    ///
    /// <para>
    /// <b>为什么要记住它</b>：宿主是<b>构造期输入</b>（见 <see cref="FileChooserNativePlatform"/>），
    /// 而配置映射跑在呈现之前、那时还没有宿主。所以映射侧的"对齐"只能沿用上一次的宿主；
    /// 记住它才不会出现"每次映射都因为宿主不同而白换一次对象"的抖动。
    /// </para>
    /// </summary>
    private Native.Gtk.Window? _host;

    /// <summary>
    /// 建立平台元素。<see cref="FileChooserNativePlatform"/> 此时<b>不建原生对话框</b> ——
    /// 它按需创建，于是第一个真正读配置的映射会一次建对形态（理由见该类型的注释）。
    /// </summary>
    protected override PlatformView<FileChooserNativePlatform> CreatePlatformElement()
    {
        var platform = new FileChooserNativePlatform();
        return new PlatformView<FileChooserNativePlatform>(platform, 0, platform.Dispose);
    }

    /// <summary>没有"接上"这一步：原生对话框对象建好即用，呈现的接线在 <see cref="ShowAsync"/> 内部完成。</summary>
    protected override void ConnectHandler(IFileDialog virtualView, PlatformView<FileChooserNativePlatform> platformView) { }

    /// <summary>
    /// 没有额外收尾：原生对象的释放由 <see cref="CreatePlatformElement"/> 交给
    /// <c>PlatformView</c> 的释放动作（基类在断开时会调它）。
    /// </summary>
    protected override void DisconnectHandler(IFileDialog virtualView, PlatformView<FileChooserNativePlatform> platformView)
    {
        _host?.Dispose();
        _host = null;
    }

    // ======================= 呈现 =======================

    /// <summary>同一实例上正在呈现的对话框。用来挡掉重入（见 <see cref="ShowAsync"/>）。</summary>
    private bool _isShowing;

    /// <summary>
    /// <c>Run()</c> 的内层主循环是否正在跑 —— 也就是"手上这个原生对象此刻正显示在屏幕上"。
    ///
    /// <para>
    /// <b>为什么不能拿 <see cref="_isShowing"/> 当这个判据</b>：它在 <see cref="Show"/> 里
    /// <b>早于</b>那次呈现自己必需的 <see cref="Realign"/> 就置成 <c>true</c> 了，
    /// 于是"正在呈现就别动原生对象"这条守卫会把那次<b>必需</b>的对齐也一起挡掉 ——
    /// 对话框就会带着上一轮的 Mode / 宿主弹出来（正是本文件反复在防的那个顺序坑）。
    /// 两个标记的区间不同：<see cref="_isShowing"/> 覆盖整个 <see cref="Show"/>，
    /// 本标记只覆盖 <c>Run()</c> 这一段 —— 而<b>危险恰恰只在后者的区间里</b>。
    /// </para>
    /// </summary>
    private bool _isModalLoopRunning;

    /// <summary>
    /// 呈现对话框并等用户操作，返回结果。三条出路的语义写在
    /// <see cref="IFileDialogPresenter.ShowAsync"/> 上，这里只说本平台的落地方式。
    ///
    /// <para>
    /// <b>线程</b>：<c>Run()</c> 必须在主循环线程（= 创建 <c>Gtk.Application</c> 的那个线程）上调用，
    /// 所以
    /// <list type="bullet">
    /// <item><b>调用方已在 UI 线程 / 没接调度器</b>：直接呈现，返回一个已完成的任务。
    /// 这是 GTK3 模态对话框的固有形态 —— <c>Run()</c> <b>阻塞当前线程但跑内层主循环</b>，
    /// 所以它并没有"卡死 UI"，只是"UI 线程此刻停留在这一帧上"。
    /// 本框架的其余异步契约之所以强调"不得阻塞调用线程"，是因为那些动作可以在别的线程上做完再回来；
    /// <b>模态呈现没有这个选项</b> —— 内层主循环不跑，对话框上的一切（含系统自身的绘制）都不会发生。
    /// （WinForms 桥的 <c>ShowDialog</c> 是同一种形态、同一段论证。）</item>
    /// <item><b>调用方不在 UI 线程</b>：走 <c>IMxuiDispatcher</c> 封送 ——
    /// 那条路是真的异步（投递后立即返回未完成的任务，由 UI 线程跑完后收官），
    /// 于是"后台线程调 <see cref="ShowAsync"/> 不会把后台线程也钉死"这条成立。
    /// 这一条在本平台比在 WinForms 上<b>更要紧</b>：GTK 不是线程安全的，
    /// 从别的线程碰 <c>Run()</c> 不是"行为未定义"，是<b>会坏</b>。</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>同一实例不允许并发呈现</b>：正在呈现时再次调用<b>返回 <c>null</c></b>。
    /// 原因是平台层面的 —— <c>Run()</c> 跑内层主循环，所以定时器 / 其它窗口的事件 /
    /// 异步续体完全可能在对话框开着的时候再调进来，而"对同一个 <c>NativeDialog</c> 嵌套 <c>Run()</c>"
    /// 没有定义。返回值是 <c>null</c>（"这次呈现起不来"），不是空结果 ——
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
        if (platform is null) return null;

        _isShowing = true;
        try
        {
            // 宿主给不出来时退回"无宿主的模态呈现"，而不是失败 ——
            // owner 在契约里是"归属提示"而非必需输入（见 IFileDialogPresenter.ShowAsync）。
            var parent = ResolveHost(owner)?.Handle ?? IntPtr.Zero;
            if (parent != (_host?.Handle ?? IntPtr.Zero))
            {
                var previous = _host;
                _host = parent == IntPtr.Zero ? null : new Native.Gtk.Window(parent);
                previous?.Dispose();
            }

            // ★ 宿主只有在<b>这里</b>才知道，而它是构造函数参数 ——
            //   所以呈现前必须再对齐一次（这次多半会换对象，于是把全部配置键重放一遍）。
            Realign();

            var native = platform.Native;
            if (native is null) return null;

            // ★ 从这里到 Run() 返回，这个原生对象正被内层主循环持有（= 显示在屏幕上）。
            //   期间事件循环照跑（这正是模态对话框的形态），定时器 / 其它窗口的事件 /
            //   异步续体都可能写 Mode 或 CommitButtonText —— 那条路必须让路，
            //   见 Realign 开头那道守卫。
            _isModalLoopRunning = true;

            var response = native.Run();

            // 除 Accept 以外的一切（Cancel / 关窗 / 其它响应码）都是"用户没选"。
            // 契约把这一档和"平台不支持"分得很开，所以这里不返回 null。
            // 判据取自 GTK 自己的 Win32 后端实现（[文档] gtkfilechoosernativewin32.c）：
            // response 先置 CANCEL，只有在 IFileDialog_Show 成功且确实取到一个有效 shell item 时
            // 才被 data_add_shell_item 改写成 ACCEPT ——
            // 也就是说 ACCEPT 天然蕴含"至少有一项"，与契约的三分法严丝合缝。
            if (response != (int)ResponseType.Accept)
                return new FileDialogResult(Array.Empty<PickedFile>());

            return new FileDialogResult(Collect(VirtualView, native));
        }
        catch (Exception)
        {
            // 契约接口绝不抛、返回的 Task 也不得以异常收场。对话框起不来
            // （没有交互式桌面、后端不可用…）属于"这次呈现没拿到结果"，
            // 不是"平台不支持" —— 两者都落在 null 上，调用方用 IsSupported 区分大类。
            return null;
        }
        finally
        {
            // 两个标记一起收：Run() 抛异常时也必须把"模态循环在跑"清掉 ——
            // 否则本实例从此再也 Realign 不了，下一次呈现会带着过期的 Mode / 宿主弹出来
            //（把一个"这次呈现失败"放大成"这个对话框对象以后都不对"）。
            _isModalLoopRunning = false;
            _isShowing = false;
        }
    }

    /// <summary>
    /// 把契约里的宿主（<b>一个代表平台宿主的虚拟视图</b>）解析成 GTK 意义上的父窗口。
    ///
    /// <para>
    /// <b>为什么可能是"走上去找根"</b>：调用方传进来的可能是窗口里的某个视图，
    /// 它的原生对象是 <c>Gtk.Widget</c> 而不是 <c>Gtk.Window</c>。
    /// <c>FileChooserNative</c> 的构造函数要的是 <c>Gtk.Window</c>，
    /// 所以对 Widget 要顺着 <c>Toplevel</c> 走到顶层再看它是不是窗口 ——
    /// 直接把它当 parent 会得到一个类型不合法的宿主。
    /// 宿主给不出时返回 <c>null</c>（<c>GtkWindow</c> 形参收 <c>null</c> = 无宿主的模态呈现）。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>注意本平台与 GTK4 的 api 差异</b>：GTK4 那处用的是 <c>Widget.GetRoot()</c>，
    /// 而 GTK3 的绑定里<b>没有</b> <c>GetRoot</c> —— 对应物是 <c>Widget.Toplevel</c>
    ///（<c>[实测]</c> 反射：<c>Gtk.Widget</c> 上有 <c>Toplevel</c> / <c>IsToplevel</c> /
    /// <c>GetAncestor(GType)</c>，没有 <c>GetRoot</c>）。
    /// 控件还没接进任何层级时 <c>Toplevel</c> 返回它自己，<c>as GtkWindow</c> 于是得到 <c>null</c>，
    /// 正好落回"无宿主模态"。
    /// </para>
    /// </summary>
    private static GtkWindow? ResolveHost(IVirtualView? owner)
    {
        var platformView = owner?.Handler?.PlatformView?.View;

        if (platformView is GtkWindow window) return window;
        if (platformView is Widget widget) return GtkPeers.TopLevel(widget);
        return null;
    }

    // ======================= 取结果 =======================

    /// <summary>
    /// 从原生对象上把选中的项取出来。三种模式读的不是同一个成员（这是平台事实）：
    /// 打开与选文件夹可能有多项（<c>Filenames</c>），保存则始终是单个目标（<c>Filename</c>）。
    ///
    /// <para>
    /// <b>为什么两边都留一条"退回单值/多值"的兜底</b>：<c>Filenames</c> 与 <c>Filename</c>
    /// 在 GTK 里是两个各自独立取值的入口，后端实现（Win32 / portal / GTK 自绘）不保证
    /// 在同一时刻两个都填好。这里的判据只有一条：<b>绝不让"选中了"被报成"取消"</b> ——
    /// 空结果在契约里<b>唯一</b>对应"用户取消"，把选中报成取消是最坏的误报。
    /// （GTK 自己的 Win32 后端只在确实取到 shell item 时才给 <c>ACCEPT</c>，
    /// 所以正常情况下这里不会再补上什么；兜底是防后端差异，不是防我们自己的逻辑。）
    /// </para>
    /// </summary>
    private static List<PickedFile> Collect(IFileDialog dialog, GtkFileChooserNative native)
    {
        var files = new List<PickedFile>();

        if (native.Action == Native.Gtk.FileChooserAction.Save)
        {
            // 保存目标可以**尚不存在**（这正是新建文件的情形）——
            // 路径照给，OpenReadAsync 那时如实返回 null（见那里的契约）。
            Add(files, native.Filename, canSave: true);
            if (files.Count == 0) Add(files, FirstOrNull(native.Filenames), canSave: true);
            return files;
        }

        foreach (var path in native.Filenames) Add(files, path);
        if (files.Count == 0) Add(files, native.Filename);

        return files;
    }

    /// <summary>取第一条，没有就 <c>null</c>（<c>GtkSharp</c> 在这些数组属性上可能给 <c>null</c>）。</summary>
    private static string? FirstOrNull(string[]? values)
        => values is { Length: > 0 } ? values[0] : null;

    /// <summary>
    /// 把一条路径收成 <see cref="PickedFile"/>。
    ///
    /// <para>
    /// <b>为什么不看 <c>Uris</c></b>：<c>Filenames</c> 给的是本机路径（非本机项为 <c>null</c>），
    /// 那正是 <see cref="PickedFile.Path"/> 要的东西；<c>Uris</c> 是 <c>file://</c> 形式，
    /// 交给调用方还得再解一层。非本机的项拿不到路径 —— 这条在 GTK 上的对应物是
    /// <c>Gio.File</c>（GTK4 桥那处用的是 <c>GetPath()</c> 可能为 null 的同一处境），
    /// 而本平台这个入口只给 <c>string</c>，所以如实落在 <c>null</c> 上：
    /// 空路径<b>不构成一项</b>（见下）。
    /// </para>
    /// </summary>
    private static void Add(List<PickedFile> files, string? path, bool canSave = false)
    {
        // 空路径直接丢：它不构成"选中了一项"（契约里空列表唯一对应取消）。
        //
        // ⚠️ 写成 (path is null || path.Trim().Length == 0)，不要写成 string.IsNullOrWhiteSpace(path)：
        // 本工程引用的是 netstandard2.0 的 BCL 引用程序集，它**没有可空性标注**，
        // 编译器收窄不了 —— 之后用 path 会得到 CS8604 / CS8602，
        // 而 Directory.build.common.props 在 Debug 下把这些警告升级成错误。
        if (path is null || path.Trim().Length == 0) return;

        ReadMetadata(path, out var size, out var contentType);

        files.Add(new PickedFile(path, GetName(path), size, contentType, () => OpenRead(path),
            canSave ? (source, token) => PickedFileStorage.SavePathAsync(path, source, token) : null,
            PickedFileStorage.CreateAccess(path, Directory.Exists(path), canSave)));
    }

    // Always query standard::content-type alongside type and size. GIO emits a
    // critical if the caller asks for an attribute it never requested.
    private static void ReadMetadata(string path, out long? size, out string? contentType)
    {
        try { Native.FileMetadata.Read(path, out size, out contentType); }
        catch (Exception)
        {
            // Metadata is optional, especially for save targets which do not exist yet.
            size = null;
            contentType = null;
        }
    }

    /// <summary>
    /// 文件名（不含目录）。
    ///
    /// <para>
    /// 盘根（<c>/</c>）这类路径拿不到末段，退回整条路径 ——
    /// <see cref="PickedFile.Name"/> 的契约是"八平台都能给文件名"，交一个空串在契约下没有意义。
    /// </para>
    /// </summary>
    private static string GetName(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(trimmed);
        return name.Length == 0 ? path : name;
    }

    /// <summary>
    /// <see cref="PickedFile.OpenReadAsync"/> 的 GTK3 实现：<b>打开那个路径</b>。
    ///
    /// <para>
    /// <b>每次调用开一条新流</b>（契约要求可重复调用），文件不存在（Save 模式下的新建目标）
    /// 或读不了时返回 <c>null</c> —— 契约是"绝不抛"，所以异常收在内部。
    /// <c>FileShare.Read</c> 是只读共享，与 WinForms / GTK4 两桥同一口径。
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

    // ======================= 对齐构造期输入 =======================

    /// <summary>
    /// 把 <b>三个构造期输入</b>（模式 / 确认按钮文案 / 宿主）对齐一次；
    /// 换了原生对象就把全部配置键重放一遍。
    ///
    /// <para>
    /// <b>为什么"换了对象"必须重放</b>：属性映射只在属性<b>变化</b>时跑，
    /// 换对象不会让任何属性再变一次，旧对象上写过的值也就不会自己搬过去。
    /// 漏了这一步的症状很隐蔽：<c>{ Title = "x", Mode = Save }</c> 在保存对话框上没有标题，
    /// 而 <c>{ Mode = Save, Title = "x" }</c> 有 —— 完全取决于对象初始化器的书写顺序。
    /// </para>
    ///
    /// <para>
    /// <b>为什么 <c>Mode</c> 也在这里、由"换对象"兜住那个顺序坑</b>：
    /// <c>SuggestedFileName</c> 是<b>与 Mode 相关</b>的映射（仅 <c>Save</c> 生效），
    /// 所以 Mode 一变就必须重放；而本桥让 Mode 变化<b>顺带换对象</b>，
    /// 于是"要重放"与"换了对象"这两件事重合，这里只需认一个返回值。
    /// 代价是 Mode 变化会白换一次对象 —— 实测 <c>Action</c> 本该可以晚写
    ///（见 <see cref="FileChooserNativePlatform"/> 的类型注释），这是<b>取舍</b>不是遗漏。
    /// </para>
    /// </summary>
    private void Realign()
    {
        // ★ 模态循环正在跑时绝不动原生对象：此刻 native 正被 Run() 持有（显示在屏幕上），
        //   而 AlignTo 会把它 Release() 掉（= Dispose，见 FileChooserNativePlatform.Release）
        //   再换一个新的 —— 那等于把屏幕上正在用的对象释放掉，之后触碰它就是 use-after-free。
        //   ⚠️ 这一类缺陷在本平台**不报错**：GTK 只会往 stderr 刷一行 Gtk-CRITICAL，
        //   或者干脆静默，所以只能靠这道守卫从源头挡住。
        //
        //   触发面是真的：对话框开着时内层主循环照跑，定时器 / 其它窗口的事件 / 异步续体
        //   都可能在这时候写 Mode 或 CommitButtonText（这两个键的映射就是调本方法）。
        //
        //   处置 = **如实忽略这一次对齐**，而不是排队：这两个是构造期输入
        //   （见 FileChooserNativePlatform 的类型注释），原生对话框根本没有
        //   "呈现期间改形态"的入口。虚拟视图上的值照常更新，
        //   下一次呈现时 Show() 里那次 Realign 会把它对齐过去 —— 所以不是"丢了一次改动"。
        //
        //   ⚠️ 判据必须用 _isModalLoopRunning 而不是 _isShowing：后者在 Show() 里
        //   早于那次呈现自己必需的 Realign 就置 true 了，拿它当判据会把那次
        //   **必需**的对齐也挡掉，于是对话框带着上一轮的 Mode / 宿主弹出来。
        if (_isModalLoopRunning) return;

        var platform = PlatformView?.View;
        if (platform is null) return;

        if (!platform.AlignTo(VirtualView.Mode, VirtualView.CommitButtonText, _host)) return;

        foreach (var key in KeysReplayedAfterRebuild) UpdateValue(key);
    }

    // ======================= 配置映射 =======================

    /// <summary>
    /// <see cref="IFileDialog.Mode"/> → <c>FileChooserAction</c>（走 <see cref="Realign"/>）。
    ///
    /// <para>
    /// <b>为什么要重放</b>：见 <see cref="Realign"/> —— Mode 是 Mode 相关映射的前提。
    /// </para>
    /// </summary>
    private static void MapMode(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;
        h.Realign();
    }

    /// <summary>
    /// <see cref="IFileDialog.CommitButtonText"/> → 构造期的 <c>accept_label</c>（走 <see cref="Realign"/>）。
    ///
    /// <para>
    /// ★ <b>这一格在本平台真的落地，而且真的看得见</b>：
    /// WinForms 的两个原生对话框都没暴露"确认按钮文案"（Vista 的
    /// <c>IFileDialog::SetOkButtonLabel</c> 没被 <c>System.Windows.Forms</c> 暴露），
    /// 那里只能登记空映射；GTK3 把它作为构造函数参数收下，
    /// 并且 <c>[实测]</c> 在 Windows 上<b>真的透到了 shell 对话框的按钮上</b> ——
    /// 传 <c>"就选它"</c>/<c>"算了"</c> 之后，对话框子窗口里读到的正是
    /// <c>Button '就选它'</c>（<c>id=1</c>，即原来的「打开」）与 <c>Button '算了'</c>（<c>id=2</c>）。
    /// </para>
    ///
    /// <para>
    /// <b>这条对本桥尤其重要</b>：GTK4 把"<c>AcceptLabel</c> 能不能透到 shell 按钮文案"
    /// 留成了<b>未实测的疑问</b>。GTK3 这个实测结果给出了同一机制下的答案（两桥在 Windows 上
    /// 都由同一份 shell 对话框承载）。
    /// </para>
    ///
    /// <para>
    /// 文案为 <c>null</c> 时构造期传 <c>null</c> = 用平台默认文案（「打开」/「另存为」/「选择」），
    /// 正是契约"不干预"的意思。
    /// </para>
    /// </summary>
    private static void MapCommitButtonText(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler is not FileDialogHandler h) return;
        h.Realign();
    }

    /// <summary>
    /// <see cref="IFileDialog.Title"/> → <c>Gtk.NativeDialog.Title</c>。
    ///
    /// <para>
    /// ★ <b>GTK3 在这里比 GTK4 好用一格</b>：<c>Title</c> 是可写属性，
    /// 而且<b>收 <c>null</c></b> —— <c>[实测]</c> 先写一个标题、再写 <c>null</c>，读回是 <c>null</c>，
    /// 且没有 <c>Gtk-CRITICAL</c>；shell 侧随之回到它自己的默认标题（保存形态下是「另存为」）。
    /// 对比 GTK4：<c>gtk_file_dialog_set_title</c> 带 <c>title != NULL</c> 断言，
    /// 写 <c>null</c> 是"值不动 + 刷一行 CRITICAL"，所以那里只能"<c>null</c> 就不写"、
    /// 并且如实留了一处"置回 <c>null</c> 还原不了默认"的局限。
    /// <b>那处局限在本平台不存在</b>，所以这里无条件写。
    /// </para>
    ///
    /// <para>
    /// 两句"同名可空、脾气不同"的平台事实摆在一起，正是本仓库反复强调的那条通则：
    /// <b>属性标 <c>nullable</c> 只说明"可以不设"，不说明 setter 收 <c>null</c>，必须实测。</b>
    /// </para>
    /// </summary>
    private static void MapTitle(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is { } native) native.Title = dialog.Title;
    }

    /// <summary>
    /// <see cref="IFileDialog.Filters"/> → 原生对话框的过滤器表。
    ///
    /// <para>
    /// <b>GTK3 吃得下两个切面</b>（与 GTK4 相同、与 WinForms 不同）：
    /// 扩展名走 <c>AddPattern</c>、MIME 走 <c>AddMimeType</c>。
    /// 因此"只有 MIME 没有扩展名"的过滤器在<b>本平台不会被丢弃</b> ——
    /// WinForms 桥那条"整条丢弃"是那一侧的能力所限，不是契约要求。
    /// </para>
    ///
    /// <para>
    /// <b>UTI 切面如实忽略</b>：<c>ContentTypes</c> 是 Apple 平台的东西，
    /// GTK 没有对应概念。
    /// </para>
    ///
    /// <para>
    /// ★ <b>扩展名在这条桥上的写法与 GTK4 <u>不一样</u>，别照抄</b>：
    /// GTK4 用 <c>AddSuffix</c>（后缀<b>不带点</b>），GTK3 的 <c>Gtk.FileFilter</c>
    /// <b>没有 <c>AddSuffix</c></b>（<c>[实测]</c> 它的方法只有
    /// <c>AddCustom</c>/<c>AddMimeType</c>/<c>AddPattern</c>/<c>AddPixbufFormats</c>/<c>Filter</c>/<c>ToGvariant</c>），
    /// 只有 <c>AddPattern</c> —— 而 <c>AddPattern</c> 吃的是 <b>glob</b>，
    /// 所以扩展名要拼成 <c>*.png</c>（<b>要</b>点，与 WinForms 一侧同一形状）。
    /// 把 GTK4 那处"剥掉前导点"的做法搬到这里，会得到一条匹配 <c>*png</c> 的规则 ——
    /// 它匹配不到 <c>a.png</c>，表现为"过滤器一选就空了"，而不是报错。
    /// </para>
    ///
    /// <para>
    /// <b>每次重建整张表</b>：GTK 侧没有"清空/替换过滤器"的入口
    /// （<c>Filters</c> 只有 getter，另有 <c>AddFilter</c>/<c>RemoveFilter</c>），
    /// 所以先 <c>RemoveFilter</c> 掉现存全部、再逐条 <c>AddFilter</c>。
    /// 不能只在后面继续 <c>AddFilter</c> —— 那是<b>追加</b>，
    /// 每映射一次过滤器就多一份，而映射可能因为换对象重放而跑很多次。
    /// </para>
    ///
    /// <para>拼装规则（含"表达不了就丢弃"）写在 <see cref="BuildFilter"/> 上。</para>
    ///
    /// <para>
    /// ★ <b>按模式分流：选文件夹形态下本键如实无落地位，整个方法直接返回</b>。两条理由：
    /// </para>
    /// <list type="number">
    /// <item><b>语义上本来就不该有</b>：文件类型过滤说的是"哪些<b>文件</b>可选"，
    /// 而选文件夹形态选的是<b>目录</b> —— 这个键在该形态下没有要表达的东西。</item>
    /// <item><b>平台也不接受</b>：Windows 上 GTK3 把选择器交给 shell，而那个对话框是按
    /// <c>FOS_PICKFOLDERS</c> 建的，<c>SetFileTypes</c> 对它无效 ——
    /// <c>[实测]</c> 推过去之后 GTK 往 stderr 刷两行
    /// <c>Gtk-WARNING: Can't set file types: …</c> / <c>Can't set current file type: …</c>
    ///（同样条件下 <c>Open</c> 形态 stderr 全空，是这条分流的对照证据）。
    /// 功能不受影响，但本桥的验收口径是"<b>stderr 必须为空</b>"，
    /// 而这是唯一会破坏它的东西。</item>
    /// </list>
    ///
    /// <para>
    /// <b>不会因此丢配置</b>：<see cref="IFileDialog.Mode"/> 变化必定换原生对象
    ///（见 <see cref="FileChooserNativePlatform.AlignTo"/>），新对象本身就是干净的；
    /// 而切回 <c>Open</c> / <c>Save</c> 时重放会把过滤器重新填上
    /// （探针 <c>H2</c> 段钉的就是这一来一回）。
    /// </para>
    ///
    /// <para>
    /// 与 <see cref="MapViewMode"/>、以及 <c>Save</c> 形态下的 <see cref="MapAllowMultiple"/>
    /// 同一档处理：<b>本桥已有先例，同一个属性在不同模式下落点不同</b> ——
    /// 这是如实表达平台语义，不是漏实现。
    /// </para>
    /// </summary>
    private static void MapFilters(IFileDialogHandler handler, IFileDialog dialog)
    {
        // 分流点放在最前面：选文件夹形态下连原生对象都不必碰。
        if (dialog.Mode == FileDialogMode.SelectFolder) return;

        if (handler.PlatformView?.View?.Native is not { } native) return;

        native.ClearFilters();

        foreach (var filter in dialog.Filters)
        {
            var built = BuildFilter(filter);
            if (built is not null) native.AddFilter(built);
        }
    }

    /// <summary>
    /// 把一条契约过滤器拼成 <c>Gtk.FileFilter</c>；返回 <c>null</c> 表示<b>本条表达不了</b>。
    ///
    /// <para>
    /// <b>三条规则</b>（与 WinForms / GTK4 两桥一一对应，只是"能不能表达"的结论按本平台能力定）：
    /// </para>
    /// <list type="number">
    /// <item><b>集合为空 → 一条都不加</b>。空的过滤器表在 GTK 里的行为就是"不过滤"，
    /// 与契约的"不过滤"一致。刻意不塞一条 <c>*</c> —— 那是凭空发明一条过滤器。</item>
    /// <item><b>扩展名切面为空</b>：三面皆空 = 不过滤，落成 <c>AddPattern("*")</c>
    /// （契约的"等价于 <c>*</c>"）；只有 MIME / UTI 没有扩展名 = 只要 MIME 非空，
    /// 本平台就能如实表达（<c>AddMimeType</c>），<b>不丢弃</b>；
    /// 连 MIME 都没有（只剩 UTI）= 本平台表达不了，整条丢弃。</item>
    /// <item><b>显示名为空</b>：过滤条目在下拉里就是一行字，没有名字会显示成空白行。
    /// 这时用<b>模式串本身</b>当标签（<c>*.png; *.jpg</c>）—— 它如实描述了这一条过滤什么，
    /// 比一行空白有用，也没有改变任何过滤语义。</item>
    /// </list>
    ///
    /// <para>
    /// ⚠️ <b>一处实测出来的语义细节</b>：<c>AddPattern</c> 的规则匹配的是条目的
    /// <b>显示名</b>（<c>DisplayName</c>），<b>不是文件名</b>
    /// （<c>[实测]</c>：<c>Gtk.FileFilter.Needed</c> 报 <c>DisplayName, MimeType</c>；
    /// 只填 <c>Filename</c> 时同一份规则返回不匹配，填 <c>DisplayName</c> 才匹配）。
    /// 在真实对话框里这两者通常一致（shell 给的显示名就是文件名），所以不影响可用性 ——
    /// 但要知道规则是按显示名跑的，别拿"只给文件名"的情形去推断它坏了。
    /// 另外 <c>AddPattern</c> 的匹配<b>大小写不敏感</b>（实测 <c>*.png</c> 命中 <c>a.PNG</c>），
    /// 且规则之间是 <b>or</b>；<b>一条规则都没有的过滤器匹配任何东西都不成立</b>
    ///（所以要表达"不过滤"必须显式 <c>AddPattern("*")</c>）。
    /// </para>
    /// </summary>
    private static GtkFileFilter? BuildFilter(FileTypeFilter filter)
    {
        if (filter is null) return null;

        var native = new GtkFileFilter();
        var patterns = new List<string>();
        var allExtensions = new List<string>();
        var hasMime = false;

        foreach (var extension in filter.Extensions)
        {
            var suffix = NormalizeExtension(extension);
            if (suffix.Length == 0) continue;

            if (!allExtensions.Contains(suffix)) allExtensions.Add(suffix);

            // ★ 与 GTK4 相反：这里必须是 "*" + 带点的后缀（glob），不是裸后缀。
            var pattern = "*" + suffix;
            if (!patterns.Contains(pattern)) patterns.Add(pattern);
        }

        foreach (var mimeType in filter.MimeTypes)
        {
            if (string.IsNullOrWhiteSpace(mimeType)) continue;
            native.AddMimeType(mimeType.Trim());
            hasMime = true;
        }

        // 本平台表达不了的那一条：扩展名与 MIME 都没有，只剩 UTI（或什么都没有且不是"不过滤"）。
        if (patterns.Count == 0 && !hasMime)
        {
            if (!filter.IsUnrestricted) return null;
            patterns.Add("*");
        }

        foreach (var pattern in patterns) native.AddPattern(pattern);
        native.Name = GetLabel(filter, allExtensions);

        return native;
    }

    /// <summary>
    /// 归一化一个扩展成 GTK3 的 <b>glob</b> 形式：去首尾空白、<b>补上前导点</b>。
    ///
    /// <para>
    /// <b>为什么是"补点"而不是 GTK4 那样的"去点"</b>：<c>AddPattern</c> 吃的是 glob，
    /// <c>*.png</c> 里的那个点是语法的一部分；而契约的扩展名切面是<b>带点</b>的。
    /// 不补就会得到一个匹配 <c>*png</c> 的过滤器，表现为"过滤器一选就空了"而不是报错。
    /// 归一化口径与 Core 的 <c>FileTypeFilter.FromExtensions</c> 完全一致
    ///（"<c>.png</c> 与 <c>png</c> 都接受"），所以这不是另一套规则。
    /// </para>
    ///
    /// <para>
    /// <b>多后缀（<c>.tar.gz</c>）直通</b>：glob 天然支持（<c>*.tar.gz</c>），
    /// 不需要 WinForms 那个 <c>SupportMultiDottedExtensions</c> 之类的开关。
    /// </para>
    /// </summary>
    private static string NormalizeExtension(string? extension)
    {
        // 同 Add 里那条注释：netstandard2.0 的 BCL 没有可空性标注，
        // IsNullOrWhiteSpace 之后编译器收窄不了 → 写成 is null 的形状。
        if (extension is null) return string.Empty;

        var trimmed = extension.Trim();
        if (trimmed.Length == 0) return string.Empty;

        return trimmed.StartsWith(".", StringComparison.Ordinal) ? trimmed : "." + trimmed;
    }

    /// <summary>过滤条目的显示名（空则用模式串，理由见 <see cref="BuildFilter"/>）。</summary>
    private static string GetLabel(FileTypeFilter filter, List<string> extensions)
    {
        if (!string.IsNullOrWhiteSpace(filter.Name)) return filter.Name;

        if (extensions.Count == 0) return "*";

        var patterns = new List<string>();
        foreach (var extension in extensions) patterns.Add("*" + extension);
        return string.Join("; ", patterns);
    }

    /// <summary>
    /// <see cref="IFileDialog.AllowMultiple"/> → <c>SelectMultiple</c>。
    ///
    /// <para>
    /// <b>保存模式忽略</b>（契约也写着"Save 下无意义"）：保存永远是单个目标。
    /// 这里是<b>显式读 Mode 分流</b>（不像 WinForms 那样靠类型判断）——
    /// 因为本平台的三种形态是同一个类，类型判断在这里分不出来。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 这条分流同时保护了那个顺序坑的另一面：<c>{ AllowMultiple = true, Mode = Save }</c>
    /// 会先按 <c>Open</c> 写一次 <c>SelectMultiple</c>，随后 Mode 变化触发换对象 + 重放，
    /// 重放时再读一次 Mode 就会发现它是 <c>Save</c>，于是不再写 —— 新对象保持默认（单选）。
    /// </para>
    /// </summary>
    private static void MapAllowMultiple(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (dialog.Mode == FileDialogMode.Save) return;
        if (handler.PlatformView?.View?.Native is not { } native) return;

        native.SelectMultiple = dialog.AllowMultiple;
    }

    /// <summary>
    /// 初始位置：<see cref="IFileDialog.InitialDirectory"/> 与
    /// <see cref="IFileDialog.SuggestedStartLocation"/> 落到同一个 <c>SetCurrentFolder</c>。
    ///
    /// <para>
    /// <b>优先路径</b>（契约里定的："路径更具体，优先它"）：给了文件系统路径就用它；
    /// 没给才把抽象位置解析成路径。
    /// </para>
    ///
    /// <para>
    /// <b>为 <c>null</c> 时不调这个方法</b>："不干预"就该是彻底的沉默 ——
    /// 与全框架对可降级项的态度一致。<c>SetCurrentFolder</c> 会返回一个 <c>bool</c>
    /// （目录不存在时为 <c>false</c>），本桥<b>不把它当错误</b>：
    /// 契约给的是"建议起点"，给不了一条能用的就退回对话框自己的默认位置，
    /// 没有理由因此失败（同 WinForms 桥不把空路径当错误的姿态）。
    /// </para>
    /// </summary>
    private static void MapStartLocation(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (handler.PlatformView?.View?.Native is not { } native) return;

        var path = ResolveStartDirectory(dialog);
        if (path is null) return;

        native.SetCurrentFolder(path);
    }

    /// <summary>
    /// 算出要写进 <c>SetCurrentFolder</c> 的路径；<c>null</c> 表示"不干预"。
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
    /// （与 GTK4 桥同一段逻辑：本平台与那里的处境完全一样。）
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>本机无法验证这一支</b>：开发机是 Windows，这里的第二手路径只在
    /// Linux 上才会真正走到。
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
        return Directory.Exists(candidate) ? candidate : null;
    }

    /// <summary>
    /// <see cref="IFileDialog.SuggestedFileName"/> → <c>CurrentName</c>。
    ///
    /// <para>
    /// <b>只在保存模式生效</b>（契约如此）：打开 / 选文件夹时用户选的是<b>已存在</b>的项，
    /// 没有"建议一个新名字"这回事。
    /// </para>
    ///
    /// <para>
    /// ⚠️ <b>这个分流不只是契约要求，也是平台约束</b>（<c>[实测]</c>）：
    /// 读 <c>CurrentName</c> 时 GTK 会断言
    /// <c>gtk_file_chooser_widget_get_current_name: assertion 'priv->action == SAVE || priv->action == CREATE_FOLDER' failed</c>
    /// —— 也就是说这个值在"打开 / 选文件夹"形态下<b>根本没有意义</b>，
    /// 不是"设了没效果"那么轻。本桥因此只在 <c>Save</c> 下碰它，
    /// 并刻意<b>不做任何回读</b>（探针都不该在非 Save 形态下读它）。
    /// </para>
    ///
    /// <para>
    /// 给的可以是不存在的名字（保存就是新建）—— 原生对话框把它当待填内容，这正是想要的行为。
    /// </para>
    /// </summary>
    private static void MapSuggestedFileName(IFileDialogHandler handler, IFileDialog dialog)
    {
        if (dialog.Mode != FileDialogMode.Save) return;
        if (handler.PlatformView?.View?.Native is not { } native) return;

        var name = dialog.SuggestedFileName;
        if (name is { Length: > 0 }) native.CurrentName = name;
    }

    /// <summary>
    /// <see cref="IFileDialog.ViewMode"/>：<b>GTK3 上如实无落地位，空映射</b>。
    ///
    /// <para>
    /// 理由不是"没查到"，而是查清了：<c>Gtk.FileChooser</c> 的属性表与方法表里
    /// <b>没有任何视图模式项</b>（<c>[实测]</c> 反射：属性只有
    /// <c>Action</c>/<c>CreateFolders</c>/<c>CurrentFolder*</c>/<c>CurrentName</c>/
    /// <c>DoOverwriteConfirmation</c>/<c>ExtraWidget</c>/<c>File*</c>/<c>Filter</c>/
    /// <c>Filters</c>/<c>LocalOnly</c>/<c>Preview*</c>/<c>SelectMultiple</c>/
    /// <c>ShortcutFolder*</c>/<c>ShowHidden</c>/<c>Uri*</c>/<c>UsePreviewLabel</c>，
    /// 方法表同）。GTK 的文件选择器把"怎么显示"交给用户那边的视图切换按钮，
    /// 那是用户的选择，不是应用能设的偏好 —— GTK4 也遵循此规则。
    /// </para>
    ///
    /// <para>
    /// 保留空映射的理由同 <see cref="MapMode"/>：让"本桥考虑过这个键"在代码里可查 ——
    /// 遇到"设了没效果"时，先看这里有没有映射，比去猜"是不是漏了"高效得多。
    /// </para>
    /// </summary>
    private static void MapViewMode(IFileDialogHandler handler, IFileDialog dialog) { }
}
