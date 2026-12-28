namespace MicroSugar.Mxui.WinForms;

using System.Drawing;
using System.Drawing.Drawing2D;

/// <summary>
/// 圆角矩形几何工具。WinForms 的 <see cref="Region"/> / <see cref="GraphicsPath"/>
/// 都靠"圆角矩形路径"来落地，窗口轮廓与容器边框用的是同一套几何，
/// 于是集中在这里，避免两套实现各画各的、对不齐。
///
/// <para>
/// <b>零抗锯齿警告（务必先读）</b>：WinForms 的 <see cref="Region"/> 在栅格化时
/// <b>完全没有抗锯齿</b> —— 圆弧/斜边被离散成 1 像素台阶，中间过渡像素数 = 0。
/// 因此用本类生成的路径做窗口形状，边缘必然是硬锯齿。
/// 想要柔和边缘只能上逐像素 alpha（<c>UpdateLayeredWindow</c>），那要接管整条渲染链，
/// 代价极大，不在当前范围内。这条结论是 2026-09 用 Mono.Cecil + 运行时探针实测的，
/// 不是推断。
/// </para>
/// </summary>
internal static class RoundedRect
{
    /// <summary>
    /// 生成顺时针闭合的圆角矩形路径。四角各取 <paramref name="cornerRadius"/>
    /// 给定的值，但任何一角都不会超过短边的一半（否则相邻弧会重叠自交）。
    ///
    /// <para>
    /// <b>对零角鲁棒</b>：某角为 0（混合圆角，例如 <c>(0,18,0,18)</c>）时只跳过那一角、
    /// 不加弧 —— GDI+ 的 <c>AddArc</c> 在弧长/宽为 0 时会抛 <see cref="ArgumentException"/>，
    /// 而 0 角本就是直角，跳过即可，下一段弧会自动用直线连到它的起点。
    /// 四角全 0 时直接画矩形路径（避免产生空 Figure 导致 <c>Region</c> 构造异常）。
    /// 这一点很重要：调用方（窗口形状、Border 渲染）未必都预判了混合圆角，
    /// 几何层必须自己兜底，不能把"参数为 0"变成崩溃。
    /// </para>
    /// </summary>
    public static GraphicsPath BuildPath(float x, float y, float w, float h, CornerRadius cornerRadius)
    {
        double maxR = Math.Min(w, h) / 2d;
        float tl = (float)Math.Min(Math.Max(0d, cornerRadius.TopLeft), maxR);
        float tr = (float)Math.Min(Math.Max(0d, cornerRadius.TopRight), maxR);
        float br = (float)Math.Min(Math.Max(0d, cornerRadius.BottomRight), maxR);
        float bl = (float)Math.Min(Math.Max(0d, cornerRadius.BottomLeft), maxR);

        var path = new GraphicsPath();
        path.StartFigure();

        if (tl == 0 && tr == 0 && br == 0 && bl == 0)
        {
            // 全直角：直接矩形路径，避免空 Figure。
            path.AddRectangle(new RectangleF(x, y, w, h));
            path.CloseFigure();
            return path;
        }

        // 顺时针：左上 → 右上 → 右下 → 左下。仅非 0 角加弧。
        // AddArc 会自动从当前点画直线连到弧起点，所以跳过 0 角不会断线。
        if (tl > 0) path.AddArc(x, y, tl * 2f, tl * 2f, 180f, 90f);
        if (tr > 0) path.AddArc(x + w - tr * 2f, y, tr * 2f, tr * 2f, 270f, 90f);
        if (br > 0) path.AddArc(x + w - br * 2f, y + h - br * 2f, br * 2f, br * 2f, 0f, 90f);
        if (bl > 0) path.AddArc(x, y + h - bl * 2f, bl * 2f, bl * 2f, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}
