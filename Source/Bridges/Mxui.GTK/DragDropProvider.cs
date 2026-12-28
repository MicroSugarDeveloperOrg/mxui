using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// OS 级拖放（v1 = 接收侧）的 GTK3 落地：在窗口上 <c>Gtk.Drag.DestSet</c> 注册
/// <c>text/plain</c> 目标，把原生拖放信号（DragMotion / DragLeave / DragDrop /
/// DragDataReceived）翻译成根视图本地坐标（DIP —— GTK 坐标本就是逻辑像素）后
/// 经 <c>DragDrop.RouteSurfaceEnter</c> 系列喂回 Core。
///
/// <para>
/// 接线由 <see cref="WindowHandler"/> 在 <see cref="IsSupported"/> 为 <c>true</c> 时执行 ——
/// 宿主忘了 <c>UseDragDrop&lt;DragDropProvider&gt;()</c> 就完全不碰 GTK 拖放 API。
/// </para>
///
/// <para>
/// <b>载荷</b>：v1 只提取文本，v1.1 起再加<b>文件</b>
/// —— 文件走 W32 格式名（<c>CF_HDROP</c> /
/// <c>FileDrop</c> / <c>FileNameW</c>）与 <c>text/uri-list</c> 两个通道，按 target 分派。
/// ⚠️ GTK3 的拖放数据是<b>异步</b>的 —— Motion/Drop 时只有坐标，载荷要
/// <c>GetData → DragDataReceived</c> 才到，所以 Over 阶段 text / files 为 null、
/// 最终 Drop 的载荷在 DataReceived 里补上再派发（细节见 WindowHandler）。
/// </para>
///
/// <para>
/// <b>Windows 后端的 OLE2 拖放开关</b>（2026-09-30 实测定案）：GTK3 的 Win32 后端把
/// OLE2 拖放做成了试验性特性 —— 不设 <c>GDK_WIN32_USE_EXPERIMENTAL_OLE2_DND</c> 时
/// <c>register_dnd</c> 走 WM_DROPFILES 旧路径（只认资源管理器拖文件），
/// <c>RegisterDragDrop</c> 根本不会被调用，任何外部 OLE 拖入（文本/文件）都收不到
/// （证据：<c>GetProp(hwnd, "OleDropTargetInterface")</c> 为空 = OLE 目标未注册）。
/// </para>
///
/// <para>
/// <b>设置通道有讲究</b>：GLib 的 <c>g_getenv</c> 读的是 CRT 自己的 environ 块，
/// .NET 的 <c>Environment.SetEnvironmentVariable</c>（Win32 API）对它<b>不可见</b> ——
/// 实测进程内设了、时序也对，OLE 照样不注册。必须走 CRT 的 <c>_wputenv</c>
/// （MSYS2 ucrt64 版 GTK 用 ucrtbase，与 .NET 共享同一实例）。
/// 本类型在 <c>Build()</c> 中实例化（早于 <c>ApplicationLifeCycle.OnStarting</c> 里的
/// <c>Gtk.Application.Init()</c>，即早于读它的 <c>_gdk_dnd_init</c>）—— 静态构造里设置来得及。
/// </para>
///
/// <para>
/// <b>STA 门槛</b>（同日实测）：OLE2 路径要求 UI 线程是 STA，而 .NET 入口线程默认 MTA ——
/// MTA 下 gdk 的 <c>OleInitialize</c> 直接 <c>g_error</c> <b>中止进程</b>（"OleInitialize failed"）。
/// 所以这里先探测：线程是 STA 或尚未初始化（顺势替它定为 STA，GTK 主循环正合适）才启用开关；
/// 已是 MTA 就撤掉环境变量（GTK 落回 WM_DROPFILES 旧路径，不崩），
/// <see cref="IsSupported"/> 如实报 <c>false</c>。宿主要用 OS 级拖放就得给入口线程
/// <c>[STAThread]</c>（GTK# 应用的标准姿势，和 WinForms 同一个要求）。
/// </para>
/// </summary>
public class DragDropProvider : IDragDropProvider, IDragDropDataFormats, ISystemDragSourceProvider
{
    public bool IsDragSourceSupported => IsSupported;
    public IDisposable? BindDragSource(IPlatformView view, ISystemDragSource source) => IsSupported && view.View is Native.Gtk.Widget widget ? new GtkDragSource(widget, source) : null;
    public IReadOnlyList<string> DataFormats { get; }
    public DragDropProvider() : this(DataTransferFormats.Default) { }
    public DragDropProvider(IEnumerable<string> formats) => DataFormats = Array.AsReadOnly(formats.Select(DataTransferPackage.NormalizeFormat).Distinct().Take(DataTransferPackage.MaximumFormats).ToArray());
    static readonly bool _ole2DndAvailable = ProbeOle2DndAvailability();

    static DragDropProvider()
    {
    }

    /// <summary>设置 OLE2 开关并探测线程 COM 模式。只影响 Windows 后端；
    /// 其它平台（GTK3 的 Linux/X11 后端没有这个开关）恒可用。</summary>
    static bool ProbeOle2DndAvailability()
    {
        // 平台版本门写成独立 if —— 三元假分支的类型引用照样触发 CA1416（铁律）。
        if (!System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.Windows))
            return true;

        // 双保险：CRT 通道给 glib 的 g_getenv 用；.NET 通道给子进程继承用。
        SetOle2Env("1");
        bool available = true;

        // 线程是 STA 或还没初始化 COM 才能用 OLE2；MTA 时 gdk 会 g_error 中止进程，
        // 所以必须把开关撤回来（CRT environ 里空值 = 删除该条目）。
        const uint COINIT_APARTMENTTHREADED = 0x2;
        const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);
        int hr = CoInitializeEx(IntPtr.Zero, COINIT_APARTMENTTHREADED);
        if (hr == RPC_E_CHANGED_MODE)
        {
            SetOle2Env(null);
            available = false;
        }
        return available;
    }

    static void SetOle2Env(string? value)
    {
        Environment.SetEnvironmentVariable("GDK_WIN32_USE_EXPERIMENTAL_OLE2_DND", value);
        // CRT 的 _wputenv：传 "NAME=VALUE" 设置、传 "NAME="（空值）删除。
        string entry = value is null ? "GDK_WIN32_USE_EXPERIMENTAL_OLE2_DND=" : "GDK_WIN32_USE_EXPERIMENTAL_OLE2_DND=1";
        try { _wputenv_ucrt(entry); } catch { /* 非 ucrt 运行时（DllNotFound）—— GTK 侧不归它管 */ }
        try { _wputenv_msvcrt(entry); } catch { /* 非 msvcrt 运行时 */ }
    }

    [System.Runtime.InteropServices.DllImport("ucrtbase.dll", EntryPoint = "_wputenv",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int _wputenv_ucrt(string envstring);

    [System.Runtime.InteropServices.DllImport("msvcrt.dll", EntryPoint = "_wputenv",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int _wputenv_msvcrt(string envstring);

    [System.Runtime.InteropServices.DllImport("ole32.dll", EntryPoint = "CoInitializeEx")]
    static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    /// <summary>Windows 上要求入口线程能以 STA 跑 GTK（见类注释的 STA 门槛）；
    /// 其它平台恒可用。</summary>
    public bool IsSupported => _ole2DndAvailable;
}
