using System.Globalization;
using AppKit;
using CoreGraphics;
using Foundation;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// macOS 桥的显示器枚举与换算 —— 把 <see cref="NSScreen"/>（AppKit 原生，points）
/// 翻译成 Core 的 <see cref="Display"/>（逻辑像素）。
///
/// <para>
/// <b>本桥是八个平台里"几何最容易写错"的一个，原因是坐标系方向不同</b>：
/// AppKit 的屏幕坐标系是<b>原点在主屏左下角、Y 轴向上</b>（与 Core 约定的
/// "原点在虚拟桌面左上角、Y 轴向下"相反）。所以每一条 Y 都要翻：
/// <c>logicalY = 最高的那条上边 − (frame.Y + frame.Height)</c>。
/// 翻完之后主屏的上边落在 0，位于主屏<b>下方</b>的屏拿到<b>正</b>的 Y ——
/// 这正是 Core 约定的样子。只翻符号不平移（<c>−frame.Y</c>）是错的：
/// 那会把主屏上边放到 <c>−frame.Height</c>，整个虚拟桌面飘到负半轴。
/// </para>
///
/// <para>
/// <b>单位是 points，而 points 就是 Core 的逻辑像素</b>（与 iOS 同族，
/// 见第十一节单位模型）⇒ 拿到 <see cref="NSScreen.Frame"/> 直接除
/// <see cref="NSScreen.BackingScaleFactor"/> 得到物理像素；反过来，
/// <b>本桥不需要把几何换算成逻辑</b> —— 原生值已经是逻辑值。
/// 这与 WinForms / Android 那两个"原生给物理像素、要除密度"的桥正好相反。
/// </para>
///
/// <para>
/// <b>工作区报得出</b>：<see cref="NSScreen.VisibleFrame"/> 已经扣掉了菜单栏与 Dock，
/// 这正是 <see cref="Display.WorkArea"/> 的语义，所以本桥<b>不</b>返回 <c>null</c>
/// （与 GTK4 / iOS / Android 那几个"报不出"的桥相反）。
/// </para>
///
/// <para>
/// <b>拿不到的东西如实留空</b>：刷新率在 AppKit 上没有公开入口
/// （要下到 <c>CGDisplayMode</c> 那一层，属于 Quartz 而非 AppKit），
/// 所以 <see cref="Display.RefreshRateHz"/> 恒为 <c>null</c> ——
/// 编一个 60 出来会让"这块屏真在 120Hz 上"这件事永远无法被发现。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>
    /// 枚举全部屏幕。
    ///
    /// <para>
    /// <b>不需要窗口</b>：每块屏的几何与密度都问屏自己，与窗口无关。
    /// </para>
    ///
    /// <para>
    /// <c>NSScreen.Screens</c> 为空（无显示器的极端场景）时返回空列表，不抛 ——
    /// 与 <see cref="IDisplayProvider.GetAllDisplays"/> 的"报不出来就给空"一致。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var screens = NSScreen.Screens;
        if (screens is null || screens.Length == 0) return Array.Empty<Display>();

        var topMost = TopMost();

        var result = new List<Display>(screens.Length);
        for (int i = 0; i < screens.Length; i++)
            result.Add(FromScreen(screens[i], i, topMost));

        return result;
    }

    /// <summary>
    /// 把一块 <see cref="NSScreen"/> 翻译成 <see cref="Display"/>。
    /// <paramref name="topMost"/> 是 <see cref="All"/> 算好的翻 Y 基准；
    /// 单独调用（如窗口侧"我在哪块屏"）时同样要先算出它，否则 Y 会飘。
    /// </summary>
    public static Display FromScreen(NSScreen screen, int index, double topMost)
    {
        // 原生值已经是 points（= 逻辑像素），所以只有"物理 = 逻辑 × 密度"这个方向需要算，
        // 几何本身原样用。
        var density = (float)(screen.BackingScaleFactor <= 0 ? 1.0 : screen.BackingScaleFactor);

        return new Display(
            id: IdOf(screen, index),
            // ⚠️ 主屏是 Screens[0]，不是 NSScreen.MainScreen —— 后者是"当前持有键盘焦点的
            // 那块屏"（窗口拖到副屏上它就跟着变），把它当主屏会让主屏标记在多屏间漂移。
            isPrimary: index == 0,
            bounds: ToLogical(screen.Frame, topMost),
            workArea: ToLogical(screen.VisibleFrame, topMost),
            density: density,
            name: NameOf(screen));
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <see cref="NSWindow.Screen"/> ——
    /// 平台自己的命中测试（跨屏窗口按"占得最多的那块"裁决），
    /// 比"枚举全部再用矩形求交"更接近系统的口径。
    ///
    /// <para>
    /// <b>这是屏幕能力里唯一需要窗口的一项</b>，所以它留在
    /// <see cref="IWindow.GetCurrentDisplay"/> 那条通道上，不在服务上。
    /// 窗口尚未上屏时 <c>Screen</c> 为 <c>null</c> ⇒ 返回 <c>null</c>（不拿主屏顶替 ——
    /// "不知道在哪块屏"和"在主屏"是两件事）。
    /// </para>
    /// </summary>
    public static Display? Current(NSWindow? window)
    {
        var screen = window?.Screen;
        if (screen is null) return null;

        // 翻 Y 的基准要现算（与 All() 里同一个算法）：只翻译这一块屏也要用它，
        // 否则这一块的 Y 与其它屏不在同一坐标系里。
        return FromScreen(screen, IndexOf(screen), TopMost());
    }

    /// <summary>该屏在 <see cref="NSScreen.Screens"/> 里的下标；找不到时按主屏处理。</summary>
    static int IndexOf(NSScreen screen)
    {
        var screens = NSScreen.Screens;
        if (screens is null) return 0;

        for (int i = 0; i < screens.Length; i++)
            if (ReferenceEquals(screens[i], screen)) return i;

        return 0;
    }

    /// <summary>翻 Y 的基准：所有屏里最高的那条上边（原生坐标系里的 max(y + h)）。</summary>
    static double TopMost()
    {
        var screens = NSScreen.Screens;
        if (screens is null) return 0;

        double topMost = 0;
        foreach (var s in screens) topMost = Math.Max(topMost, s.Frame.Y + s.Frame.Height);
        return topMost;
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上。在逻辑空间里直接做矩形包含判断，不做坐标换算 ——
    /// 调用方是在 <see cref="Display.Bounds"/> 那个坐标系里给的点，同口径才自洽。
    ///
    /// <para>
    /// ⚠️ 各屏密度不同时逻辑矩形可能<b>重叠或留缝</b>（见 <see cref="Display"/> 里那条
    /// "逻辑坐标系不是刚性的"）：重叠处返回先枚举到的那块，留缝处返回 <c>null</c>。
    /// macOS 上外接屏与主屏密度不同的情况很常见（Retina + 普通屏）。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        foreach (var d in All())
            if (d.Bounds.Contains(logicalX, logicalY)) return d;

        return null;
    }

    /// <summary>
    /// 稳定标识：<c>CGDirectDisplayID</c>（<c>DeviceDescription</c> 里的 <c>NSScreenNumber</c>）。
    /// 它是系统级的显示器编号，跨会话稳定 —— 比下标可靠（下标在插拔显示器后会错位）。
    /// 取不到时退化成下标，那只是最后手段。
    /// </summary>
    static string IdOf(NSScreen screen, int index)
    {
        var number = screen.DeviceDescription?.ValueForKey(ScreenNumberKey) as NSNumber;
        if (number is not null)
            return number.UInt32Value.ToString(CultureInfo.InvariantCulture);

        return index.ToString(CultureInfo.InvariantCulture);
    }

    static readonly NSString ScreenNumberKey = new("NSScreenNumber");

    /// <summary>
    /// 人类可读名称（"DELL U2720Q" 之类，系统设置里显示的那一个）。
    /// 取不到（旧系统 / 虚拟显示器）时给 <c>null</c>，不要拿 Id 顶替 ——
    /// Id 是给人**比较**用的，Name 是给人**看**用的。
    /// </summary>
    static string? NameOf(NSScreen screen)
    {
        var name = screen.LocalizedName;
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>原生矩形（左下角原点、Y 向上）→ Core 的逻辑矩形（左上角原点、Y 向下）。</summary>
    static Rect ToLogical(CGRect frame, double topMost) =>
        new(frame.X, topMost - (frame.Y + frame.Height), frame.Width, frame.Height);
}
