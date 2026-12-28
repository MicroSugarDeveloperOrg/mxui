using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// WinForms 桥的「逻辑像素 ↔ 物理像素」换算 —— 整个桥在窗口边界上的<b>唯一</b>换算点。
///
/// <para>
/// <b>为什么必须有这一层</b>：Core 的坐标与尺寸<b>统一是逻辑像素</b>
/// （各平台的 <c>GetDisplayDensity</c> 就是这个"逻辑"的密度），而 WinForms 的
/// <see cref="Control.Width"/> / <see cref="Control.Location"/> /
/// <see cref="Control.ClientSize"/> 收发的<b>全是物理像素</b>。
/// 判据不是"有没有乘 density"，而是「该平台的原生布局 API 收的是不是物理像素」——
/// 按这条判据，WinUI 走 <c>cs.Width / scale</c>、Android 走 <c>Dpi.ToDp</c>，
/// 而 WinForms 此前<b>一处换算都没有</b>，是八个平台里唯一的例外。
/// </para>
///
/// <para>
/// <b>漏掉它的症状</b>（本机 150% 实测）：Core 要求 1000 逻辑单位的窗口，
/// 落到 <c>Form.Width = 1000</c> —— 而那也是 1000 <b>物理</b>像素，
/// 于是窗口实际只有 667 DIP，比请求值小三分之一；同时 WinForms 的
/// <see cref="Control.DefaultFont"/> <b>是</b>按 DPI 缩放的（9pt → 24px 行高），
/// 两者叠加就是"容器按 1:1、字体按 1.5×"：文字相对偏大、装不下。
/// 本机探针实测：216 DPI（225%）下容器仍只有 110px 物理宽，而文本已需要 125px
/// —— 溢出 15px，表现为"按钮绘制不全"。
/// </para>
///
/// <para>
/// <b>为什么"多乘一次"不会和 WinForms 打架</b>：窗口上显式设了
/// <c>AutoScaleMode.None</c>（见 <c>WindowHandler.CreatePlatformElement</c>），
/// WinForms 不再自己缩放子控件树 —— 布局权威只有 Core 一个，
/// 这里做的换算就是"把 Core 的逻辑值翻译成平台要的单位"。反过来说，
/// 若不开 <c>None</c>，就会变成两个权威各缩放一次。
/// </para>
///
/// <para>
/// <b>字体不需要单独处理</b>：<c>Control.DefaultFont</c> 本来就按 <c>DeviceDpi</c>
/// 缩放，只要几何量按<b>同一个因子</b>换算，两者天然同比例 ——
/// 补上这层换算之后，"文字 / 容器"的比例与 100% 缩放下完全一致。
/// 这也是为什么本类不去显式写 <c>Font</c>：那会引入<b>第二个</b>缩放来源。
/// </para>
///
/// <para>
/// <b>取哪块屏的 DPI</b>：一律取<b>窗口所在那块屏</b>，且优先用顶层窗口的
/// <see cref="Control.DeviceDpi"/> —— 子控件在挂上父级之前的 <c>DeviceDpi</c>
/// 会回落到系统 DPI，而框架的每一处几何都必须落在"这个窗口所在的显示器"上。
/// </para>
/// </summary>
internal static class Dpi
{
    /// <summary>WinForms 的「100% 缩放」基准 DPI。</summary>
    public const double BaseDpi = 96d;

    /// <summary>
    /// 该控件所在窗口的缩放因子（100% = 1.0，150% = 1.5，225% = 2.25）。
    ///
    /// <para>
    /// 优先取顶层窗口 —— 理由见类注释。控件尚未挂上任何窗口时
    /// <see cref="Control.TopLevelControl"/> 为 <c>null</c>，退回它自己的
    /// <see cref="Control.DeviceDpi"/>；此时它还没上屏，取谁都一样。
    /// </para>
    /// </summary>
    public static double Scale(Control control)
    {
        var top = control.TopLevelControl;
        return (top ?? control).DeviceDpi / BaseDpi;
    }

    /// <summary>
    /// 逻辑 → 物理。<b>四舍五入</b>而不是截断：截断会让 1.5 倍下的每一条边都少
    /// 1 像素，累积起来就是"右/下边缘比设定值短一截"。
    /// </summary>
    public static int ToDevice(Control control, double logical)
        => (int)Math.Round(logical * Scale(control), MidpointRounding.AwayFromZero);

    /// <summary>
    /// 物理 → 逻辑。回写平台发来的尺寸/位置时用（<c>ClientSize</c>、<c>Left</c>、<c>Top</c>）。
    /// </summary>
    public static double ToLogical(Control control, double device) => device / Scale(control);

    /// <summary>四边厚度逐边换算，供自绘描边使用。</summary>
    public static Thickness ToDevice(Control control, Thickness logical)
    {
        double s = Scale(control);
        return new Thickness(
            Math.Round(logical.Left * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.Top * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.Right * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.Bottom * s, MidpointRounding.AwayFromZero));
    }

    /// <summary>逐角半径换算，供圆角路径（<see cref="RoundedRect.BuildPath"/>）使用。</summary>
    public static CornerRadius ToDevice(Control control, CornerRadius logical)
    {
        double s = Scale(control);
        return new CornerRadius(
            Math.Round(logical.TopLeft * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.TopRight * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.BottomRight * s, MidpointRounding.AwayFromZero),
            Math.Round(logical.BottomLeft * s, MidpointRounding.AwayFromZero));
    }
}
