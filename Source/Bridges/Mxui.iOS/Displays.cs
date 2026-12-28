using System.Globalization;
using CoreGraphics;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的显示器枚举与换算 —— 把 <see cref="UIScreen"/>（UIKit 原生，points）
/// 翻译成 Core 的 <see cref="Display"/>（逻辑像素）。
///
/// <para>
/// <b>单位是 points，而 points 就是 Core 的逻辑像素</b> ⇒ 与 macOS 同族，
/// 拿到 <see cref="UIScreen.Bounds"/> 直接用，<b>不需要</b>像 WinForms / Android 那样除密度。
/// </para>
///
/// <para>
/// <b>屏幕坐标系与 Core 一致（原点左上、Y 向下）</b>，所以不存在 macOS 那种翻 Y 的问题 ——
/// 这是两个 AppKit/UIKit 系平台唯一的一处方向差异，别把 macOS 那套翻 Y 搬过来。
/// </para>
///
/// <para>
/// <b>绝大多数情况下这里只有一块屏</b>：<see cref="UIScreen.Screens"/> 返回
/// 主屏 + 通过 AirPlay / 外接适配器接上的副屏（iOS 不支持真正的多窗口，
/// 也没有 Windows 那种"虚拟桌面"）。所以：
/// <list type="bullet">
/// <item><b>没有虚拟桌面坐标系</b>：每块屏的 <c>Bounds</c> 原点恒为 <c>(0,0)</c>，
/// 不存在跨屏相对位置 —— "把窗口放到另一块屏上"在 iOS 上本来就不成立（见 <see cref="Display"/> 的注释）。</item>
/// <item><see cref="Display.IsPrimary"/> 用"是否 <see cref="UIScreen.MainScreen"/>"判断，
/// 而不是取下标 0 —— 在 iOS 上这两者恒等，但前者表达的是**语义**而不是**顺序**。</item>
/// </list>
/// </para>
///
/// <para>
/// <b><see cref="Display.WorkArea"/> 恒为 <c>null</c>（如实报不出）</b>：
/// iOS 上"屏上哪块区域可用"这个概念叫 <b>SafeArea</b>，它属于<b>窗口</b>
/// （刘海、圆角、Home Indicator 都是相对某个窗口算的），不是屏的属性。
/// 曾经的 <c>UIScreen.ApplicationFrame</c> 只扣了状态栏，而且已在 iOS 9 被废弃 ——
/// 用一个废弃且口径过时的 API 去冒充"工作区"，会让"躲开 Home Indicator"这类需求
/// 看起来已经解决了。所以这里留 <c>null</c>，需要安全区的应用请用各窗口的 SafeArea。
/// </para>
///
/// <para>
/// <b>Id 用下标</b>：与 macOS 不同，<c>UIScreen</c> 没有公开稳定的显示器编号
/// （AppKit 有 <c>CGDirectDisplayID</c>，UIKit 没有对应物）。主屏恒为 <c>"0"</c>，
/// 副屏按枚举顺序编号 —— 只保证"同一进程内、未插拔时"稳定，与
/// <see cref="Display.Id"/> 的契约一致（不保证跨会话，不要持久化）。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>
    /// 枚举全部屏幕（主屏 + 外接屏）。
    ///
    /// <para>
    /// <c>UIScreen.Screens</c> 为空（极端场景）时返回空列表，不抛 ——
    /// 与 <see cref="IDisplayProvider.GetAllDisplays"/> 的"报不出来就给空"一致。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var screens = UIScreen.Screens;
        if (screens is null || screens.Length == 0) return Array.Empty<Display>();

        var result = new List<Display>(screens.Length);
        for (int i = 0; i < screens.Length; i++)
            result.Add(FromScreen(screens[i], i));

        return result;
    }

    /// <summary>把一块 <see cref="UIScreen"/> 翻译成 <see cref="Display"/>。</summary>
    public static Display FromScreen(UIScreen screen, int index)
    {
        return new Display(
            id: index.ToString(CultureInfo.InvariantCulture),
            isPrimary: ReferenceEquals(screen, UIScreen.MainScreen),
            bounds: ToLogical(screen.Bounds),
            // 工作区报不出（理由见类型注释）：不是"整块屏都可用"，
            // 而是"本平台这个概念挂在窗口上、屏这一层答不了"。
            workArea: null,
            density: DensityOf(screen),
            name: null,
            refreshRateHz: RefreshRateOf(screen));
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <c>UIWindow.WindowScene.Screen</c> ——
    /// 平台自己的归属关系（一个 <c>UIWindowScene</c> 就挂在某块 <c>UIScreen</c> 上），
    /// 比"枚举全部再求交"准。
    ///
    /// <para>
    /// <b>这是屏幕能力里唯一需要窗口的一项</b>，所以它留在
    /// <see cref="IWindow.GetCurrentDisplay"/> 那条通道上，不在服务上。
    /// </para>
    ///
    /// <para>
    /// 窗口还没有 <c>WindowScene</c>（尚未上屏）时退回 <see cref="UIScreen.MainScreen"/> ——
    /// 与 macOS 那侧"返回 null"的选择不同，因为 iOS 的 MainScreen <b>恒存在且是设备自身的屏</b>，
    /// 不存在"不知道在哪块"这种状态（外接屏是额外的，不会成为主屏）。
    /// </para>
    /// </summary>
    public static Display? Current(UIWindow? window)
    {
        var screen = window?.WindowScene?.Screen ?? UIScreen.MainScreen;
        if (screen is null) return null;

        return FromScreen(screen, IndexOf(screen));
    }

    /// <summary>该屏在 <see cref="UIScreen.Screens"/> 里的下标；找不到时按主屏处理。</summary>
    static int IndexOf(UIScreen screen)
    {
        var screens = UIScreen.Screens;
        if (screens is null) return 0;

        for (int i = 0; i < screens.Length; i++)
            if (ReferenceEquals(screens[i], screen)) return i;

        return 0;
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上。
    ///
    /// <para>
    /// ⚠️ <b>多屏时这个判断没有意义，但也无害</b>：iOS 每块屏的 <c>Bounds</c> 原点都是
    /// <c>(0,0)</c>，所以"点落在哪块屏"退化成"落在不在这块屏的范围内" ——
    /// 外接屏与主屏尺寸相同时会命中先枚举到的那块（主屏）。
    /// 这与 <see cref="Display"/> 里"移动端没有虚拟桌面"那条约定是同一件事，
    /// 不是缺陷：在 iOS 上"某个点属于哪块屏"这个问题本来就没有跨屏含义。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        foreach (var d in All())
            if (d.Bounds.Contains(logicalX, logicalY)) return d;

        return null;
    }

    /// <summary>
    /// 用 <see cref="UIScreen.Scale"/> 而不是 <c>NativeScale</c>。
    ///
    /// <para>
    /// 两者在部分机型上不同（iPhone 6 Plus：<c>Scale = 3.0</c>、<c>NativeScale = 2.88</c>，
    /// 渲染先按 3.0 再降采样到物理面板）。取 <c>Scale</c> 有两个理由：
    /// <list type="number">
    /// <item><b>与 <see cref="IWindow.GetDisplayDensity"/> 同源</b>：那是窗口侧已经落地的值，
    /// 走 <c>TraitCollection.DisplayScale</c>（= <c>Scale</c>）。若这里报 <c>NativeScale</c>，
    /// <c>window.GetCurrentDisplay()?.Density</c> 与 <c>window.GetDisplayDensity()</c>
    /// 会在同一块屏上给出两个不同的数 —— 正是 2026-09-15 修掉过的"主屏 vs 窗口所在屏"那种分裂。</item>
    /// <item><b>它是 UIKit 坐标空间的换算因子</b>：本桥把 points 当逻辑像素原样透传，
    /// 那么"逻辑 → 设备像素"的因子就应当是 UIKit 自己渲染时用的那个。</item>
    /// </list>
    /// </para>
    /// </summary>
    static float DensityOf(UIScreen screen)
    {
        var scale = (double)screen.Scale;
        return (float)(scale <= 0 ? 1.0 : scale);
    }

    /// <summary>
    /// 刷新率（Hz）。<c>MaximumFramesPerSecond</c> 是 ProMotion 屏能跑到的上限
    /// （120Hz 机型给 120，普通屏给 60）；取不到 / 为 0 时给 <c>null</c>。
    ///
    /// <para>
    /// 注意这是"上限"不是"当前"：系统会按内容降频。要"当前刷新率"得用
    /// <c>CADisplayLink</c> 自己算，那是采集而不是查询，不属于本服务。
    /// </para>
    /// </summary>
    static double? RefreshRateOf(UIScreen screen)
    {
        var rate = (double)screen.MaximumFramesPerSecond;
        return rate > 0 ? rate : null;
    }

    /// <summary>原生矩形（points）→ Core 的逻辑矩形。iOS 上两者同值同向，直接搬。</summary>
    static Rect ToLogical(CGRect bounds) =>
        new(bounds.X, bounds.Y, bounds.Width, bounds.Height);
}
