using System.Runtime.InteropServices;
using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.WinForms.Hosting;

/// <summary>
/// 外部窗口嵌挂（<see cref="IForeignWindowHost"/>）专用的 Win32 互操作。
///
/// <para>
/// <b>为什么与 <c>User32Interop</c> 分开</b>：那边是窗口/剪贴板/显示器等桥级共享设施；
/// 这边只服务 Hosting 一族 —— SetParent / 样式剥除这套 API 语义上属于"嵌挂"这一件事，
/// 不进共享面，避免桥内其余部分误用（它们一旦被别处调用， guest 的样式约定就不再是
/// 本目录能保证的了）。
/// </para>
///
/// <para>
/// ⚠️ 这里的大多数调用是<b>跨进程同步</b>的：guest 窗口的消息循环属于别的进程，
/// SetParent / MoveWindow / ShowWindow 都可能阻塞到对方响应为止 —— 调用方（handler）
/// 必须知道这一点，见其类型注释。
/// </para>
/// </summary>
internal static class HostInterop
{
    // —— 样式位（GWL_STYLE 域；GWL_STYLE / GWL_EXSTYLE 本体与读写函数复用 User32Interop）——

    /// <summary>GWL_STYLE 的索引值（<c>User32Interop</c> 只定义了 GWL_EXSTYLE）。</summary>
    public const int GWL_STYLE = -16;

    /// <summary>子窗口态。SetParent 的前提：弹出窗口（WS_POPUP）不能直接 SetParent。</summary>
    public const int WS_CHILD = 0x40000000;

    /// <summary>弹出窗口态。嵌挂时必须清掉。</summary>
    public const int WS_POPUP = unchecked((int)0x80000000);

    /// <summary>标题栏 = WS_BORDER | WS_DLGFRAME（Win32 的组合常量，不是独立位）。</summary>
    public const int WS_CAPTION = 0x00C00000;
    public const int WS_THICKFRAME = 0x00040000;
    public const int WS_SYSMENU = 0x00080000;
    public const int WS_MINIMIZEBOX = 0x00020000;
    public const int WS_MAXIMIZEBOX = 0x00010000;

    /// <summary>Borderless 剥除的位集合：标题栏、可调边框、系统菜单、最小化 / 最大化盒。</summary>
    public const int FRAME_BITS = WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;

    // —— GetAncestor 的标志 ——
    public const uint GA_PARENT = 1;
    public const uint GA_ROOT = 2;

    // —— ShowWindow 的命令 ——
    public const int SW_SHOW = 5;
    public const int SW_RESTORE = 9;

    // —— WinEvent ——
    public const uint EVENT_OBJECT_DESTROY = 0x8001;
    public const uint EVENT_OBJECT_PARENTCHANGE = 0x800C;
    public const int OBJID_WINDOW = 0;
    const uint WINEVENT_OUTOFCONTEXT = 0;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    public static int Width(in RECT rect) => rect.Right - rect.Left;
    public static int Height(in RECT rect) => rect.Bottom - rect.Top;

    [DllImport("user32.dll")]
    public static extern bool IsWindow(nint hWnd);

    [DllImport("user32.dll")]
    public static extern nint GetAncestor(nint hWnd, uint flags);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(nint hWnd, out RECT rect);

    /// <summary>返回创建该窗口的线程 ID；<paramref name="processId"/> 带回所属进程 ID。</summary>
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(nint hWnd);

    [DllImport("user32.dll")]
    public static extern bool IsIconic(nint hWnd);

    /// <summary>
    /// 移动 / 缩放窗口。对子窗口而言坐标是<b>父窗口客户区</b>坐标（物理像素）。
    /// 跨进程调用：guest 线程不响应时本调用阻塞。
    /// </summary>
    [DllImport("user32.dll")]
    public static extern bool MoveWindow(nint hWnd, int x, int y, int width, int height, bool repaint);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(nint hWnd, int cmdShow);

    /// <summary>
    /// 改变窗口的父窗口。⚠️ <b>返回值不能当成败判据</b>：顶层窗口的"前一父窗口"本来就是
    /// NULL，返回 0 既可能是成功也可能是失败 —— 判成败要看调用后 <see cref="GetAncestor"/>
    /// （GA_PARENT）是不是目标父窗口（handler 里就是这么做的）。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint SetParent(nint child, nint parent);

    public delegate void WinEventProc(
        nint hook, uint eventId, nint hwnd, int idObject, int idChild, uint threadId, uint dwmsEventTime);

    /// <summary>
    /// 安装 WinEvent 钩子。<paramref name="processId"/> / <paramref name="threadId"/> 传 0 表示
    /// 收全系统的事件（按 HWND 自行过滤）；<c>WINEVENT_OUTOFCONTEXT</c> 要求安装线程
    /// <b>持续泵消息</b>（UI 线程），事件经由该线程的消息循环送达。
    /// </summary>
    [DllImport("user32.dll", SetLastError = true)]
    public static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint hmodWinEventProc, WinEventProc proc,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    public static extern bool UnhookWinEvent(nint hook);
}
