namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 桥的显示器枚举与换算 —— 把 GDK 的 <c>Gdk.Monitor</c> 翻译成 Core 的
/// <see cref="Display"/>（逻辑像素 / DIP）。
/// </summary>
///
/// <remarks>
/// <b>本桥要做两步换算，少一步都不对</b>：
/// <code>
///   GDK 报的 geometry 是【应用像素】（每屏自己的 scale）
///        ↓ × gtkScale                  （GDK 只给整数：150% → 1、225% → 2）
///   物理像素                            ← 与 Win32 的 rcMonitor 同一空间
///        ↓ ÷ osScale                   （osScale = deviceDpi / 96，可以是 1.5 / 2.25）
///   DIP                                ← Core 要的东西
/// </code>
/// 探针实测（本机 150% 主屏 + 225% 副屏）：
/// <code>
///   GTK #1 geometry=(1280,0) 1920x1080 scale=2
///        ⇒ 物理 (2560,0) 3840x2160  == Win32 #1 rc=(2560,0) 3840x2160   ✓
///        ⇒ DIP  (1137.8,0) 1706.7x960    （osScale = 2.25）
/// </code>
/// </remarks>
///
/// <remarks>
/// <b>⚠️ 多屏异缩放下，DIP 虚拟桌面不是刚性的</b>：每块屏各除各的 osScale，
/// 所以相邻两块屏的 DIP 矩形会重叠或留缝 —— 这与 WinForms / WinUI 的行为一致，
/// 不是本桥的 bug。别用它做"点落在哪块屏"的精确判定之外的用途。
/// </remarks>
internal static class Displays
{
    /// <summary>枚举全部屏幕。不需要窗口 —— 每块屏的密度是问显示器自己。</summary>
    public static IReadOnlyList<Display> All()
    {
        var display = Native.GdkDisplay.Default;
        if (display is null) return Array.Empty<Display>();

        int n;
        try { n = display.NMonitors; }
        catch { return Array.Empty<Display>(); }

        var result = new List<Display>(n);
        for (int i = 0; i < n; i++)
        {
            Native.GdkMonitor? m;
            try { m = display.GetMonitor(i); } catch { continue; }
            if (m is null) continue;
            result.Add(FromMonitor(m, i));
        }
        return result;
    }

    /// <summary>
    /// 逻辑坐标（DIP）落在哪块屏上。
    ///
    /// <para>
    /// <b>为什么自己算包含、不用 <c>GetMonitorAtPoint</c></b>：那个 API 收的单位是应用像素，
    /// 而"应用像素"在不同屏上 scale 不同 —— 想从 DIP 换算过去就得先知道点在哪块屏，
    /// 成了循环依赖。在 DIP 空间里直接做矩形包含判断没有这个死锁，
    /// 且与其它桥（macOS / iOS / Wasm / Android）的写法一致。
    /// </para>
    ///
    /// <para>
    /// 多屏异缩放时重叠区域按"第一块命中"算（与 WinForms 一致）；
    /// 谁都不包含时返回 <c>null</c> —— 点在虚拟桌面之外是合法的，不是错误。
    /// </para>
    /// </summary>
    public static Display? FromPoint(double x, double y)
    {
        if (double.IsNaN(x) || double.IsNaN(y)) return null;

        var all = All();
        foreach (var d in all)
        {
            var b = d.Bounds;
            if (x >= b.X && x < b.X + b.Width && y >= b.Y && y < b.Y + b.Height) return d;
        }
        return null;
    }

    /// <summary>
    /// 某个窗口当前所在的屏幕。
    ///
    /// <para>
    /// 这是八个桥里唯一"跟窗口有关"的一条 —— 枚举与点查询都不需要窗口，
    /// 只有"这个窗口在哪块屏上"需要（GDK 的 <c>GetMonitorAtWindow</c> 也得给它一个 GdkWindow）。
    /// </para>
    ///
    /// <para>
    /// 窗口还没 realize（<c>Widget.Window</c> 为 null）时用主屏 ——
    /// 那正是 GDK 自己在拿不到窗口时会用的那块。
    /// </para>
    /// </summary>
    internal static Display? CurrentFor(Native.Gtk.Widget? window)
    {
        var display = Native.GdkDisplay.Default;
        if (display is null) return null;

        Native.GdkMonitor? target;
        try
        {
            var gdkWindow = window == null ? IntPtr.Zero : Native.Abi.gtk_widget_get_window(window.Handle);
            target = gdkWindow != IntPtr.Zero
                ? display.GetMonitorAtWindow(gdkWindow)
                : display.PrimaryMonitor;
        }
        catch { target = null; }
        target ??= display.PrimaryMonitor;
        if (target is null) return null;

        return FromMonitor(target, IndexOf(display, target));
    }

    /// <summary>
    /// 反查 monitor 的序号 —— <see cref="FromMonitor"/> 的 id 需要一个稳定的下标。
    /// 旧版 GdkSharp 每次 <c>GetMonitor</c> 都可能给出新的包装对象，不能比引用，只能比几何。
    /// </summary>
    static int IndexOf(Native.GdkDisplay display, Native.GdkMonitor target)
    {
        var geo = target.Geometry;
        int sf = target.ScaleFactor;
        int n;
        try { n = display.NMonitors; } catch { return 0; }

        for (int i = 0; i < n; i++)
        {
            Native.GdkMonitor? m;
            try { m = display.GetMonitor(i); } catch { continue; }
            if (m is null) continue;
            var g = m.Geometry;
            if (g.X == geo.X && g.Y == geo.Y && g.Width == geo.Width && g.Height == geo.Height
                && m.ScaleFactor == sf) return i;
        }
        return 0;
    }

    static Display FromMonitor(Native.GdkMonitor m, int index)
    {
        var geo = m.Geometry;
        int gtkScale = Math.Max(1, m.ScaleFactor);
        double osScale = Dpi.OsScaleOfMonitor(m);

        // 应用像素 → 物理 → DIP。一步都不能省：省掉 ×gtkScale 就把副屏算成一半宽，
        // 省掉 ÷osScale 就得到"设备像素当 DIP 用"（比真实值小 1/3）。
        double dip(double appPixels) => appPixels * gtkScale / osScale;

        var bounds = new Rect(dip(geo.X), dip(geo.Y), dip(geo.Width), dip(geo.Height));

        // GTK3 报得出工作区（gdk_monitor_get_workarea）。GTK4 把它删了 —— 那边只能留 null。
        Rect? workArea = null;
        try
        {
            var wa = m.Workarea;
            if (wa.Width > 0 && wa.Height > 0)
                workArea = new Rect(dip(wa.X), dip(wa.Y), dip(wa.Width), dip(wa.Height));
        }
        catch { /* 报不出就留 null —— 与"平台没有这个概念"同一姿态 */ }

        // GDK 的 refresh-rate 单位是毫赫兹（milli-Hertz），不是赫兹。
        double? hz = null;
        try
        {
            int milli = m.RefreshRate;
            if (milli > 0) hz = milli / 1000.0;
        }
        catch { /* 同上 */ }

        // Id 用序号：GDK3 没有跨会话稳定的显示器标识（那要 gdk_win32 私有 API）。
        // 序号在一轮枚举内稳定，够"分辨哪块屏"用；别拿它做持久化配置的主键。
        return new Display(
            id: index.ToString(System.Globalization.CultureInfo.InvariantCulture),
            isPrimary: m.IsPrimary,
            bounds: bounds,
            workArea: workArea,
            density: (float)osScale,
            name: NameOf(m),
            refreshRateHz: hz);
    }

    static string? NameOf(Native.GdkMonitor m)
    {
        string? manufacturer = null, model = null;
        try { manufacturer = m.Manufacturer; } catch { }
        try { model = m.Model; } catch { }

        // 两个都常常是空串（尤其 Windows 后端），拼一个 "Manufacturer Model" 出来
        // 大部分时候会得到 " " —— 那不如老实返回 null。
        var parts = new[] { manufacturer, model }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToArray();
        return parts.Length == 0 ? null : string.Join(" ", parts);
    }
}
