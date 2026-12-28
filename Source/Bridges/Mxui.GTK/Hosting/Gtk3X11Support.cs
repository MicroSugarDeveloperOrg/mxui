using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Hosting;

/// <summary>
/// GTK3 桥"跨进程窗口嵌挂"的 X11 支撑层：
/// XEmbed / XReparentWindow 通道的互操作面。
///
/// <para>
/// <b>平台闸门</b>：<see cref="IsAvailable"/> 把调用点锁死在 <b>Linux 的 X11 会话</b> ——
/// GTK3 在 Windows 是 Win32 后端、在 macOS 是 Quartz 后端，都没有 X 窗口可供 reparent；
/// Wayland 会话协议上不允许。所以本类只声明 Linux 的库名
/// （<c>libgdk-3.so.0</c> / <c>libX11.so.6</c>），不做 Gtk3PointerInterop 那种三平台三份声明
/// —— 调用点被 provider 的闸门锁死，另两个名字永远不会被解析。
/// </para>
///
/// <para>
/// <b>X 错误的处理方式</b>：Xlib 的错误是<b>异步</b>的（落在显示连接的错误处理里，
/// 默认行为是杀进程），所以每一次"可能失败的 X 调用"都必须包在
/// <see cref="Trap"/> 里 —— push → 调用 → <c>gdk_flush</c>（把错误 flush 出来）→ pop。
/// 这是 GDK 官方给外部窗口操作的既定手法。
/// </para>
/// </summary>
internal static class Gtk3X11Support
{
    /// <summary>
    /// 本会话能否走 X11 嵌挂：Linux 操作系统 ∧ 非 Wayland 会话。
    /// 判定逻辑照抄 <c>Gtk3PointerInterop.DetectWayland</c>（GDK_BACKEND 优先，
    /// 否则看 WAYLAND_DISPLAY；只看环境变量，不依赖 GTK 初始化）——
    /// 两处必须保持同一口径，改一处要改另一处。
    /// </summary>
    internal static bool IsAvailable =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !DetectWayland();

    private static bool DetectWayland()
    {
        var forced = Environment.GetEnvironmentVariable("GDK_BACKEND");
        if (!string.IsNullOrEmpty(forced))
            return forced.IndexOf("wayland", StringComparison.OrdinalIgnoreCase) >= 0;

        return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
    }

    // —— X 窗口的可映射状态（XWindowAttributes.map_state）——
    internal const int IsUnmapped = 0;
    internal const int IsUnviewable = 1;
    internal const int IsViewable = 2;

    /// <summary>
    /// XWindowAttributes 的托管镜像。<b>必须与 Xlib 的完整布局逐字段对齐</b>
    /// （Xlib 会整段写入，截短就是内存踩踏）。本声明按 LP64（64 位 Linux）编排 ——
    /// 32 位 Linux 上 C 的 <c>long</c> 是 4 字节，与这里的 8 字节不符；GTK3 的 32 位
    /// Linux 桌面在现实中已不存在，如实不做双编排。
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct XWindowAttributes
    {
        public int X, Y;
        public int Width, Height;
        public int BorderWidth;
        public int Depth;
        public IntPtr Visual;
        public IntPtr Root;
        public int Class;
        public int BitGravity;
        public int WinGravity;
        public int BackingStore;
        public IntPtr BackingPlanes;
        public IntPtr BackingPixel;
        public int SaveUnder;
        public IntPtr Colormap;
        public int MapInstalled;
        public IntPtr MapState;
        public IntPtr AllEventMasks;
        public IntPtr YourEventMasks;
        public IntPtr DoNotPropagateMask;
        public int OverrideRedirect;
        public IntPtr Screen;
    }

    // —— GDK（libgdk-3.so.0）：从 GDK 对象拿到 X11 的窗口 ID 与 Display 指针 ——

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_widget_get_window", ExactSpelling = true)]
    internal static extern IntPtr WidgetGetWindow(IntPtr widget);

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_widget_get_display", ExactSpelling = true)]
    internal static extern IntPtr WidgetGetDisplay(IntPtr widget);

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_window_get_xid", ExactSpelling = true)]
    internal static extern IntPtr X11WindowGetXid(IntPtr gdkWindow);

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_x11_display_get_xdisplay", ExactSpelling = true)]
    internal static extern IntPtr X11DisplayGetXdisplay(IntPtr gdkDisplay);

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_window_get_scale_factor", ExactSpelling = true)]
    internal static extern int WindowGetScaleFactor(IntPtr gdkWindow);

    // —— GDK 的 X 错误陷阱 ——

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_error_trap_push", ExactSpelling = true)]
    internal static extern void ErrorTrapPush();

    /// <summary>返回 trap 期间发生的 X 错误码；0 = 没有错误。</summary>
    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_error_trap_pop", ExactSpelling = true)]
    internal static extern int ErrorTrapPop();

    [DllImport("libgdk-3.so.0", EntryPoint = "gdk_flush", ExactSpelling = true)]
    internal static extern void Flush();

    /// <summary>push → 调 X 函数 → Flush → Pop 的既定包装。返回 X 错误码，0 = 成功。</summary>
    internal static int Trap(Action xCall)
    {
        ErrorTrapPush();
        try
        {
            xCall();
            Flush();
            return ErrorTrapPop();
        }
        catch
        {
            _ = ErrorTrapPop();
            throw;
        }
    }

    // —— Xlib（libX11.so.6）：reparent / 摆位 / 查询 ——
    // Window = XID，按 IntPtr 表达（64 位下 8 字节）。

    [DllImport("libX11.so.6", EntryPoint = "XReparentWindow", ExactSpelling = true)]
    internal static extern void ReparentWindow(IntPtr display, IntPtr window, IntPtr parent, int x, int y);

    [DllImport("libX11.so.6", EntryPoint = "XMoveResizeWindow", ExactSpelling = true)]
    internal static extern void MoveResizeWindow(IntPtr display, IntPtr window, int x, int y, uint width, uint height);

    [DllImport("libX11.so.6", EntryPoint = "XMapWindow", ExactSpelling = true)]
    internal static extern void MapWindow(IntPtr display, IntPtr window);

    /// <summary>失败（窗口已不存在）返回 0 Status；成功返回非 0。</summary>
    [DllImport("libX11.so.6", EntryPoint = "XGetWindowAttributes", ExactSpelling = true)]
    internal static extern int GetWindowAttributes(IntPtr display, IntPtr window, ref XWindowAttributes attributes);

    /// <summary>
    /// 查窗口父子。<paramref name="children"/> 需要 <see cref="Free"/> 释放；
    /// 本特性只用 root / parent，children 拿到即释放。
    /// </summary>
    [DllImport("libX11.so.6", EntryPoint = "XQueryTree", ExactSpelling = true)]
    internal static extern int QueryTree(IntPtr display, IntPtr window,
        out IntPtr root, out IntPtr parent, out IntPtr children, out uint childrenCount);

    [DllImport("libX11.so.6", EntryPoint = "XFree", ExactSpelling = true)]
    internal static extern int Free(IntPtr data);
}
