namespace MicroSugar.Mxui.Typography;

/// <summary>
/// <b>逻辑像素 ↔ 印刷磅</b>的换算，给"目标 API 只收磅"的平台桥用。
///
/// <para>
/// <see cref="FontDescriptor.FontSize"/> 的单位是<b>逻辑像素</b>（本框架按
/// 1 逻辑像素 = 1/96 英寸定义），而 CSS 的 <c>font-size</c>、GDI 的 <c>Font</c>、
/// Pango 的 <c>SetSize</c> 收的都是<b>印刷磅</b>（1 磅 = 1/72 英寸）。
/// 于是：<c>磅 = 逻辑像素 × 72 / 96</c>。
/// </para>
///
/// <para>
/// <b>这个换算与显示器 DPI 无关</b>：磅与逻辑像素都按"每英寸多少"定义，
/// 两边同乘设备缩放因子后约掉，所以一份换算结果在任何 DPI 下都成立。
/// </para>
///
/// <para>
/// <b>⚠️ 不要和 Pango 的 unit 混淆</b>：Pango 的 unit 是<b>磅的 1/1024</b>
/// （<c>Pango.SCALE</c>），是另一个量纲。本类只管"逻辑像素 ↔ 磅"；
/// 要落到 Pango unit，由调用方在结果上再乘 <c>Pango.SCALE</c>。
/// </para>
///
/// <para>
/// <b>为什么要有这个类</b>：这处比例原先在<b>六个位置</b>各写一遍字面量
/// <c>72d / 96d</c>，于是有两个隐患 ——
/// ①其中一处被改坏过（<c>*  / 96d72d</c>，见 2026-09-29 的修复），
/// 改错除了"恰好编译不过"之外没有任何提示；
/// ②仓库里同时存在<b>反向</b>的 <c>96d / 72d</c>（CSS 长度表的 pt→px 乘数），
/// 抄反了照样编译通过、无警告，只是字号大 1.78 倍。
/// 收口成"一个定义 + 两个具名方向"之后，这两个风险同时消失。
/// </para>
///
/// <para>
/// <b>谁在用</b>：GTK3 / GTK4 的 CSS <c>font-size</c>、GTK4 的 Pango <c>SetSize</c>、
/// WinForms 的 GDI 字体。WinUI / Wasm / Android / iOS / macOS <b>不经过这里</b> ——
/// 它们的原生单位本身就是该平台的逻辑单位，不需要换算。
/// </para>
/// </summary>
public static class FontUnits
{
    /// <summary>逻辑像素的基准：1 逻辑像素 = 1/96 英寸。</summary>
    const double PixelsPerInch = 96d;

    /// <summary>印刷磅的基准：1 磅 = 1/72 英寸。</summary>
    const double PointsPerInch = 72d;

    /// <summary>
    /// 逻辑像素 → 印刷磅（14 逻辑像素 = 10.5 磅）。
    /// </summary>
    public static double ToPoints(double pixels) => pixels * PointsPerInch / PixelsPerInch;

    /// <summary>
    /// 印刷磅 → 逻辑像素（10.5 磅 = 14 逻辑像素），<see cref="ToPoints"/> 的逆。
    /// </summary>
    public static double ToPixels(double points) => points * PixelsPerInch / PointsPerInch;
}
