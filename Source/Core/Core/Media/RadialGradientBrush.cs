namespace MicroSugar.Mxui.Media;

using System.Collections.ObjectModel;

/// <summary>
/// 径向渐变画笔：从一个"焦点"向外辐射，从中心色平滑过渡到外围色（可以有多个色标）。
///
/// <para>
/// <b>几何用相对坐标表达</b>（与 <see cref="LinearGradientBrush"/> 同一套约定）：
/// <see cref="Center"/> / <see cref="RadiusX"/> / <see cref="RadiusY"/> / <see cref="Origin"/>
/// 都是相对元素自身包围盒的比例值 —— <c>(0,0)</c> 是左上角、<c>(1,1)</c> 是右下角。
/// 默认 <see cref="Center"/> = <c>(0.5,0.5)</c>、<see cref="RadiusX"/> =
/// <see cref="RadiusY"/> = <c>0.5</c>，也就是"以元素中心为圆心、恰好内切于包围盒的圆"。
/// 这个默认与 CSS <c>radial-gradient(closest-side, …)</c> 在正方形元素上的结果一致，
/// 也是市面上绝大多数"发光 / 高光 / 圆形按钮"效果想要的形状。
/// </para>
///
/// <para>
/// <b>为什么是"椭圆半径"而不是单一 radius</b>：包围盒极少是正方形。
/// 只给一个 <c>Radius</c> 就必须规定它是相对宽还是相对高，而两种约定在非正方形上
/// 会给出完全不同的椭圆（一个被压扁、一个被拉长）。拆成 <see cref="RadiusX"/> /
/// <see cref="RadiusY"/> 各自相对宽高，既消除了这个歧义，又正好对应
/// Android <c>RadialGradient</c> 的"两圆"形式与 CSS 的 <c>&lt;length-percentage&gt;{2}</c>。
/// 想要正圆就传 <c>RadiusX = RadiusY</c>（在非正方形元素上会得到一个像素级的正圆，
/// 因为两个方向各自按自己的尺寸缩放）—— 不传则默认是内切椭圆。
/// </para>
///
/// <para>
/// <b>色标偏移量的含义</b>：<c>0</c> = 焦点、<c>1</c> = 椭圆边界。两个方向<b>各自</b>
/// 按自己的半径线性缩放同一个偏移量，所以同一圈等值线上不会有色带断裂。
/// 中心到边界之间按椭圆半径归一化，边界之外一律是末色（与 CSS 一致）。
/// </para>
///
/// <para>
/// <b>色标规则</b>（都在构造时收口，保证八个平台画出同一个结果）：
/// <list type="bullet">
/// <item>至少 2 个色标 —— 1 个色标的"渐变"没有意义。不足则抛 <see cref="ArgumentException"/>。</item>
/// <item>构造时按偏移量<b>升序稳定排序</b>。同偏移量的两个色标先后决定了硬边画在哪一侧，
/// 不稳定排序会让同一份 Brush 每次渲染都不同（与线性渐变同理）。</item>
/// <item>偏移量超出 <c>[0,1]</c> 由 <see cref="GradientStop"/> 自身钳位。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>关于 <see cref="Origin"/>（焦点）</b>：默认等于 <see cref="Center"/>。
/// 绘制会话中，偏心焦点的 R2 几何沿焦点到外椭圆的射线采样，焦点必须严格位于椭圆内部。
/// 绘制后端应保留焦点几何，或明确拒绝不支持的请求；不得静默改成圆心或用近似焦点替代。
/// 原生控件的画刷映射能力由各平台桥另外定义，不能代替绘制会话的支持矩阵。
/// </para>
///
/// <para>
/// <b>命名提醒</b>：本类型不加框架前缀，与
/// WinUI 的 <c>Microsoft.UI.Xaml.Media.RadialGradientBrush</c>、
/// Android 的 <c>Android.Graphics.RadialGradient</c>（shader，非 Brush，不冲突）撞名。
/// 平台代码里请写全名。
/// </para>
/// </summary>
public sealed class RadialGradientBrush : Brush
{
    /// <summary>默认圆心：元素正中。相对坐标 <c>(0.5, 0.5)</c>。</summary>
    public static Point DefaultCenter => new(0.5, 0.5);

    /// <summary>
    /// 默认半径：<c>0.5</c>，即椭圆在两个方向上都恰好内切于包围盒。
    /// 注意它是<b>相对各自边长</b>的比值，所以非正方形元素上得到的是内切椭圆而非正圆。
    /// </summary>
    public const double DefaultRadius = 0.5;

    /// <summary>
    /// 圆心（相对坐标，<c>(0,0)</c> 左上、<c>(1,1)</c> 右下）。
    /// 允许越界 —— 越界即意味着圆心在元素之外，元素只截取到渐变的一部分。
    /// </summary>
    public Point Center { get; }

    /// <summary>
    /// 椭圆半径在 <b>X 方向</b>上的长度，相对元素<b>宽度</b>的比例。
    /// <c>0.5</c> = 左右各占一半（水平方向恰好内切）。
    /// </summary>
    public double RadiusX { get; }

    /// <summary>
    /// 椭圆半径在 <b>Y 方向</b>上的长度，相对元素<b>高度</b>的比例。
    /// <c>0.5</c> = 上下各占一半（垂直方向恰好内切）。
    /// </summary>
    public double RadiusY { get; }

    /// <summary>
    /// 渐变焦点（相对坐标）：色标 <c>0</c> 的颜色落在这一点上，而非圆心。
    ///
    /// <para>
    /// 默认等于 <see cref="Center"/>（焦点与圆心重合）。两者不相等时会得到
    /// "高光偏离圆心"的效果，但<b>iOS / macOS 画不出这个偏移</b>，
    /// 详见类型注释里的说明 —— 跨平台一致的画面就别动它。
    /// </para>
    /// </summary>
    public Point Origin { get; }

    /// <summary>
    /// 色标序列，已按偏移量升序排序（稳定）。至少两个元素。
    /// 偏移量 <c>0</c> 对应焦点、<c>1</c> 对应椭圆边界。
    /// </summary>
    /// <remarks>
    /// <b>为什么是 <c>ReadOnlyCollection</c> 而不是直接用数组</b>：
    /// 数组虽然能赋给 <see cref="IReadOnlyList{T}"/>，但调用方一句
    /// <c>(GradientStop[])brush.GradientStops</c> 就能把它转回来改写内部元素 ——
    /// 而 Brush 是不可变的值对象（见 <see cref="Brush"/> 的说明），
    /// 被外部改到之后 <see cref="Brush.GetHashCode"/> 会变，用作字典键的那份就再也找不回来了，
    /// 症状是"画面偶发变色且无法复现"。包一层是这里唯一的强制手段，
    /// 代价是一次分配（Brush 构造不频繁，值这个价）。
    /// </remarks>
    public IReadOnlyList<GradientStop> GradientStops { get; }

    /// <summary>How the gradient continues beyond its ends (standard GradientSpreadMethod): Pad extends the end colours,
    /// Reflect mirrors the gradient, Repeat restarts it.</summary>
    public GradientSpreadMethod SpreadMethod { get; init; }

    /// <summary>
    /// 最常用的两色构造：从 <paramref name="from"/>（中心）到 <paramref name="to"/>（外围），
    /// 几何取默认的"以元素中心为圆心、内切于包围盒的椭圆"。
    /// </summary>
    public RadialGradientBrush(Color from, Color to)
        : this(DefaultCenter, DefaultRadius, DefaultRadius, DefaultCenter,
               new GradientStop(0d, from), new GradientStop(1d, to))
    {
    }

    /// <summary>
    /// 多色标构造，几何取默认值。
    /// 偏移量不必排好序 —— 构造时会被稳定排序。
    /// </summary>
    public RadialGradientBrush(params GradientStop[] stops)
        : this(DefaultCenter, DefaultRadius, DefaultRadius, DefaultCenter, stops)
    {
    }

    /// <summary>
    /// 给几何的多色标构造，焦点自动等于圆心。
    /// 偏移量不必排好序 —— 构造时会被稳定排序。
    /// </summary>
    /// <exception cref="ArgumentException">色标少于两个，或半径为 0 / 非有限值。</exception>
    public RadialGradientBrush(Point center, double radiusX, double radiusY, params GradientStop[] stops)
        : this(center, radiusX, radiusY, center, stops)
    {
    }

    /// <summary>
    /// 完整构造：显式给圆心、椭圆半径、焦点与色标。
    /// 偏移量不必排好序 —— 构造时会被稳定排序。
    /// </summary>
    /// <exception cref="ArgumentException">
    /// 色标少于两个；圆心或焦点含非有限坐标；或某个半径为 0 / 负数 / 非有限值（半径为 0 的径向渐变退化成单点，
    /// 各平台对它的处理不一致 —— CSS 会当作 <c>closest-side</c> 重新推导半径、
    /// Android 会抛异常、GDI+ 会画成一块纯色 —— 故在入口直接拒绝，
    /// 避免同一份 Brush 在八个平台上得到八种结果）。
    /// </exception>
    public RadialGradientBrush(
        Point center,
        double radiusX,
        double radiusY,
        Point origin,
        params GradientStop[] stops)
    {
        if (stops is null || stops.Length < 2)
        {
            throw new ArgumentException(
                "径向渐变至少需要 2 个色标。单色请用 SolidColorBrush。",
                nameof(stops));
        }

        if (!IsUsableRadius(radiusX))
        {
            throw new ArgumentException(
                $"X 方向半径必须是大于 0 的有限值，实际为 {radiusX}。",
                nameof(radiusX));
        }

        if (!IsUsableRadius(radiusY))
        {
            throw new ArgumentException(
                $"Y 方向半径必须是大于 0 的有限值，实际为 {radiusY}。",
                nameof(radiusY));
        }

        if (!IsFinite(center))
        {
            throw new ArgumentException(
                $"圆心必须使用有限坐标，实际为 {center}。",
                nameof(center));
        }

        if (!IsFinite(origin))
        {
            throw new ArgumentException(
                $"焦点必须使用有限坐标，实际为 {origin}。",
                nameof(origin));
        }

        Center = center;
        RadiusX = radiusX;
        RadiusY = radiusY;
        Origin = origin;

        // 稳定排序（OrderBy 是稳定的）—— 理由同 LinearGradientBrush：
        // 同偏移量的先后决定硬边朝向，不稳定排序会让同一份 Brush 每次构造出不同结果。
        // 外面包一层 ReadOnlyCollection 是为了堵住"把 IReadOnlyList 转回数组再改"这条路。
        GradientStops = new ReadOnlyCollection<GradientStop>(stops.OrderBy(s => s.Offset).ToArray());
    }

    static bool IsUsableRadius(double value)
        => !double.IsNaN(value) && !double.IsInfinity(value) && value > 0d;

    static bool IsFinite(Point point)
        => !double.IsNaN(point.X) && !double.IsInfinity(point.X) &&
           !double.IsNaN(point.Y) && !double.IsInfinity(point.Y);

    /// <inheritdoc />
    protected override bool EqualsCore(Brush other)
    {
        if (other is not RadialGradientBrush gradient) return false;
        if (!Center.Equals(gradient.Center)) return false;
        if (RadiusX != gradient.RadiusX) return false;
        if (RadiusY != gradient.RadiusY) return false;
        if (!Origin.Equals(gradient.Origin)) return false;
        if (GradientStops.Count != gradient.GradientStops.Count) return false;

        for (int i = 0; i < GradientStops.Count; i++)
        {
            if (!GradientStops[i].Equals(gradient.GradientStops[i])) return false;
        }

        return SpreadMethod == gradient.SpreadMethod;
    }

    /// <inheritdoc />
    protected override int GetHashCodeCore()
    {
        // 刻意不用 System.HashCode —— 它是 .NET Standard 2.1 才有的类型，
        // 而 Core 的目标框架是 netstandard2.0。手写组合与 LinearGradientBrush 保持一致。
        unchecked
        {
            int hash = Center.GetHashCode();
            hash = (hash * 397) ^ RadiusX.GetHashCode();
            hash = (hash * 397) ^ RadiusY.GetHashCode();
            hash = (hash * 397) ^ Origin.GetHashCode();
            foreach (var stop in GradientStops) hash = (hash * 397) ^ stop.GetHashCode();
            hash = (hash * 397) ^ (int)SpreadMethod;
            return hash;
        }
    }

    /// <inheritdoc />
    public override string ToString()
        => $"RadialGradientBrush(center={Center} r={RadiusX:0.###},{RadiusY:0.###} origin={Origin} " +
           $"[{string.Join(", ", GradientStops)}])";
}
