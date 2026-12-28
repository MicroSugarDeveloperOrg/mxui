using MicroSugar.Mxui.Media;
using GdiBlend = System.Drawing.Drawing2D.ColorBlend;
using GdiBrush = System.Drawing.Drawing2D.LinearGradientBrush;
using GdiColor = System.Drawing.Color;
using GdiPath = System.Drawing.Drawing2D.GraphicsPath;
using GdiPathGradient = System.Drawing.Drawing2D.PathGradientBrush;
using MxuiColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// 把 <see cref="MicroSugar.Mxui.Media.Brush"/> 翻译成 GDI+ 画笔。
///
/// <para>
/// <b>为什么需要它</b>：WinForms 的控件没有"一个属性就能收下渐变"的入口
/// （<c>Control.BackColor</c> 只收纯色），只能用 GDI+ 的
/// <c>LinearGradientBrush</c> 画。而 GDI+ 的接口是"两个端点 + 沿途比例"，
/// 与 Mxui 的"相对起止点"不是一个模型，中间必须有一次换算。
/// </para>
///
/// <para>
/// <b>几何一分钱都不在这里算</b>：轴线端点、角度、重采样后的色标全部来自
/// <see cref="LinearGradientProjection"/>（径向那边是 <see cref="RadialGradientProjection"/>），
/// 这里只做两件它做不了的事 ——
/// 取像素端点、以及把色标补成 GDI+ 能接受的形状。三个平台（WinForms / Android / 其它
/// 收"端点 + 比例"的后端）因此共用同一份几何。
/// </para>
///
/// <para>
/// <b>放在这里（而不是 PanelHandler 里）是为了复用</b>：下一轮给 Button 之类的控件
/// 做容器自绘背景时，需要的是同一个方法，不是同一段被抄过去的代码。
/// </para>
///
/// <para>
/// <b>命名遮蔽提醒</b>：本文件里的 <see cref="Size"/> 是
/// <c>MicroSugar.Mxui.Size</c>，不是 <c>System.Drawing.Size</c> ——
/// Bridge 的命名空间嵌套在 <c>MicroSugar.Mxui</c> 之下，
/// <b>外层命名空间优先于 using</b>，所以同名类型会被静默遮蔽。
/// 需要 GDI+ 的那个时用全名或别名（本文件的 <c>Gdi*</c> 别名就是这个用途）。
/// </para>
///
/// <para>
/// <b>返回类型是基类 <c>Brush</c>，不是各自的具体类型</b>：两种渐变的绘制方式是
/// 同一句 <c>Graphics.FillRectangle/FillPath(brush, ...)</c>，调用方不需要知道
/// 拿到的是线性还是径向 —— 它只负责填。所以两个 <c>CreateBrush</c> 重载
/// 统一返回 <c>System.Drawing.Brush</c>。
/// </para>
/// </summary>
internal static class GradientPainter
{
    /// <summary>
    /// 生成一支"从 <see cref="LinearGradientProjection.AxisStart"/> 画到
    /// <see cref="LinearGradientProjection.AxisEnd"/>」的 GDI+ 渐变画笔。
    /// 返回 <c>null</c> 表示<b>不该画</b> —— 盒子尺寸退化（还没布局）时轴长为 0，
    /// 而 GDI+ 在两端点重合时会直接抛 <see cref="ArgumentException"/>。
    /// </summary>
    public static GdiBrush? CreateBrush(LinearGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box); // standard SpreadMethod
        if (box.Width <= 0d || box.Height <= 0d) return null;

        var projection = LinearGradientProjection.Project(gradient, box);
        var stops = projection.GradientStops;
        if (stops.Count < 2) return null;

        var start = projection.AxisStart;
        var end = projection.AxisEnd;
        if (start.Equals(end)) return null;

        // 两端色先给一对，纯粹是为了过一个合法的构造 —— 下一行就会被 InterpolationColors 取代。
        //
        // <b>不要</b>在这里设 WrapMode：GDI+ 的 LinearGradientBrush 只接受 Tile 家族，
        // 赋 WrapMode.Clamp 会当场抛 ArgumentException: Parameter is not valid.（实测）。
        // 也用不着它：轴线与填充矩形同尺寸（都来自同一个盒子），像素不会落在轴之外 ——
        // 边界像素的取整由 GDI+ 自己处理，实测 x=0 与 x=w-1 取到的正是两端色。
        var brush = new GdiBrush(
            new System.Drawing.PointF((float)start.X, (float)start.Y),
            new System.Drawing.PointF((float)end.X, (float)end.Y),
            ToGdi(stops[0].Color),
            ToGdi(stops[stops.Count - 1].Color));

        brush.InterpolationColors = BuildBlend(stops);
        return brush;
    }

    /// <summary>
    /// 生成一支画<b>径向渐变</b>的 GDI+ <c>PathGradientBrush</c>。
    /// 返回 <c>null</c> 表示不该画（尺寸退化 / 半径算不出来）。
    ///
    /// <para>
    /// <b>GDI+ 没有真正的径向渐变画笔</b>：它只有一个 <c>PathGradientBrush</c>，
    /// 语义是"颜色从路径<b>边界</b>向一个中心点收敛"。
    /// 所以径向渐变在 WinForms 上是<b>近似</b>，不是精确复刻 ——
    /// 这一点必须说清楚，而不是假装它和其它平台一样准。
    /// </para>
    ///
    /// <para>
    /// <b>路径取目标的椭圆</b>：<c>PathGradientBrush</c> 的 <c>Rectangle</c> 是从路径推导的
    /// 只读属性，而 <c>FillRectangle(brush, rect)</c> 会试图把画笔约束到那个矩形 ——
    /// 两者一旦不一致行为就不可预期。所以这里<b>不走 Transform 压缩矩形</b>那条路，
    /// 而是直接用 <c>AddEllipse</c> 把目标椭圆（圆心 + 两个像素半径）作为路径，
    /// 让画笔的天然作用域就是那块椭圆。
    /// </para>
    ///
    /// <para>
    /// <b>多色标用 <c>InterpolationColors</c> 表达</b>（已用 Cecil 核对：这个属性
    /// 在 .NET 10 的 <c>PathGradientBrush</c> 上确实存在）：<c>Positions</c> 的语义是
    /// "从路径边界向内到 <c>CenterPoint</c>"的比例 —— <c>0</c> = 边界、<c>1</c> = 中心。
    /// 注意它和 Mxui / CSS 的<b>方向正好相反</b>（Mxui 是 0 = 中心、1 = 边界），
    /// 所以这里必须把每个偏移量翻转成 <c>1 - offset</c>，并倒序排列。
    /// </para>
    ///
    /// <para>
    /// <b>焦点（<c>Origin</c>）用 <c>FocusScales</c> 近似</b>：GDI+ 没有"焦点"这个概念，
    /// 它只有一个 <c>FocusScales</c>，语义是"中心纯色区域的大小比例" ——
    /// 与"焦点偏移"在几何上<b>不是一回事</b>，只在"圆心到焦点偏右下"这类情况下
    /// 视觉上方向一致。所以这里只在焦点明显偏离圆心时启用它，并接受它只是近似。
    /// 圆心与焦点重合（默认）时它是空操作，本路径与其它平台等价。
    /// </para>
    ///
    /// <para>
    /// <b>⚠️ 两条实测出来的限制（2026-09，像素探针取证）</b>：
    /// </para>
    ///
    /// <para>
    /// <b>一、圆心处的首色达不到满值，存在一圈混色过渡带。</b>
    /// 两色 <c>红→蓝</c> 时圆心实测约 <c>(223,0,32)</c> 而非 <c>(255,0,0)</c>，
    /// 偏差随半径迅速收敛（4% 半径处差 23、20% 处差 7、52% 之后为 0）。
    /// 已排除的可能：<b>不是</b>抗锯齿（关掉 <c>SmoothingMode</c> 后仍为 <c>222,0,33</c>）、
    /// <b>不是</b>合成模式、<b>不是</b>路径形状（<c>AddEllipse</c> 版同样不纯）。
    /// 两端取同色时圆心是 100% 纯色 —— 说明这是 <c>InterpolationColors</c>
    /// 在"两端不同色"时的模型特性，不是实现写错了。
    /// </para>
    ///
    /// <para>
    /// <b>二、椭圆之外不着色。</b> 本方法只建"椭圆本身"这条路径，
    /// 于是椭圆外的像素不会被这支画笔覆盖 —— 而 CSS / WinUI / Android / iOS / macOS
    /// 的径向渐变都会用<b>末色铺满椭圆之外的整个盒子</b>（CSS 的 <c>radial-gradient</c>
    /// 默认行为）。为了"八个平台同一个结果"，调用方必须在画完渐变后
    /// <b>用末色补满椭圆之外</b>，见 <see cref="FillRemainder"/>。
    /// </para>
    /// </summary>
    public static GdiPathGradient? CreateBrush(RadialGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box);
        if (box.Width <= 0d || box.Height <= 0d) return null;

        var projection = RadialGradientProjection.Project(gradient, box);
        var stops = projection.GradientStops;
        if (stops.Count < 2) return null;

        // 半径为 0 = 还没布局。GDI+ 在退化路径上会抛，而且画不出任何东西。
        if (projection.RadiusXPx <= 0d || projection.RadiusYPx <= 0d) return null;

        var path = BuildEllipsePath(
            projection.CenterPx.X, projection.CenterPx.Y,
            projection.RadiusXPx, projection.RadiusYPx);

        GdiPathGradient brush;
        try
        {
            brush = new GdiPathGradient(path);
        }
        catch (ArgumentException)
        {
            // 路径退化（四舍五入后宽高为 0）—— GDI+ 会在这里抛。
            // 与 IBackgroundSetter 的"绝不抛"契约一致：画不了就返回 null，让调用方跳过。
            path.Dispose();
            return null;
        }

        // 中心色必须是色标里"最靠中心"的那个（offset 最小）——
        // 它是渐变在圆心处的颜色，与边界色一起构成 InterpolationColors 的两个端点。
        brush.CenterColor = ToGdi(stops[0].Color);

        // 边界色：路径是一个椭圆，GDI+ 要求 SurroundColors 的长度与路径顶点数一致。
        // 用末色铺满所有顶点（路径是单一椭圆，所有边界点的颜色本就该一样）。
        var surround = new GdiColor[brush.SurroundColors.Length];
        var edge = ToGdi(stops[stops.Count - 1].Color);
        for (int i = 0; i < surround.Length; i++) surround[i] = edge;
        brush.SurroundColors = surround;

        // 多色标：注意方向翻转（GDI+ 的 0 = 边界、1 = 中心；Mxui 的 0 = 中心、1 = 边界）。
        brush.InterpolationColors = BuildRadialBlend(stops);

        // 焦点近似：只在焦点确实偏离圆心时才动 FocusScales。
        // 它俩相等时保持默认 (1,1)，此时不做任何近似，结果与其它平台一致。
        ApplyFocusScales(brush, projection);

        return brush;
    }

    /// <summary>
    /// 用径向渐变的<b>末色</b>补满椭圆之外的区域（整块盒子减去椭圆）。
    ///
    /// <para>
    /// <b>为什么必须有这一步</b>：<see cref="CreateBrush(RadialGradientBrush, Size)"/>
    /// 建的是 <c>PathGradientBrush</c>，它的作用域就是那条椭圆路径 ——
    /// <b>椭圆之外不会被这支画笔覆盖</b>。而 CSS / WinUI / Android / iOS / macOS
    /// 的径向渐变都会用末色铺满椭圆之外的盒子（CSS <c>radial-gradient</c> 的默认行为：
    /// 最后一个色标的颜色一路 fill 到背景盒边缘）。
    /// 少了这一步，WinForms 上"椭圆之外"会露出控件底色，与其它平台明显不同 ——
    /// 例如"元素中心一个发光点"的效果，在别的平台是"光点 + 周围一圈底色同色"，
    /// 在这里会变成"光点 + 周围一圈突兀的窗体色"。
    /// </para>
    ///
    /// <para>
    /// <b>实现方式</b>：用 <c>FillMode.Alternate</c> 建一条"盒子边框 + 椭圆"的复合路径，
    /// 这样椭圆内部会被镂空，只填两者之间的环形区域。
    /// 比"先填满整盒再用渐变覆盖椭圆"少一次填涂，也少一次色差风险
    ///（叠加两次会让末色与渐变边界处的色彩对不上，出现一圈可见的接缝）。
    /// </para>
    /// </summary>
    public static void FillRemainder(Graphics g, RadialGradientBrush gradient, Size box)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, box);
        if (g is null || box.Width <= 0d || box.Height <= 0d) return;

        var projection = RadialGradientProjection.Project(gradient, box);
        var stops = projection.GradientStops;
        if (stops.Count < 2) return;
        if (projection.RadiusXPx <= 0d || projection.RadiusYPx <= 0d) return;

        using var remainder = BuildRemainderPath(projection, box);
        using var edge = new SolidBrush(ToGdi(stops[stops.Count - 1].Color));
        g.FillPath(edge, remainder);
    }

    /// <summary>
    /// 建"盒子边框 + 椭圆"的复合路径，<c>FillMode.Alternate</c> 下椭圆内部被镂空。
    /// </summary>
    static GdiPath BuildRemainderPath(in RadialGradientProjection projection, Size box)
    {
        var path = new GdiPath(System.Drawing.Drawing2D.FillMode.Alternate);

        path.AddRectangle(new System.Drawing.RectangleF(0f, 0f, (float)box.Width, (float)box.Height));
        path.AddPath(
            BuildEllipsePath(
                projection.CenterPx.X, projection.CenterPx.Y,
                projection.RadiusXPx, projection.RadiusYPx),
            false);

        return path;
    }

    /// <summary>
    /// 用四段三次贝塞尔近似一个椭圆路径（GDI+ 的 <c>GraphicsPath.AddEllipse</c> 也行，
    /// 但那个重载收 <c>RectangleF</c>，而这里的圆心/半径是 <c>double</c> 且允许负半径方向的
    /// 归一化 —— 自己建路径可以把这些边界一次收干净）。
    /// </summary>
    static GdiPath BuildEllipsePath(double cx, double cy, double rx, double ry)
    {
        // 贝塞尔近似圆的魔数：k = 4/3 * (sqrt(2) - 1) ≈ 0.5523。
        // 用它画出的四段三次贝塞尔在视觉上与真椭圆无法区分（最大误差约万分之二）。
        const double k = 0.5522847498307936;

        double kx = rx * k;
        double ky = ry * k;

        var path = new GdiPath();
        var start = new System.Drawing.PointF((float)cx, (float)(cy - ry));
        path.AddLine(start, start);   // 显式落一个起点，避免路径以空路径开局

        // 上 → 右 → 下 → 左，顺时针四段。
        AddBezier(path, cx, cy - ry, cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
        AddBezier(path, cx + rx, cy, cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
        AddBezier(path, cx, cy + ry, cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
        AddBezier(path, cx - rx, cy, cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
        path.CloseFigure();

        return path;
    }

    static void AddBezier(
        GdiPath path,
        double x0, double y0,
        double c1x, double c1y,
        double c2x, double c2y,
        double x1, double y1)
        => path.AddBezier(
            new System.Drawing.PointF((float)x0, (float)y0),
            new System.Drawing.PointF((float)c1x, (float)c1y),
            new System.Drawing.PointF((float)c2x, (float)c2y),
            new System.Drawing.PointF((float)x1, (float)y1));

    /// <summary>
    /// 焦点偏移的近似。<c>FocusScales</c> = "中心纯色区的大小比例"：
    /// <c>(1,1)</c> 表示没有纯色区（渐变一路到中心），越小则中心纯色块越大。
    ///
    /// <para>
    /// <b>它不是焦点</b>：真正的焦点偏移会让色带整体偏心，而 <c>FocusScales</c> 只缩出
    /// 一个居中的纯色椭圆。所以这里只在焦点明显偏离圆心时才启用，
    /// 且缩放比例按"焦点到圆心的距离占半径的比例"粗略折算 ——
    /// 近似的成分写在这里，不假装它是精确解。
    /// </para>
    /// </summary>
    static void ApplyFocusScales(GdiPathGradient brush, in RadialGradientProjection projection)
    {
        if (projection.IsOriginCentered) return;   // 默认情形：不做任何近似

        double dx = (projection.OriginPx.X - projection.CenterPx.X) / projection.RadiusXPx;
        double dy = (projection.OriginPx.Y - projection.CenterPx.Y) / projection.RadiusYPx;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        // 偏移越远，中心的"纯色核"越小。钳到 [0.05, 1] 避免退化成一个点（GDI+ 不接受 0）。
        double scale = Math.Max(0.05, Math.Min(1d, 1d - distance * 0.5));
        brush.FocusScales = new System.Drawing.PointF((float)scale, (float)scale);
    }

    /// <summary>
    /// 径向渐变的色标 → GDI+ <see cref="GdiBlend"/>。
    ///
    /// <para>
    /// <b>方向要翻转、顺序要倒序</b>：GDI+ 的 <c>Positions</c> 是"从边界到中心"的比例
    /// （0 = 边界、1 = 中心），而 Mxui 的 <c>Offset</c> 是"从中心到边界"
    /// （0 = 中心、1 = 边界）。所以逐项算 <c>1 - Offset</c> 之后，
    /// 原来的升序会变成降序，必须再倒过来才是 GDI+ 要求的递增顺序。
    /// </para>
    ///
    /// <para>
    /// <b>与线性那边的 <see cref="BuildBlend"/> 不同，这里<b>不需要</b>补两端</b>：
    /// 线性渐变可以只占元素的一部分（色标落在 <c>[0.5, 1]</c> 这样的区间里），
    /// 而径向渐变的 <c>[0,1]</c> 在语义上就<b>恒等于</b>"中心到边界"，
    /// 每个平台的端点都是满的 —— 构造时就已经保证首标 0、末标 1 由 CSS 语义补齐。
    /// 不过为了稳妥，仍然补一次（代价是两行，收益是"万一将来允许不铺满"时不会当场崩）。
    /// </para>
    /// </summary>
    static GdiBlend BuildRadialBlend(IReadOnlyList<GradientStop> stops)
    {
        int count = stops.Count;
        var positions = new float[count];
        var colors = new GdiColor[count];

        for (int i = 0; i < count; i++)
        {
            // 倒序 + 翻转偏移量：stops[0]（中心）落在 positions 的最后一位（= 1）。
            var stop = stops[count - 1 - i];
            positions[i] = (float)(1d - stop.Offset);
            colors[i] = ToGdi(stop.Color);
        }

        // GDI+ 的硬要求：positions 必须以 0 开头、以 1 结尾，否则赋值当场抛
        // ArgumentException: Parameter is not valid.（线性那边实测过，这里同理）。
        if (positions[0] > 0f) positions[0] = 0f;
        if (positions[count - 1] < 1f) positions[count - 1] = 1f;

        return new GdiBlend(count)
        {
            Positions = positions,
            Colors = colors,
        };
    }

    /// <summary>
    /// 把色标装成 GDI+ 的 <see cref="GdiBlend"/>。
    ///
    /// <para>
    /// <b>为什么要补两端（实测结论，不是保险）</b>：GDI+ 要求 positions
    /// <b>必须以 0 开头、以 1 结尾</b>，否则赋值当场抛
    /// <c>ArgumentException: Parameter is not valid.</c>（WinForms 实测：<c>[0.25, 0.75]</c> 抛，
    /// <c>[0, 0.5, 1]</c> 通过）。而 Mxui 的 Brush 允许渐变只占元素的一部分
    /// （例如 <c>(0.5,0) → (1,0)</c>，重采样后色标正好落在 <c>[0.5, 1]</c>），
    /// 所以必须按 CSS 的语义补：缺 0 就用首色补一个 0，缺 1 就用末色补一个 1。
    /// 补齐不改变视觉效果 —— 补进去的就是本来会被钳位延伸的那个颜色。
    /// </para>
    ///
    /// <para>
    /// <b>重复位置是允许的</b>（实测：<c>[0, 0.5, 0.5, 1]</c> 通过），
    /// 所以硬边（两个色标同 offset）与"多个色标被钳到同一端"都不会出问题。
    /// </para>
    /// </summary>
    static GdiBlend BuildBlend(IReadOnlyList<GradientStop> stops)
    {
        int extraHead = stops[0].Offset > 0d ? 1 : 0;
        int extraTail = stops[stops.Count - 1].Offset < 1d ? 1 : 0;

        var positions = new float[stops.Count + extraHead + extraTail];
        var colors = new GdiColor[positions.Length];

        int i = 0;
        if (extraHead > 0)
        {
            positions[0] = 0f;
            colors[0] = ToGdi(stops[0].Color);
            i = 1;
        }

        foreach (var stop in stops)
        {
            positions[i] = (float)stop.Offset;
            colors[i] = ToGdi(stop.Color);
            i++;
        }

        if (extraTail > 0)
        {
            positions[i] = 1f;
            colors[i] = ToGdi(stops[stops.Count - 1].Color);
        }

        return new GdiBlend(positions.Length)
        {
            Positions = positions,
            Colors = colors,
        };
    }

    static GdiColor ToGdi(MxuiColor color) => GdiColor.FromArgb(color.A, color.R, color.G, color.B);
}
