namespace MicroSugar.Mxui.Media;

/// <summary>
/// <see cref="RadialGradientBrush"/> 在某个<b>具体尺寸</b>的包围盒上的投影结果。
///
/// <para>
/// <b>为什么需要这一步</b>：与线性渐变同一个理由 ——
/// <see cref="RadialGradientBrush"/> 用的是"相对坐标 + 相对半径"（与尺寸无关），
/// 而平台要的是"往哪儿画、多大"（与尺寸有关）。
/// 但径向渐变的换算比线性渐变<b>更麻烦</b>：椭圆在两个方向上的半径
/// 分别按宽、高缩放，于是像素半径不能只乘一个数；而且当元素宽高比不是 1:1 时，
/// 同一个"相对偏移量"在 X 与 Y 上对应的像素距离并不相等 ——
/// 这正是为什么"偏移量沿途缩放"不能简单地用一次 <c>lerp</c> 敷衍过去。
/// </para>
///
/// <para>
/// <b>本结构给出的是"够用的那一半"</b>：圆心像素坐标、X/Y 各自的像素半径、焦点像素坐标。
/// 绝大多数后端（CSS 的 <c>radial-gradient(&lt;size&gt; at &lt;pos&gt;)</c>、
/// WinUI 的 <c>RadialGradientBrush</c>、iOS/macOS 的 <c>CAGradientLayer</c>）
/// 本身就吃"相对坐标 + 相对半径"，连这个投影都用不上 ——
/// 它们与 Mxui 的坐标模型同构，属于<b>零换算</b>那一档。
/// 真正需要它的是<b>绘制管线</b>那一档：Android 的 <c>RadialGradient</c> shader、
/// WinForms 的 GDI+ <c>PathGradientBrush</c>，两者收的都是像素值。
/// </para>
///
/// <para>
/// <b>退化输入不抛异常</b>（尺寸为 0 / 非有限值，即"还没布局"）：
/// 与 <see cref="LinearGradientProjection"/> 一致，遵循 <see cref="IBackgroundSetter"/>
/// 的"绝不抛"契约。退化时半径钳到 0，渲染端必须自行跳过绘制 ——
/// GDI+ 与 Android 的径向画笔在半径为 0 时都会抛，硬画还会在八个平台上得到八种结果。
/// </para>
/// </summary>
public readonly struct RadialGradientProjection
{
    /// <summary>
    /// 焦点的<b>像素坐标</b>（盒子左上角为原点）。
    ///
    /// <para>
    /// 这是色标 <c>0</c> 的落点，也是绘制管线该拿去当"渐变起点"的值。
    /// 注意它<b>未必等于 <see cref="CenterPx"/></b>：默认两者重合，
    /// 但用户显式给了偏移的 <c>Origin</c> 时它会被挪开，
    /// 此时支持焦点的后端（Android 两圆构造）应当使用本值而不是圆心。
    /// </para>
    /// </summary>
    public Point OriginPx { get; }

    /// <summary>圆心的<b>像素坐标</b>（盒子左上角为原点）。</summary>
    public Point CenterPx { get; }

    /// <summary>椭圆在 X 方向上的半径（像素）= <c>RadiusX × 盒子宽度</c>。</summary>
    public double RadiusXPx { get; }

    /// <summary>椭圆在 Y 方向上的半径（像素）= <c>RadiusY × 盒子高度</c>。</summary>
    public double RadiusYPx { get; }

    /// <summary>
    /// 色标，<b>原样保留源 Brush 的偏移量</b>（只做钳位，不重采样）。
    ///
    /// <para>
    /// 与线性渐变的投影不同 —— 那边必须把偏移量换算成"沿轴投影跨度"的比例，
    /// 因为渲染后端收的是一条有限长的轴线；而径向渐变的 <c>[0,1]</c>
    /// 在所有后端里的含义都已统一为"焦点到椭圆边界"，盒子尺寸变了偏移量却不变。
    /// 所以这里不做缩放，只保证调用方拿到的仍是排好序、钳过位的序列。
    /// </para>
    /// </summary>
    public IReadOnlyList<GradientStop> GradientStops { get; }

    /// <summary>本次投影所针对的包围盒尺寸（像素）。</summary>
    public Size Box { get; }

    /// <summary>
    /// 焦点与圆心是否重合。绘制管线可用它判断"要不要启用那套偏心近似路径"——
    /// 重合时是最常见也最精确的情形（等价于标准的两色径向渐变）。
    /// </summary>
    public bool IsOriginCentered => OriginPx.Equals(CenterPx);

    RadialGradientProjection(
        Point originPx,
        Point centerPx,
        double radiusXPx,
        double radiusYPx,
        Size box,
        IReadOnlyList<GradientStop> stops)
    {
        OriginPx = originPx;
        CenterPx = centerPx;
        RadiusXPx = radiusXPx;
        RadiusYPx = radiusYPx;
        Box = box;
        GradientStops = stops;
    }

    /// <summary>
    /// 把 <paramref name="brush"/> 投影到 <paramref name="box"/> 上。
    /// </summary>
    /// <remarks>
    /// 退化输入（尺寸为 0 / 非有限值，或算出的半径为 0）不抛异常：
    /// 半径钳到 0、像素点照常给出（可能重合），由渲染端判断跳过。
    /// </remarks>
    public static RadialGradientProjection Project(RadialGradientBrush brush, Size box)
    {
        // 相对坐标乘上盒子尺寸就是像素坐标 —— 与线性渐变同一套映射。
        double cx = brush.Center.X * box.Width;
        double cy = brush.Center.Y * box.Height;

        double ox = brush.Origin.X * box.Width;
        double oy = brush.Origin.Y * box.Height;

        // 半径是两个方向各自按自己的边长缩放，这就是"椭圆"在相对坐标下的含义。
        double rx = brush.RadiusX * box.Width;
        double ry = brush.RadiusY * box.Height;

        if (!IsFinite(cx) || !IsFinite(cy) || !IsFinite(ox) || !IsFinite(oy) ||
            !IsFinite(rx) || !IsFinite(ry))
        {
            // 尺寸本身非有限（理论上不该出现，Size.Infinite 只用于 Measure 约束，
            // 不会流到背景映射），保守收敛到"半径 0、点归零"，让渲染端跳过。
            return new RadialGradientProjection(Point.Zero, Point.Zero, 0d, 0d, box, brush.GradientStops);
        }

        if (rx <= 0d || ry <= 0d)
        {
            // 还没布局（宽或高为 0）—— 半径必然退化成 0，无法绘制。
            return new RadialGradientProjection(
                new Point(ox, oy), new Point(cx, cy), 0d, 0d, box, brush.GradientStops);
        }

        return new RadialGradientProjection(
            new Point(ox, oy), new Point(cx, cy), rx, ry, box, brush.GradientStops);
    }

    static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
