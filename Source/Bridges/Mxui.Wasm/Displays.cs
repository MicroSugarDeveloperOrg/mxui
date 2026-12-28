namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// WASM 桥的显示器枚举与换算 —— 把 <c>window.screen</c>（浏览器原生，CSS px）
/// 翻译成 Core 的 <see cref="Display"/>（逻辑像素）。
///
/// <para>
/// <b>只可能有一块屏</b>：浏览器不给多屏信息（<c>window.getScreenDetails</c> 是实验性 API、
/// 要用户授权，不能当基线）。所以本桥恒返回长度为 1 的列表，
/// <see cref="Display.IsPrimary"/> 恒为 <c>true</c>、<c>Bounds</c> 原点恒为 <c>(0,0)</c> ——
/// 与 <see cref="Display"/> 里"移动端与 WASM 没有虚拟桌面概念"那条约定一致。
/// </para>
///
/// <para>
/// <b>单位是 CSS px，而 CSS px 就是 Core 的逻辑像素</b> ⇒ 拿到 <c>screen.width</c> 直接用，
/// 不需要像 WinForms / Android 那样除密度。物理像素 = CSS px × <c>devicePixelRatio</c>。
/// </para>
///
/// <para>
/// <b><see cref="Display.WorkArea"/> 报 <c>availWidth/availHeight</c></b>：
/// 那正是"整块屏减掉 OS 常驻 UI（任务栏 / Dock / 菜单栏）"，与
/// <see cref="Display.WorkArea"/> 的语义逐字对应 —— 所以本桥<b>不是</b>"报不出"的那类。
/// 两个已知偏差（如实记录，不修）：
/// <list type="bullet">
/// <item>它<b>不</b>扣浏览器自己的工具栏（那是浏览器窗口的事，不是屏的事）——
/// "屏上可用区域"的口径本来就是 OS 级，这一点与 WinForms 的 <c>WorkingArea</c> 同口径。</item>
/// <item>部分环境（移动端浏览器、某些无头环境）的 <c>avail*</c> 会等于 <c>width/height</c>，
/// 此时工作区与整块屏重合 —— 无害，但别把它当成"系统一定报了任务栏"。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>拿不到的东西如实留空</b>：<c>screen</c> 既没有刷新率也没有人类可读名称
/// （<c>screen.name</c> 不是标准属性），所以 <see cref="Display.Name"/> 与
/// <see cref="Display.RefreshRateHz"/> 恒为 <c>null</c>。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>本桥恒定的屏标识：只有一块屏，也不存在跨会话稳定的系统编号可取。</summary>
    const string SingleId = "0";

    /// <summary>
    /// 枚举"全部"屏幕（本平台恒为 1 块；取不到时为空列表）。
    ///
    /// <para>
    /// <b>每次都问浏览器</b>，不缓存 —— <c>devicePixelRatio</c> 与 <c>screen</c> 尺寸
    /// 都会随"改系统缩放、把窗口拖到另一块屏、转屏"变化。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var m = ScreenMetrics();
        if (m is null) return Array.Empty<Display>();

        var (width, height, availWidth, availHeight) = m.Value;

        // 宽高为 0 = 浏览器没给（如无 screen 对象的环境）。
        // 返回空列表而不是"一块 0×0 的屏" —— 后者会让调用方以为机器上有块没有面积的显示器。
        if (width <= 0 || height <= 0) return Array.Empty<Display>();

        var density = Density();

        return new[]
        {
            new Display(
                id: SingleId,
                isPrimary: true,
                bounds: new Rect(0, 0, width, height),
                // avail* 为 0（拿不到）时报 null —— "不知道"不能伪装成"整块屏都可用"。
                workArea: availWidth > 0 && availHeight > 0
                    ? new Rect(0, 0, availWidth, availHeight)
                    : null,
                density: density)
        };
    }

    /// <summary>
    /// 本窗口所在的那块屏。
    ///
    /// <para>
    /// <b>本平台不需要真的看窗口</b>：只有一块屏，答案与"枚举的第一块"相同。
    /// 它仍然挂在 <see cref="IWindow.GetCurrentDisplay"/> 上（那是这个能力的窗口侧语义），
    /// 但实现上不必取窗口 —— 浏览器也不给"某个元素在哪块屏"这种查询。
    /// </para>
    /// </summary>
    public static Display? Current()
    {
        var all = All();
        return all.Count > 0 ? all[0] : null;
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上。本平台只有一块屏，所以退化成"落不落在这块屏内"。
    ///
    /// <para>
    /// 点坐标是调用方在 <see cref="Display.Bounds"/> 那个坐标系（原点左上、CSS px）里给的，
    /// 直接做矩形包含判断即可 —— 与 <see cref="Display.Bounds"/> 同口径才自洽。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        foreach (var d in All())
            if (d.Bounds.Contains(logicalX, logicalY)) return d;

        return null;
    }

    static (double Width, double Height, double AvailWidth, double AvailHeight)? ScreenMetrics()
    {
        double[] m;
        try
        {
            m = DomApiInterop.GetScreenMetrics();
        }
        catch
        {
            // 互操作本身炸了（JS 侧异常 / 未初始化）也算"报不出"，不是故障 ——
            // 屏幕查询在任何平台都必须可失败而不抛。
            return null;
        }

        if (m is null || m.Length < 4) return null;
        return (m[0], m[1], m[2], m[3]);
    }

    static float Density()
    {
        var dpr = DomApiInterop.DevicePixelRatio;
        return dpr > 0 ? dpr : 1f;
    }
}
