using GtkNative = MicroSugar.Mxui.GTK.Native;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native.Gtk;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 的单位换算层：在 Core 的<b>逻辑像素（DIP）</b>与 GTK 的<b>应用像素</b>之间换算。
/// </summary>
///
/// <remarks>
/// <b>为什么 GTK 需要单独一层</b>：GTK 的"应用像素"不等于 DIP。
/// 它内部的模型是 <c>1 应用像素 == 1 设备像素 × gtkScale</c>，而 <c>gtkScale</c> 只能取
/// <b>整数</b>（GDK 不报分数）—— 150% 的屏它报 1、225% 的屏它报 2。
/// 于是 Windows 给出的 <c>osScale</c>（<c>deviceDpi / 96</c>，可以是 1.5 / 2.25）与 gtkScale
/// 对不上，差额就原封不动变成了"框按 1:1 设备像素摆、文字按系统 DPI 渲染"：
///
/// <code>
/// 实测（150% 屏，请求 1000x900 DIP）：
///   不加换算  客户区 1000x900 物理  →  表观 666.7x600 DIP   ← 偏小 1/3
///   加换算    客户区 1500x1350 物理 →  表观 1000x900 DIP   ✓ 与 WinForms 一致
/// </code>
///
/// <b>换算公式</b>（与 WinForms 桥的 <c>Dpi</c> 是反方向的，别照抄那边的写法）：
/// <code>
///     DIP = 应用像素 × gtkScale / osScale
///     ⇒  应用像素 = DIP × (osScale / gtkScale)
/// </code>
/// 本类的 <c>FactorOf</c> 返回的就是 <c>osScale / gtkScale</c>。
/// </remarks>
///
/// <remarks>
/// <b>只在 Windows 上起作用，且这是刻意的</b>：
/// <list type="bullet">
/// <item>Windows：分数缩放普遍存在（125% / 150% / 175% / 225%），osScale 与 gtkScale 经常不等。</item>
/// <item>Linux / macOS：GDK 报的 scale 与系统的缩放是一致的，<c>osScale == gtkScale</c> ⇒ 因子恒为 1。</item>
/// </list>
/// 所以非 Windows 直接返回 1 —— 既是对的，也让这一层在本机（Windows）之外<b>零风险</b>。
/// </remarks>
internal static class Dpi
{
    /// <summary>
    /// monitor 表的有效期。
    ///
    /// <para>
    /// <b>为什么需要 TTL 而不能只靠事件</b>：GDK 的 <c>monitor-added</c> / <c>monitor-removed</c>
    /// 只在"插拔显示器"时发，而<b>用户直接改某块屏的缩放比例</b>不会触发它们 ——
    /// 那时 osScale 已经变了，事件却一个都没有。TTL 是这条路的兜底。
    /// </para>
    ///
    /// <para>
    /// 1 秒是"改完缩放最多 1 秒内生效"与"布局高峰期不要每帧都去问 Win32"之间的折中：
    /// 一次 <c>EnumDisplayMonitors</c> + 若干次 <c>GetDpiForMonitor</c> 是几十微秒级，
    /// 但布局一趟可能要问几十次，全量重查就浪费了。
    /// </para>
    /// </summary>
    const long CacheTicks = TimeSpan.TicksPerSecond;

    static readonly object Gate = new();
    static MonitorRow[]? _rows;
    static long _stamp;

    /// <summary>
    /// 取某控件所在环境的换算因子（把 DIP 乘上它就得到 GTK 应用像素）。
    /// </summary>
    /// <param name="widget">
    /// 换算的基准控件。<b>必须传</b>：因子随它所在的显示器而变，不同屏上的两个控件因子不同。
    /// 传 <c>null</c> 时退化为 1（等价于"按 1:1 处理"），不抛 —— 与框架"能力不具备就静默降级"一致。
    /// </param>
    public static double FactorOf(Widget? widget)
    {
        if (widget is null || !RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return 1.0;
        double windowScale = Native.OsScaleOfWindow(widget);
        if (windowScale <= 0) windowScale = Native.OsScaleOfSystem();
        if (windowScale <= 0) return RowOf(widget)?.Factor ?? 1.0;
        int gtkScale;
        try { gtkScale = Math.Max(1, GtkNative.Abi.gtk_widget_get_scale_factor(widget.Handle)); }
        catch { gtkScale = 1; }
        return windowScale / gtkScale;
    }

    /// <summary>
    /// 取某控件所在显示器的 <c>osScale</c>（Windows 眼里"1 DIP 等于几个设备像素"）。
    /// 供 <c>IWindow.GetDisplayDensity</c> 用 —— 它该报的是系统口径的密度，不是 GTK 的整数 scale。
    /// </summary>
    public static double OsScaleOf(Widget? widget)
    {
        // A realized Win32 window is the authority for its own per-monitor DPI.
        // GDK's integer scale cannot distinguish a 100% monitor from a 150% one,
        // and a geometry-based monitor lookup may still point at the old screen.
        if (widget is not null && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var windowScale = Native.OsScaleOfWindow(widget);
            if (windowScale > 0) return windowScale;
            var systemScale = Native.OsScaleOfSystem();
            if (systemScale > 0) return systemScale;
        }
        var row = RowOf(widget);
        return row?.OsScale ?? 1.0;
    }

    /// <summary>DIP → GTK 应用像素（整数）。</summary>
    public static int ToPixel(double dip, Widget? widget)
    {
        if (double.IsNaN(dip) || dip <= 0) return 0;
        return (int)Math.Round(dip * FactorOf(widget));
    }

    /// <summary>DIP position → GTK application pixels; unlike sizes, positions can be negative.</summary>
    internal static int PositionToPixel(double dip, Widget? widget)
        => PositionToPixelAtFactor(dip, FactorOf(widget));

    internal static int PositionToPixelAtFactor(double dip, double factor)
    {
        var pixels = Math.Round(dip * factor);
        if (double.IsNaN(pixels)) return 0;
        if (pixels <= int.MinValue) return int.MinValue;
        if (pixels >= int.MaxValue) return int.MaxValue;
        return (int)pixels;
    }

    /// <summary>GTK 应用像素 → DIP。</summary>
    public static double ToDip(int appPixels, Widget? widget)
        => appPixels / FactorOf(widget);

    /// <summary>
    /// 丢弃 monitor 缓存。
    /// 由 scale 变化的那一侧（<c>WindowHandler.TrackScale</c>）调用 —— 那时
    /// <c>gtkScale</c> 已经变了，缓存里的因子必然过期。
    /// </summary>
    public static void Invalidate()
    {
        lock (Gate) { _rows = null; }
    }

    // ────────────────────────────────────────────────────────────────

    sealed class MonitorRow
    {
        public int GtkScale = 1;
        public double OsScale = 1.0;
        public double Factor => OsScale / Math.Max(1, GtkScale);

        /// <summary>物理像素矩形（用于与 Win32 的 rcMonitor 匹配）。</summary>
        public int X, Y, W, H;
    }

    /// <summary>
    /// 取某个 GDK monitor 的 <c>osScale</c>。<c>Displays</c> 需要它 —— 那边也是"一块屏一块屏
    /// 地问"，而不是"某个控件所在的屏"。
    /// </summary>
    internal static double OsScaleOfMonitor(IntPtr handle)
        => OsScaleOfMonitor(GtkNative.GdkMonitor.Wrap(handle));

    internal static double OsScaleOfMonitor(GtkNative.GdkMonitor? monitor)
        => Match(Rows(), monitor)?.OsScale ?? 1.0;

    // ────────────────────────────────────────────────────────────────

    static MonitorRow? RowOf(Widget? widget)
    {
        var rows = Rows();
        if (rows is null || rows.Length == 0) return null;

        // ① 先按 widget 自己的 ScaleFactor 筛候选。
        //
        //    GTK 保证 Widget.ScaleFactor 就是"它所在那块屏"的 scale，而且它比
        //    GetMonitorAtWindow **及时**：跨屏那一瞬间后者常常还指着旧屏 ——
        //    实测（150% → 225%）跳档后 200ms 去问，GetMonitorAtWindow 仍返回主屏，
        //    于是因子继续用 1.5，窗口被撑成 1.5 倍。用 ScaleFactor 则立刻拿到 2。
        int wsf = 0;
        try { wsf = widget is null ? 0 : GtkNative.Abi.gtk_widget_get_scale_factor(widget.Handle); } catch { }

        if (wsf > 0)
        {
            MonitorRow? first = null;
            int count = 0;
            foreach (var r in rows)
            {
                if (r.GtkScale != wsf) continue;
                first ??= r;
                count++;
            }

            if (count == 1) return first;

            // 多块屏的 scale 相同（例如两块都是 150%）—— 此时才需要几何来定夺。
            if (count > 1)
            {
                var byGeo = MatchScaled(rows, MonitorOf(widget), wsf);
                if (byGeo is not null) return byGeo;
                return first;
            }
        }

        // ② widget 还没 realize（ScaleFactor 拿不到）：退回几何匹配。
        var row = Match(rows, MonitorOf(widget));
        if (row is not null) return row;

        // ③ 都不行：退到主屏那一行，至少不会拿到离谱的值。
        foreach (var r in rows)
            if (r.X == 0 && r.Y == 0) return r;
        return rows[0];
    }

    /// <summary>
    /// 在"scale 相同的候选行"里按几何挑一个。
    /// 只在多块屏 scale 撞车时才用得到 —— 单块屏命中时根本不会走到这里。
    /// </summary>
    static MonitorRow? MatchScaled(MonitorRow[] rows, GtkNative.GdkMonitor? monitor, int gtkScale)
    {
        if (monitor is null) return null;
        var geo = monitor.Geometry;
        foreach (var r in rows)
            if (r.GtkScale == gtkScale && r.X == geo.X * gtkScale && r.Y == geo.Y * gtkScale) return r;
        return null;
    }

    /// <summary>
    /// 在缓存里找某个 GDK monitor 对应的行。
    /// 缓存就是按 GDK 的 monitor 顺序建的，所以按"物理原点 + scale"匹配即可 ——
    /// GDK 的 monitor 顺序在一轮内是稳定的。
    /// </summary>
    static MonitorRow? Match(MonitorRow[]? rows, GtkNative.GdkMonitor? monitor)
    {
        if (rows is null || monitor is null) return null;
        var geo = monitor.Geometry;
        int sf = Math.Max(1, monitor.ScaleFactor);
        foreach (var r in rows)
            if (r.GtkScale == sf && r.X == geo.X * sf && r.Y == geo.Y * sf) return r;
        return null;
    }

    static GtkNative.GdkMonitor? MonitorOf(Widget? widget)
    {
        if (widget is null) return null;
        try
        {
            var display = GtkNative.GdkDisplay.Default;
            if (display is null) return null;

            // widget 还没 realize 时没有自己的 GdkWindow；此时用主屏。
            // 这不是"猜"：主屏正是 GTK 在拿不到窗口时自己会用的那个（gtk_widget_get_scale_factor 同理）。
            var win = GtkNative.Abi.gtk_widget_get_window(widget.Handle);
            return win == IntPtr.Zero ? display.PrimaryMonitor : display.GetMonitorAtWindow(win) ?? display.PrimaryMonitor;
        }
        catch
        {
            // GDK 未初始化 / 已释放：静默退化为"不换算"。
            // 这里宁可少换算一次，也不能让布局因为查询失败而崩。
            return null;
        }
    }

    static MonitorRow[]? Rows()
    {
        // 非 Windows：osScale 恒等于 gtkScale，因子恒为 1 —— 一张空表就等价于"全 1"。
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return null;

        lock (Gate)
        {
            var now = DateTime.UtcNow.Ticks;
            if (_rows is not null && now - _stamp < CacheTicks) return _rows;

            var rows = Build();
            if (rows.Length > 0) { _rows = rows; _stamp = now; }
            return _rows ?? rows;
        }
    }

    static MonitorRow[] Build()
    {
        var win32 = Native.Monitors();
        if (win32.Count == 0) return Array.Empty<MonitorRow>();

        GtkNative.GdkDisplay? display;
        try { display = GtkNative.GdkDisplay.Default; }
        catch { return Array.Empty<MonitorRow>(); }
        if (display is null) return Array.Empty<MonitorRow>();

        int n;
        try { n = display.NMonitors; }
        catch { return Array.Empty<MonitorRow>(); }

        var rows = new List<MonitorRow>(n);
        for (int i = 0; i < n; i++)
        {
            GtkNative.GdkMonitor? m;
            try { m = display.GetMonitor(i); } catch { continue; }
            if (m is null) continue;

            var geo = m.Geometry;
            int sf = Math.Max(1, m.ScaleFactor);

            // ⚠️ GDK 的 monitor geometry 是【应用像素】，乘上该屏自己的 scaleFactor 才是物理像素。
            // 探针实测（本机 150% 主屏 + 225% 副屏）：
            //   GTK #1 报 (1280,0) 1920x1080 scale=2  ⇒  物理 (2560,0) 3840x2160
            //   Win32 #1 报 rc=(2560,0) 3840x2160     —— 逐字段相等。
            // 不乘这一步，两块屏的中心点会同时落进主屏，副屏的因子就算成错的。
            var px = geo.X * sf;
            var py = geo.Y * sf;
            var pw = geo.Width * sf;
            var ph = geo.Height * sf;

            var row = new MonitorRow
            {
                GtkScale = sf,
                X = px, Y = py, W = pw, H = ph,
            };

            double cx = px + pw / 2.0, cy = py + ph / 2.0;
            foreach (var w in win32)
            {
                if (cx >= w.X && cx < w.X + w.W && cy >= w.Y && cy < w.Y + w.H)
                {
                    row.OsScale = w.DpiX / 96.0;
                    break;
                }
            }
            // 没匹配上就保持 OsScale = 1 —— 与"查不到"的语义一致：不换算，而不是猜一个。
            rows.Add(row);
        }

        return rows.ToArray();
    }

    // ────────────────────────────────────────────────────────────────

    static class Native
    {
        internal sealed record WinMonitor(int X, int Y, int W, int H, int DpiX, int DpiY);

        [DllImport("shcore.dll")]
        static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

        [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr GdkWin32WindowGetHandle(IntPtr gdkWindow);

        [DllImport("user32.dll")]
        static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        internal static double OsScaleOfSystem()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                return dpi > 0 ? dpi / 96.0 : 0;
            }
            catch (DllNotFoundException) { return 0; }
            catch (EntryPointNotFoundException) { return 0; }
        }

        internal static double OsScaleOfWindow(Widget widget)
        {
            try
            {
                // Read DPI from an existing native ancestor. gdk_win32_window_get_handle
                // implicitly calls ensure_native for client-side GdkWindows; a DPI query
                // must not create child HWNDs and break transparent GTK overlay drawing.
                for (var current = widget.Handle; current != IntPtr.Zero; current = GtkNative.Abi.gtk_widget_get_parent(current))
                {
                    var gdkWindow = GtkNative.Abi.gtk_widget_get_window(current);
                    if (gdkWindow == IntPtr.Zero || GtkNative.Abi.gdk_window_has_native(gdkWindow) == 0) continue;
                    var hwnd = GdkWin32WindowGetHandle(gdkWindow);
                    if (hwnd == IntPtr.Zero) continue;
                    uint dpi = GetDpiForWindow(hwnd);
                    if (dpi > 0) return dpi / 96.0;
                }
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            catch (ObjectDisposedException) { }
            return 0;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, EnumProc lpfnEnum, IntPtr dwData);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        delegate bool EnumProc(IntPtr hMonitor, IntPtr hdcMonitor, IntPtr lprcMonitor, IntPtr dwData);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        internal static List<WinMonitor> Monitors()
        {
            var list = new List<WinMonitor>();

            // 委托必须拴在局部变量上：P/Invoke 期间如果只有非托管侧持有它，
            // GC 可能在枚举途中把委托收走（表现为枚举静默返回空）。
            EnumProc cb = (hMon, _, _, _) =>
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (!GetMonitorInfo(hMon, ref mi)) return true;

                GetDpiForMonitor(hMon, 0, out var dx, out var dy);   // MDT_EFFECTIVE_DPI
                list.Add(new WinMonitor(
                    mi.rcMonitor.Left, mi.rcMonitor.Top,
                    mi.rcMonitor.Right - mi.rcMonitor.Left,
                    mi.rcMonitor.Bottom - mi.rcMonitor.Top,
                    (int)dx, (int)dy));
                return true;
            };

            try { EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, cb, IntPtr.Zero); }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }

            return list;
        }
    }
}
