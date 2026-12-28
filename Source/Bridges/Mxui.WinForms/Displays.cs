
namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的显示器枚举与换算 —— 把 <see cref="Screen"/>（WinForms 原生）翻译成 Core 的
/// <see cref="Display"/>（逻辑像素）。
///
/// <para>
/// <b>命名上曾经有过一处坑，改名后消失了</b>：Core 的类型原本叫 <c>Screen</c>，
/// 而本桥命名空间 <c>MicroSugar.Mxui.WinForms</c> 嵌套在 <c>MicroSugar.Mxui</c> 之内，
/// 按 C# 名称查找规则外围命名空间的类型<b>先于</b> <c>using</c> 引入的类型被找到 ——
/// 于是 Core 的 <c>Screen</c> 会<b>遮蔽</b> <c>System.Windows.Forms.Screen</c>
/// （不是二义性错误，是静默地选错），本文件当时必须写别名。
/// <b>2026-09-16 改名为 <see cref="Display"/> 后两个名字不再冲突，别名已删除</b> ——
/// 本文件里的 <see cref="Screen"/> 现在就是 WinForms 原生的那个。
/// </para>
///
/// <para>
/// <b>本桥的两件事，都因为 WinForms 自己的 API 缺口而必须自己做</b>：
/// <list type="number">
/// <item><b>每块屏的 DPI</b>：<see cref="Screen"/> <b>不提供 DPI</b>，
/// 但几何换算成逻辑像素必须要它 ⇒ 用 <c>MonitorFromPoint</c> 把 <see cref="Screen"/>
/// 换成 <c>HMONITOR</c>，再问 <c>GetDpiForMonitor</c>（见 <see cref="ShcoreInterop"/>）。</item>
/// <item><b>单位</b>：<see cref="Screen.Bounds"/> / <see cref="Screen.WorkingArea"/> 是
/// <b>物理像素</b>，必须除以该屏自己的密度（<see cref="Dpi.BaseDpi"/> 那一套）。
/// 注意<b>不是</b>窗口的密度 —— 窗口在哪块屏上，与"这块屏多大"是两个问题。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>拿不到的东西如实留空，不要编</b>：WinForms 的 <see cref="Screen"/> 既没有刷新率、
/// 也没有人类可读的显示器名称（要 <c>EnumDisplayDevices</c> 才能拿到，那是第三处互操作）。
/// 所以 <see cref="Display.Name"/> 与 <see cref="Display.RefreshRateHz"/> 恒为
/// <c>null</c> —— 这比填一个 <c>"\\.\DISPLAY1"</c> 当"名称"要诚实（那是 Id 不是名称）。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>
    /// 枚举全部屏幕。
    ///
    /// <para>
    /// <b>不需要窗口</b>：每块屏的密度是问显示器自己（<c>GetDpiForMonitor</c>），不是问窗口 ——
    /// 这正是屏幕枚举能做成 <see cref="Display"/> 静态面的原因。所以这里没有"传窗口进来当
    /// DPI 兜底"的参数（旧版有，那时它挂在窗口通道上）。
    /// </para>
    ///
    /// <para>
    /// <c>GetDpiForMonitor</c> 失败时（远程桌面 / 某些虚拟显示驱动）退化为 100% ——
    /// 这是最后手段，没有窗口可问之后只能如此。失败会让那几块屏的几何偏大，
    /// 但不会抛，也不会污染其它屏（每块屏各算各的）。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var screens = Screen.AllScreens;
        var result = new List<Display>(screens.Length);

        foreach (var s in screens) result.Add(FromScreen(s));
        return result;
    }

    /// <summary>把一块 <see cref="Screen"/> 翻译成 <see cref="Display"/>（几何转逻辑像素）。</summary>
    public static Display FromScreen(Screen screen, double fallbackScale = 1.0)
    {
        double scale = ScaleOf(screen, fallbackScale);
        return new Display(
            id: screen.DeviceName,
            isPrimary: screen.Primary,
            bounds: ToLogical(screen.Bounds, scale),
            workArea: ToLogical(screen.WorkingArea, scale),
            density: (float)scale);
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <see cref="Screen.FromControl"/> ——
    /// 平台自己的命中测试（跨屏窗口按"占得最多的那块"裁决），
    /// 比"枚举全部再用矩形求交"更接近系统的口径。
    ///
    /// <para>
    /// <b>这是屏幕能力里唯一需要窗口的一项</b>，所以它留在
    /// <see cref="MicroSugar.Mxui.IWindow.GetCurrentDisplay"/> 那条通道上，不在静态面上。
    /// </para>
    /// </summary>
    public static Display? Current(System.Windows.Forms.Form? form)
    {
        if (form is null || !form.IsHandleCreated) return null;

        return FromScreen(Screen.FromControl(form));
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上。
    ///
    /// <para>
    /// <b>在逻辑空间里直接做矩形包含判断</b>，不做任何坐标换算 —— 因为"这个点"是调用方
    /// 在 <see cref="Display.Bounds"/> 那个坐标系里给的，用同一套矩形判断才是自洽的。
    /// </para>
    ///
    /// <para>
    /// ⚠️ 各屏密度不同时，逻辑矩形可能<b>重叠或留缝</b>（见 <see cref="Display"/> 里
    /// 那条"逻辑坐标系不是刚性的"）—— 重叠处返回先枚举到的那块（<see cref="Screen.AllScreens"/>
    /// 的顺序），留缝处返回 <c>null</c>。同密度的多屏（绝大多数情况）没有这个问题。
    /// 需要"Windows 自己怎么判"时用 <see cref="Screen.FromPoint"/>，
    /// 但那要先把逻辑点用**某个**密度换算成物理点，而跨屏时那个密度本身就是个假设。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        foreach (var s in Screen.AllScreens)
        {
            var screen = FromScreen(s);
            if (screen.Bounds.Contains(logicalX, logicalY)) return screen;
        }

        return null;
    }

    /// <summary>
    /// 该屏的缩放因子。先按屏中心取 <c>HMONITOR</c> 再问 DPI ——
    /// 中心点一定落在该屏内，比用左上角稳（左上角在相邻屏紧贴时可能被
    /// <c>MONITOR_DEFAULTTONEAREST</c> 判给另一块）。
    /// </summary>
    static double ScaleOf(Screen screen, double fallbackScale)
    {
        var b = screen.Bounds;
        var hMonitor = User32Interop.MonitorFromPoint(b.X + (b.Width / 2), b.Y + (b.Height / 2));
        int fallbackDpi = (int)Math.Round(fallbackScale * Dpi.BaseDpi);
        return ShcoreInterop.GetDpi(hMonitor, fallbackDpi) / Dpi.BaseDpi;
    }

    /// <summary>物理矩形 → 逻辑矩形（除以该屏自己的缩放因子，不做四舍五入，保留小数）。</summary>
    static Rect ToLogical(System.Drawing.Rectangle device, double scale) =>
        new(device.X / scale, device.Y / scale, device.Width / scale, device.Height / scale);
}
