namespace MicroSugar.Mxui.Media;

/// <summary>
/// <see cref="LinearGradientBrush"/> 在某个<b>具体尺寸</b>的包围盒上的投影结果。
///
/// <para>
/// <b>为什么需要这一步</b>：<see cref="LinearGradientBrush"/> 用的是"相对坐标 + 相对偏移量"
/// （与尺寸无关），而平台要的是"往哪儿画、从哪儿到哪儿"（与尺寸有关）。
/// 更麻烦的是这个换算<b>不只是乘一下宽高</b>：渐变轴在盒内实际覆盖的范围
/// 取决于方向与盒子的宽高比 —— 同一个 <c>(0,0) → (1,1)</c>，
/// 在正方形盒子上是对角线，在 400×100 的盒子上是另一条更平缓的线。
/// 而各渲染后端（CSS 的 <c>linear-gradient</c>、Android 的 <c>LinearGradient</c> shader、
/// GDI+ 的 <c>LinearGradientBrush</c>）都只接受"角度 / 起止点 + 沿途比例"这种形式。
/// </para>
///
/// <para>
/// 所以把这段几何统一收在这里，产出一份<b>与平台无关、可直接被渲染后端消费</b>的结果：
/// 方向单位向量、角度、以及重采样到 <c>[0, 1]</c> 的色标。
/// 自绘渲染器将来也会用到它 —— 这正是 <see cref="Brush"/> 注释里说的
/// "翻译成一串绘制指令"那一步的第一段。
/// </para>
///
/// <para>
/// <b>语义与 WPF / WinUI 完全一致</b>：色标 offset = t 的颜色落在
/// <c>StartPoint + t × (EndPoint − StartPoint)</c> 这个点上（按盒子的实际像素尺寸算）。
/// 于是"渐变只占盒子一部分、其余是末色"这类效果也能被正确翻译，
/// 而不是被简化成"轴铺满盒子"。
/// </para>
///
/// <para>
/// <b>精确性的边界（2026-09 修正，依据 WinForms 像素级实测）</b>：重采样结果会被钳到 <c>[0, 1]</c>。
/// 可以证明：<b>只要盒子在渐变轴上的投影跨度不小于整条渐变轴</b>
/// （等价于 <c>t</c> 在盒内的极值区间包含 <c>[0, 1]</c>），钳位就不会真的发生，
/// 结果与 WPF / WinUI 逐像素一致。常见的两类用法都落在这个条件里：
/// <list type="bullet">
/// <item>"渐变只占元素一部分"（如 <c>(0,0) → (0,0.3)</c>）—— 起止点都在盒内；</item>
/// <item>"渐变铺满元素"（如 <c>(0,0) → (1,1)</c>）—— 起止点正好落在盒子边界上。</item>
/// </list>
/// </para>
///
/// <para>
/// 会失真的只有一种输入：<b>渐变轴比盒子在该方向上的投影跨度更长</b>（例如 <c>(0,0) → (2,0)</c>，
/// 本意是"盒子只显示整条渐变的前一半"）。此时盒子在轴上的投影范围比 <c>[0, 1]</c> 窄，
/// 超出部分被钳位，表现为<b>端色提前到位、整条渐变被拉伸铺满盒子</b>
/// （该显示中间混色处显示了端色）。
/// 之所以选择钳位而不是"把越界色标原样写成 CSS 的 200%"：后者虽然标准 CSS 支持，
/// 但各平台的 CSS 引擎对越界百分比的处理未必一致，而"八个平台画出同一个结果"
/// 是这套设计的第一优先。本轮先保证一致，精确性留待后面单独处理。
/// </para>
/// </summary>
public readonly struct LinearGradientProjection
{
    /// <summary>
    /// 渐变方向的单位向量，<b>屏幕坐标</b>（X 向右、Y 向下），与 <see cref="Point"/> 一致。
    /// </summary>
    public Point Direction { get; }

    /// <summary>
    /// 渐变方向的角度，单位度，<b><c>0</c> 表示指向正上方、顺时针增大</b>。
    ///
    /// <para>
    /// 这是 CSS <c>linear-gradient</c>、Android <c>LinearGradient.Orientation</c>
    /// 与 GDI+ <c>LinearGradientBrush</c> 共同的约定，所以放在这里当作便捷值，
    /// 免得每个后端各自再算一次 <c>atan2</c>。需要原始向量时用 <see cref="Direction"/>。
    /// </para>
    /// </summary>
    public double AngleDegrees { get; }

    /// <summary>
    /// 色标，已重采样为"沿包围盒在渐变轴上的投影范围"所占的比例：
    /// <c>0</c> = 盒子在渐变轴上的最靠前处，<c>1</c> = 最靠后处。
    /// 颜色与数量与源 Brush 一致，只是偏移量被换算了。
    /// </summary>
    public IReadOnlyList<GradientStop> GradientStops { get; }

    /// <summary>
    /// 本次投影所针对的包围盒尺寸（像素）。
    /// </summary>
    public Size Box { get; }

    /// <summary>
    /// 渐变轴在盒子上实际覆盖的那一段的<b>长度</b>（像素），也就是 CSS 里
    /// <c>linear-gradient</c> 的"渐变线长度"：<c>|W·dx| + |H·dy|</c>。
    ///
    /// <para>
    /// 它的推导来自"盒子关于自己的中心对称"：盒子四角在轴上的投影区间以中心的投影为中点，
    /// 区间长度 = <c>range × |轴向量|</c>，代入 <c>range</c> 的定义化简后正好是这个式子。
    /// <see cref="AxisStart"/> / <see cref="AxisEnd"/> 就是拿它算出来的。
    /// </para>
    /// </summary>
    public double AxisLength => Box.Width * Math.Abs(Direction.X) + Box.Height * Math.Abs(Direction.Y);

    /// <summary>
    /// 渐变轴覆盖段在盒子里的<b>像素坐标</b>起点（盒子左上角为原点）。
    ///
    /// <para>
    /// 这就是色标 <c>0</c> 的落点，也是渲染后端该拿的"轴线起点"：
    /// GDI+ 的 <c>LinearGradientBrush(point1, point2, …)</c>、Android 的
    /// <c>LinearGradient(x0, y0, x1, y1, …)</c> 都收这种形式，
    /// 而 CSS / WinUI / CAGradientLayer 收的是相对坐标，用不到这两个值。
    /// </para>
    ///
    /// <para>
    /// <b>退化时轴长为 0</b>（盒子尺寸为 0 的"还没布局"状态），此时两点重合 ——
    /// 渲染端必须自行跳过绘制：GDI+ 的渐变画笔在两点重合时会直接抛
    /// <see cref="ArgumentException"/>，硬画还会在八个平台上得到八种结果。
    /// </para>
    /// </summary>
    public Point AxisStart
    {
        get
        {
            double half = AxisLength / 2d;
            return new Point(
                Box.Width / 2d - half * Direction.X,
                Box.Height / 2d - half * Direction.Y);
        }
    }

    /// <summary>渐变轴覆盖段的像素坐标终点，与 <see cref="AxisStart"/> 相对。色标 <c>1</c> 的落点。</summary>
    public Point AxisEnd
    {
        get
        {
            double half = AxisLength / 2d;
            return new Point(
                Box.Width / 2d + half * Direction.X,
                Box.Height / 2d + half * Direction.Y);
        }
    }

    LinearGradientProjection(Point direction, double angleDegrees, Size box, IReadOnlyList<GradientStop> stops)
    {
        Direction = direction;
        AngleDegrees = angleDegrees;
        Box = box;
        GradientStops = stops;
    }

    /// <summary>
    /// 把 <paramref name="brush"/> 投影到 <paramref name="box"/> 上。
    /// </summary>
    /// <remarks>
    /// 退化输入（尺寸为 0 / 非有限值）不抛异常，而是按"方向沿用、色标不重采样"返回 ——
    /// 与 <see cref="IBackgroundSetter"/> 的"绝不抛"契约保持一致：
    /// 一个为 0 的尺寸通常只是"还没布局"，不该让设置背景变成崩溃。
    /// 调用方拿到结果后照常画，等真正布局完成再用真实尺寸算一次即可。
    /// </remarks>
    public static LinearGradientProjection Project(LinearGradientBrush brush, Size box)
    {
        // 渐变轴的向量（像素）。X 乘宽、Y 乘高 —— 相对坐标正是这么定义到盒子上的。
        double dx = brush.EndPoint.X - brush.StartPoint.X;
        double dy = brush.EndPoint.Y - brush.StartPoint.Y;
        double vx = dx * box.Width;
        double vy = dy * box.Height;

        double lengthSquared = vx * vx + vy * vy;

        if (!IsUsable(box.Width) || !IsUsable(box.Height) ||
            !IsFinite(vx) || !IsFinite(vy) || lengthSquared <= 0d)
        {
            // 算不出方向（尺寸为 0 时轴可能被压成一个点）：
            // 沿用"从左到右"这个默认方向，色标原样返回。
            // 此时 AxisLength = 0、AxisStart 与 AxisEnd 重合，渲染端应跳过绘制。
            return new LinearGradientProjection(new Point(1d, 0d), 90d, box, brush.GradientStops);
        }

        double length = Math.Sqrt(lengthSquared);
        var direction = new Point(vx / length, vy / length);

        // 屏幕坐标（Y 向下）里，角度 θ 对应方向 (sinθ, -cosθ)。
        // 反解：sinθ = ux，cosθ = -uy。
        double angle = NormalizeDegrees(Math.Atan2(direction.X, -direction.Y) * 180d / Math.PI);

        // 把盒子四角投影到渐变轴上，取极值 —— 这就是盒子在轴上的实际跨度，
        // 也正是渲染后端"0% 到 100%"所覆盖的范围。
        double originX = brush.StartPoint.X * box.Width;
        double originY = brush.StartPoint.Y * box.Height;

        double min = double.MaxValue;
        double max = double.MinValue;
        for (int i = 0; i < 4; i++)
        {
            double cx = (i & 1) == 0 ? 0d : box.Width;
            double cy = (i & 2) == 0 ? 0d : box.Height;

            // t 是"点在渐变轴上的相对位置"：t=0 在 StartPoint、t=1 在 EndPoint。
            double t = ((cx - originX) * vx + (cy - originY) * vy) / lengthSquared;
            if (t < min) min = t;
            if (t > max) max = t;
        }

        double range = max - min;
        if (!IsFinite(range) || range <= 0d)
        {
            return new LinearGradientProjection(direction, angle, box, brush.GradientStops);
        }

        var stops = new GradientStop[brush.GradientStops.Count];
        for (int i = 0; i < stops.Length; i++)
        {
            var source = brush.GradientStops[i];
            // 越界由 GradientStop 自身钳位 —— 当起止点落在盒子之外时，
            // 端色本来就应该停在盒子边缘，钳位正好是那个语义。
            stops[i] = new GradientStop((source.Offset - min) / range, source.Color);
        }

        return new LinearGradientProjection(direction, angle, box, stops);
    }

    static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    static bool IsUsable(double value) => IsFinite(value) && value > 0d;

    static double NormalizeDegrees(double degrees)
    {
        double result = degrees % 360d;
        return result < 0d ? result + 360d : result;
    }
}
