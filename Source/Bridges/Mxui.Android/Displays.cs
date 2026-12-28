using System.Globalization;
using Android.Util;
using AContext = Android.Content.Context;
using ADisplay = Android.Views.Display;
using ADisplayManager = Android.Hardware.Display.DisplayManager;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的显示器枚举与换算 —— 把 <see cref="ADisplay"/>（Android 原生）
/// 翻译成 Core 的 <see cref="Display"/>（逻辑像素 / dp）。
///
/// <para>
/// <b>单位：原生给的是物理像素，必须除以该屏自己的密度</b>（与 WinForms 同族，
/// 见第十一节单位模型）。这里用 <c>GetRealMetrics</c> 而不是 <c>GetMetrics</c>：
/// 后者<b>不含</b>系统装饰（导航栏 / 状态栏）占用的区域，会把"屏有多大"报小一圈。
/// 换算统一走 <see cref="Dpi"/>（<c>Math.Round</c> 不截断）——
/// 本桥里所有 dp↔px 的出口都必须是同一个，否则两个来源会互相覆盖（第七节陷阱 2）。
/// </para>
///
/// <para>
/// <b>没有虚拟桌面坐标系</b>：Android 不告诉应用各显示器的相对摆放
/// （外接屏通过 <c>DisplayManager</c> 报出来，但没有位置信息），
/// 所以每块屏的 <c>Bounds</c> 原点恒为 <c>(0,0)</c> ——
/// 与 <see cref="Display"/> 里"移动端没有虚拟桌面概念"那条约定一致。
/// 推论：<b>"把窗口放到另一块屏上"在 Android 上不成立</b>，别写依赖跨屏相对位置的代码。
/// </para>
///
/// <para>
/// <b><see cref="Display.WorkArea"/> 恒为 <c>null</c>（如实报不出）</b>：
/// Android 上"屏上哪块区域可用"要按 <c>WindowInsets</c>（系统栏）算，而 Insets 是
/// <b>窗口</b>的属性 —— 本服务是应用级、没有窗口，拿不到也就无从计算。
/// 用 <c>Resources.DisplayMetrics</c> 顶替是不行的：那是"整屏"口径，
/// 把"不知道"伪装成"整块屏都可用"会让"躲开导航栏"这类需求看起来已经解决了。
/// 需要工作区的应用请查自己那扇窗口的 Insets。
/// </para>
///
/// <para>
/// <b>多屏只在外接场景出现</b>：<see cref="ADisplayManager.GetDisplays()"/> 返回
/// 主屏 + 通过 <c>Presentation</c> 接上的外接屏（有线投屏 / 无线显示）。
/// 主屏判据是 <see cref="ADisplay.DefaultDisplay"/>（值 0），不是"下标 0"。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>
    /// 枚举全部屏幕。
    ///
    /// <para>
    /// 拿不到 <see cref="ADisplayManager"/>（还没有 Activity / 系统服务解析失败）时返回
    /// 空列表，不抛 —— 与 <see cref="IDisplayProvider.GetAllDisplays"/> 的
    /// "报不出来就给空"一致。屏幕查询在任何平台都必须可失败。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var manager = Manager();
        if (manager is null) return Array.Empty<Display>();

        ADisplay[]? raw;
        try
        {
            raw = manager.GetDisplays();
        }
        catch
        {
            // 某些定制 ROM 在这条调用上会抛（远程显示 / 虚拟显示环境）。
            return Array.Empty<Display>();
        }

        if (raw is null || raw.Length == 0) return Array.Empty<Display>();

        var result = new List<Display>(raw.Length);
        foreach (var d in raw)
        {
            var mapped = FromDisplay(d);
            if (mapped is not null) result.Add(mapped);
        }

        return result;
    }

    /// <summary>
    /// 把一块 <see cref="ADisplay"/> 翻译成 <see cref="Display"/>。
    /// 拿不到度量（<c>GetRealMetrics</c> 失败）时返回 <c>null</c> —— 那块屏这一轮报不出来。
    /// </summary>
    public static Display? FromDisplay(ADisplay? display)
    {
        if (display is null) return null;

        var metrics = new DisplayMetrics();
        try
        {
            // CA1422：GetRealMetrics 在 API 31 被标记废弃。官方替代品是
            // WindowMetrics#getBounds() —— 但那是**窗口**的口径（要一扇窗口、且是多窗口模式下
            // 的应用可用区），而本服务是应用级、没有窗口，问的恰恰是"**这块屏**真实有多大"。
            // 屏尺寸这条问法在没有窗口的前提下只有这一个入口，所以保留并局部压制该告警。
#pragma warning disable CA1422 // 类型或成员已过时
            display.GetRealMetrics(metrics);
#pragma warning restore CA1422
        }
        catch
        {
            return null;
        }

        var density = metrics.Density;
        if (density <= 0) density = 1f;

        // 原生是物理像素 → 逻辑要除以**这块屏自己**的密度（不是主屏的、也不是窗口的）。
        var width = Dpi.ToDp(metrics.WidthPixels, density);
        var height = Dpi.ToDp(metrics.HeightPixels, density);

        var id = display.DisplayId;

        return new Display(
            id: id.ToString(CultureInfo.InvariantCulture),
            isPrimary: id == ADisplay.DefaultDisplay,
            // 无虚拟桌面 ⇒ 原点恒为 (0,0)（理由见类型注释）。
            bounds: new Rect(0, 0, width, height),
            workArea: null,
            density: density,
            name: NameOf(display),
            refreshRateHz: RefreshRateOf(display));
    }

    /// <summary>
    /// 本窗口所在的那块屏。
    ///
    /// <para>
    /// <b>本平台不查窗口，查默认屏</b>：Android 没有"某扇窗口在哪块屏"的公开查询
    /// （<c>WindowManager.DefaultDisplay</c> 自 API 30 起已被标记废弃，
    /// 替代品 <c>WindowMetrics</c> 是"应用可用区"口径，不是"屏"的口径）。
    /// 而应用默认就跑在 <see cref="ADisplay.DefaultDisplay"/> 上
    /// （把内容投到外接屏走的是 <c>Presentation</c>，那是另一条专用 API、不走本窗口），
    /// 所以这里直接问 <c>DisplayManager.GetDisplay(DefaultDisplay)</c> ——
    /// 不用废弃 API，也拿到的是同一个对象。
    /// </para>
    /// </summary>
    public static Display? Current()
    {
        var manager = Manager();
        if (manager is null) return null;

        try
        {
            return FromDisplay(manager.GetDisplay(ADisplay.DefaultDisplay));
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上。
    ///
    /// <para>
    /// ⚠️ <b>多屏时这个判断退化了</b>：每块屏的 <c>Bounds</c> 原点都是 <c>(0,0)</c>
    /// （没有虚拟桌面），所以外接屏与主屏尺寸相同时将命中先枚举到的那块（主屏）。
    /// 这与 <see cref="Display"/> 里"移动端没有虚拟桌面"是同一件事，不是缺陷 ——
    /// 在 Android 上"某个点属于哪块屏"本来就没有跨屏含义。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        foreach (var d in All())
            if (d.Bounds.Contains(logicalX, logicalY)) return d;

        return null;
    }

    /// <summary>
    /// 系统级 <c>DisplayManager</c>。<b>必须把实例留着</b> ——
    /// 注销监听器要用同一个实例（见 <c>DisplayProvider</c>）。
    /// </summary>
    internal static ADisplayManager? Manager()
    {
        var context = ContextOf();
        if (context is null) return null;

        try
        {
            return context.GetSystemService(AContext.DisplayService) as ADisplayManager;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 取上下文：优先当前 Activity，退化到 <c>Application.Context</c>。
    /// 后者在 Activity 还没起来时（本服务可能在 <c>Build()</c> 阶段就被问）仍然有效。
    /// </summary>
    static AContext? ContextOf() =>
        // ⚠️ 必须写 global:: —— 本文件在 MicroSugar.Mxui.Android 命名空间里，
        // 裸写 Android.App 会被解析成 MicroSugar.Mxui.Android.App。
        AndroidContext.CurrentActivity as AContext ?? global::Android.App.Application.Context;

    /// <summary>人类可读名称。取不到（部分 ROM 给空串）时给 <c>null</c>，不拿 Id 顶替。</summary>
    static string? NameOf(ADisplay display)
    {
        var name = display.Name;
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>
    /// 刷新率（Hz）。<c>Display.RefreshRate</c> 是"当前"名义刷新率，
    /// 部分设备报 0（虚拟显示 / 某些 ROM）⇒ 那时给 <c>null</c> 而不是 0 ——
    /// 0Hz 是一块不存在的屏。
    /// </summary>
    static double? RefreshRateOf(ADisplay display)
    {
        var rate = display.RefreshRate;
        return rate > 0 ? rate : null;
    }
}
