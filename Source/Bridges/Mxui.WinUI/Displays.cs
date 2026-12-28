using Microsoft.UI;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using MxRect = MicroSugar.Mxui.Rect;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的屏幕枚举与换算 —— 把 <see cref="DisplayArea"/> 翻译成 Core 的
/// <see cref="Display"/>（逻辑像素）。
///
/// <para>
/// <b>本桥要做对的三件事</b>：
/// <list type="number">
/// <item><b>两套矩形都是物理像素</b>，要除以该屏自己的密度（<c>Window.Dpi / 96</c> 那一套）。</item>
/// <item>⚠️ <b><see cref="DisplayArea.WorkArea"/> 的 X/Y 与 <see cref="DisplayArea.OuterBounds"/>
/// 的 X/Y 不是同一个坐标系</b> —— 前者<b>相对该 DisplayArea 的左上角</b>，后者才是屏幕坐标系
/// （MS 文档明确这么写）。转成绝对坐标必须加起点：<c>outer.X + wa.X</c>。
/// 主屏上两者恰好都是 <c>(0,0)</c>，所以这个错误<b>只在多屏时暴露</b>，
/// 而且不会报错、只会安静地偏 —— 本桥的 <c>CenterOnWorkArea</c> 原先就踩了这一条。</item>
/// <item><b>每块屏的 DPI 要问 <c>GetDpiForMonitor</c></b>：<see cref="DisplayArea"/>
/// 不暴露 DPI，只有窗口有 <c>Window.Dpi</c> ⇒ 用 <c>MonitorFromPoint</c> 换 HMONITOR
/// 再问 <see cref="ShcoreInterop"/>。用窗口的密度去换算别的屏会算错。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>拿不到的东西如实留空</b>：<see cref="DisplayArea"/> 既没有显示器名称、
/// 也没有刷新率 ⇒ <see cref="Display.Name"/> 与 <see cref="Display.RefreshRateHz"/>
/// 恒为 <c>null</c>。
/// </para>
/// </summary>
internal static class Displays
{
    /// <summary>
    /// 枚举全部屏幕。<b>不需要窗口</b> —— 这正是屏幕枚举归
    /// <see cref="Display"/> 静态面的依据；所以这里没有"传窗口进来当 DPI 兜底"的参数。
    ///
    /// <para>
    /// ⚠️ <b>必须用索引器遍历，不能用 <c>foreach</c></b>。
    /// <see cref="DisplayArea.FindAll"/> 返回的集合在运行期是
    /// <c>System.Collections.Generic.IReadOnlyListImpl&lt;T&gt;</c>（所有 CsWinRT 投影共用的实现），
    /// 它的 <c>GetEnumerator()</c> 会去 QI 一个 <c>IEnumerable</c> 接口，
    /// 而这个 QI 对 WinAppSDK 的集合是失败的：
    /// <code>
    /// foreach → InvalidCastException: Specified cast is not valid.
    ///   at WinRT.IObjectReference.As[T](Guid iid)
    ///   at System.Collections.Generic.IReadOnlyListImpl`1.Make_IEnumerableObjRef()
    ///   at System.Collections.Generic.IReadOnlyListImpl`1.GetEnumerator()
    /// </code>
    /// 索引器路径（<c>areas[i]</c>）与 <c>Count</c> 都正常 ——
    /// <b>这是投影层的缺陷，不是我们集合用错了</b>，所以绕开而不是上报。
    /// 同理 <c>Enumerable.Select</c> / <c>string.Join</c> 之类走枚举的 LINQ 在这里一律别用。
    /// </para>
    ///
    /// <para>
    /// <b>注意这个坑只限 WinAppSDK（<c>Microsoft.UI.*</c>）的集合</b>，
    /// 不是"所有 WinRT 集合都不行"：同一份实测里，
    /// <c>ApplicationLanguages.Languages</c> 与 <c>PointerDevice.GetPointerDevices()</c>
    /// （Windows SDK 投影，运行期同样是 <c>IReadOnlyListImpl&lt;T&gt;</c>）<c>foreach</c> 都正常。
    /// 差别在底层 WinRT 对象有没有实现 <c>IEnumerable</c>。
    /// </para>
    /// </summary>
    public static IReadOnlyList<Display> All()
    {
        var areas = DisplayArea.FindAll();
        var result = new List<Display>(areas.Count);

        // 索引器遍历（见上方 ⚠️ —— foreach 会抛 InvalidCastException）。
        for (int i = 0; i < areas.Count; i++) result.Add(FromDisplayArea(areas[i]));
        return result;
    }

    /// <summary>
    /// 本窗口所在的那块屏。用 <c>GetFromWindowId</c> —— 平台自己的"按窗口找显示器"入口
    /// （比枚举后求交准：窗口跨屏时求交没有确定答案）。
    /// <paramref name="windowId"/> 取 <c>AppWindow.Id</c>。
    ///
    /// <para>
    /// <b>这是屏幕能力里唯一需要窗口的一项</b>，所以它留在
    /// <see cref="MicroSugar.Mxui.IWindow.GetCurrentDisplay"/> 那条通道上。
    /// </para>
    /// </summary>
    public static Display? Current(WindowId windowId)
    {
        var area = DisplayArea.GetFromWindowId(windowId, DisplayAreaFallback.Primary);
        return area is null ? null : FromDisplayArea(area);
    }

    /// <summary>
    /// 逻辑坐标点落在哪块屏上 —— <b>在逻辑空间里做矩形包含判断</b>，不做坐标换算，
    /// 与 WinForms 侧同一口径（理由见 <see cref="Display"/> 里"逻辑坐标系不是刚性的"那条）。
    ///
    /// <para>
    /// ⚠️ <b>同 <see cref="All"/>：用索引器，不用 <c>foreach</c></b>（投影的
    /// <c>GetEnumerator()</c> 会抛 <c>InvalidCastException</c>）。
    /// </para>
    /// </summary>
    public static Display? At(double logicalX, double logicalY)
    {
        var areas = DisplayArea.FindAll();

        for (int i = 0; i < areas.Count; i++)
        {
            var screen = FromDisplayArea(areas[i]);
            if (screen.Bounds.Contains(logicalX, logicalY)) return screen;
        }

        return null;
    }

    /// <summary>把绝对工作区矩形算出来（物理像素、屏幕坐标系）。</summary>
    /// <remarks>
    /// 抽成公开的小方法是为了让宿主的窗口定位（<c>CenterOnWorkArea</c>）与
    /// <see cref="Display"/> 的换算共用<b>同一份</b>坐标系修正 ——
    /// 这种"两套坐标系"的错误一旦分两处写，必然有一处忘记加起点。
    /// </remarks>
    public static RectInt32 AbsoluteWorkArea(DisplayArea area)
    {
        var outer = area.OuterBounds;
        var wa = area.WorkArea;
        return new RectInt32(outer.X + wa.X, outer.Y + wa.Y, wa.Width, wa.Height);
    }

    /// <summary>
    /// 该块屏的缩放因子（按屏中心的物理坐标换 HMONITOR 再问 DPI）。
    /// <paramref name="fallbackScale"/> 只在 <c>GetDpiForMonitor</c> 失败时（远程桌面 /
    /// 某些虚拟显示驱动）用得上 —— 没有窗口可问之后，默认退化为 100%。
    /// </summary>
    public static double ScaleOf(DisplayArea area, double fallbackScale = 1.0)
    {
        var outer = area.OuterBounds;
        var hMonitor = User32Interop.MonitorFromPoint(
            outer.X + (outer.Width / 2),
            outer.Y + (outer.Height / 2));

        int fallbackDpi = (int)Math.Round(fallbackScale * 96.0);
        return ShcoreInterop.GetDpi(hMonitor, fallbackDpi) / 96.0;
    }

    static Display FromDisplayArea(DisplayArea area)
    {
        double scale = ScaleOf(area);
        var outer = area.OuterBounds;
        var wa = AbsoluteWorkArea(area);

        return new Display(
            // DisplayId 是 WinUI 侧稳定标识（跨会话不保证，与 Display.Id 的约定一致）。
            id: area.DisplayId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            isPrimary: area.IsPrimary,
            bounds: ToLogical(outer, scale),
            workArea: ToLogical(wa, scale),
            density: (float)scale);
    }

    static MxRect ToLogical(RectInt32 device, double scale) =>
        new(device.X / scale, device.Y / scale, device.Width / scale, device.Height / scale);
}
