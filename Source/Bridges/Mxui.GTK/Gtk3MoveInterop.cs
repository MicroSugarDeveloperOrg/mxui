using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 在 Windows 上的"窗口被移动"补丁 —— 只做一件事：判断一条原生消息是不是"窗口动了"。
/// </summary>
/// <remarks>
/// <b>为什么需要它</b>：Core 的 <see cref="IWindow.CurrentDisplayChanged"/>（窗口从一块屏挪到另一块）
/// 是由 <see cref="IWindow.OnLocationChanged"/> 派生的，而 GTK3 在 Windows 上<b>根本不发</b>
/// <c>configure-event</c> —— 于是"换屏"这件事在 GTK3 上没有任何事件可言。
///
/// <para>
/// <b>实测证据</b>（工作区 <c>display-move-probe-gtk</c>，SendInput 在标题栏上真拖拽，
/// 把窗口从 144dpi 屏拖到 168dpi 屏，窗口矩形 635,194 → 3715,97）：
/// </para>
/// <list type="table">
/// <item><description>裸 GTK <c>configure-event</c>：<b>0 次</b>（连窗口自己跨屏重缩放都没有触发）</description></item>
/// <item><description><c>SizeAllocated</c>：拖拽期间 <b>0 次</b>（只在启动时有过）</description></item>
/// <item><description>挂在 <c>Gdk.Window</c> 上的裸过滤器：<b>45 条</b> <c>WM_WINDOWPOSCHANGED</c> + 收尾一条 <c>WM_EXITSIZEMOVE</c></description></item>
/// <item><description><c>Gtk.Window.GetPosition()</c>：<b>逐像素跟随</b>（与 Win32 窗口矩形逐字段相等）</description></item>
/// </list>
/// <para>
/// 结论：<b>消息到了 GDK、坐标查得准，只是 GDK 不把它变成 GTK 事件</b>。
/// 所以补法就是"过滤器负责发信号 + 查询负责取坐标"，两者都不缺。
/// </para>
///
/// <para>
/// <b>为什么只有 Windows 需要</b>：X11 上 GTK3<b>正常发</b> <c>configure-event</c>，
/// 桥里原有的 <c>Window_ConfigureEvent</c> 路径就是给它的；Wayland 则没有"窗口在屏幕上的位置"
/// 这个概念（合成器说了算）。所以本类只在 Windows 安装过滤器，其余后端沿用原路径。
/// </para>
///
/// <para>
/// <b>GTK4 没有这条路</b>：GDK4 把过滤器接口整个删掉了（<c>gdk_window_add_filter</c> 已移除），
/// 只剩 <c>Gtk.Window.GetBounds()</c> 这种查询 —— 也就是说 GTK4 若要补同一件事，
/// 只能走"慢节拍自查位置"那条路。
/// </para>
/// </remarks>
internal static class Gtk3MoveInterop
{
    /// <summary>本补丁只对 Windows 有意义（也只有 Windows 能这么读消息）—— 见类注释。</summary>
    internal static bool IsSupported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    // 位置或 DPI 可能变化的消息：
    //   WM_MOVE             —— 窗口移动（标题栏拖拽期间会连续收到；键盘移动 / 程序化移动也有）
    //   WM_WINDOWPOSCHANGED —— WM_MOVE 的"新式"版，移动、改变尺寸、改层序都会发
    //   WM_EXITSIZEMOVE     —— 用户松手的收尾（顺带兜住"最后一条 WM_MOVE 之后还有微调"的情形）
    //   WM_DPICHANGED      —— 两块屏的 GTK 整数 scale 相同但 Win32 DPI 不同
    // 刻意不认 WM_SIZE：那是尺寸变化，位置回写由 WM_WINDOWPOSCHANGED 覆盖。
    const uint WM_MOVE = 0x0003;
    const uint WM_WINDOWPOSCHANGED = 0x0047;
    const uint WM_ENTERSIZEMOVE = 0x0231;
    const uint WM_EXITSIZEMOVE = 0x0232;
    const uint WM_DPICHANGED = 0x02E0;

    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int pt_x;
        public int pt_y;
    }

    /// <summary>
    /// GTK 的 win32 后端把原生消息<b>原样</b>透给过滤器 —— <c>xevent</c> 就是 <c>MSG*</c>。
    /// </summary>
    /// <remarks>
    /// 这里只读 <c>message</c> 一个字段。刻意<b>不</b>从 <c>lParam</c> 取坐标：
    /// 那个指针里的 <c>WINDOWPOS</c> 是<b>物理像素</b>，而桥里其余各处（<c>MapX</c> /
    /// <c>Window_ConfigureEvent</c>）用的是 GTK 的应用像素，两套单位混用正是这个桥最容易出错的地方。
    /// 坐标一律回落到 <c>Gtk.Window.GetPosition()</c>（实测与应用像素同口径）。
    /// </remarks>
    internal static bool IsMoveMessage(IntPtr xevent)
    {
        uint message = MessageOf(xevent);
        return message == WM_MOVE || message == WM_WINDOWPOSCHANGED ||
               message == WM_EXITSIZEMOVE || message == WM_DPICHANGED;
    }

    internal static bool IsMoveSizeStart(IntPtr xevent) => MessageOf(xevent) == WM_ENTERSIZEMOVE;
    internal static bool IsMoveSizeEnd(IntPtr xevent) => MessageOf(xevent) == WM_EXITSIZEMOVE;

    static uint MessageOf(IntPtr xevent)
        => !IsSupported || xevent == IntPtr.Zero ? 0 : Marshal.PtrToStructure<MSG>(xevent).message;
}
