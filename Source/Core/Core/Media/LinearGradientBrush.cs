namespace MicroSugar.Mxui.Media;

using System.Collections.ObjectModel;

/// <summary>
/// 线性渐变画笔：沿着一条"渐变轴"从起点色平滑过渡到终点色（可以有多个色标）。
///
/// <para>
/// <b>几何用相对坐标表达</b>：<see cref="StartPoint"/> / <see cref="EndPoint"/> 都是
/// 相对元素自身包围盒的比例值 —— <c>(0,0)</c> 是左上角、<c>(1,1)</c> 是右下角。
/// 默认 <c>(0,0.5) → (1,0.5)</c>，即从左到右横向铺满，这也是 CSS
/// <c>linear-gradient(to right, …)</c> 的默认方向。
/// </para>
///
/// <para>
/// 选相对坐标而不是"一个角度"，有三个理由：
/// <list type="number">
/// <item>它是 WinUI <c>LinearGradientBrush</c>、WPF、iOS <c>CAGradientLayer</c>
/// 的原生坐标模型 —— 这三个平台可以零换算直接落地。</item>
/// <item>表达力更强：渐变轴不必铺满元素 —— 起止点可以只覆盖一部分
/// （例如 <c>(0,0) → (0,0.3)</c>，渐变只占上方三成、其余是末色），
/// 也可以延伸到元素之外。纯角度模型只能表达"轴铺满整块"这一种。
/// <b>但请注意</b>：渐变轴比元素在该方向上的投影跨度更长时（元素只截取到整条渐变的一段），
/// 各平台会做钳位近似，见 <see cref="LinearGradientProjection"/> 的精确性边界一节。</item>
/// <item>角度模型是"轴铺满包围盒"的隐式约定，一旦平台对该约定的解释有细微差别
/// （CSS 的渐变轴长度是投影长度，与几何向量长度并不相等），八个平台就会出现视觉漂移。
/// 明确的起止点不会给解释留空间。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>色标规则</b>（都在构造时收口，保证八个平台画出同一个结果）：
/// <list type="bullet">
/// <item>至少 2 个色标 —— 1 个色标的"渐变"没有意义，早失败好过在八个平台上
/// 得到八种"看起来像纯色但不一定是"的结果。不足则抛 <see cref="ArgumentException"/>。</item>
/// <item>构造时按偏移量<b>升序稳定排序</b>。用稳定排序是因为偏移量相同的两个色标
/// 顺序决定了硬边（hard stop）画在哪一侧，不稳定排序会让同一份 Brush 每次渲染都不同。</item>
/// <item>偏移量超出 <c>[0,1]</c> 由 <see cref="GradientStop"/> 自身钳位。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>平台落地现状（2026-09）</b>：八个平台的<b>容器</b>都已实现线性渐变，分三条路：
/// <list type="bullet">
/// <item><b>零换算</b> —— WinUI（原生 <c>LinearGradientBrush</c>）、iOS / macOS
/// （<c>CAGradientLayer</c>）：这几个平台的坐标模型本来就是"0~1 相对坐标 + <c>[0,1]</c> 色标"，
/// 与 Mxui 同构，连 <see cref="LinearGradientProjection"/> 都用不上。</item>
/// <item><b>CSS</b> —— GTK3 / GTK4 / Wasm 写 <c>linear-gradient(&lt;角度&gt;deg, …)</c>，
/// 角度与色标比例由 <see cref="LinearGradientProjection"/> 统一换算。</item>
/// <item><b>绘制管线</b> —— WinForms（GDI+ 画笔 + <c>Paint</c> 自绘）、Android
/// （<c>LinearGradient</c> shader）：两者收的都是"两个<b>像素</b>端点 + 沿途比例"，
/// 端点取自 <see cref="LinearGradientProjection.AxisStart"/> / <see cref="LinearGradientProjection.AxisEnd"/>。</item>
/// </list>
/// 还没做的是<b>窗口</b>级渐变：八个平台的 <c>WindowHandler</c> 对渐变一律降级为
/// 「不干预」，阻塞在"窗口填充 vs 窗口材质（Backdrop）谁优先"这条边界上。
/// </para>
///
/// <para>
/// <b>命名提醒</b>：本类型不加框架前缀，因此与
/// WinForms 的 <c>System.Drawing.Drawing2D.LinearGradientBrush</c>、
/// WinUI 的 <c>Microsoft.UI.Xaml.Media.LinearGradientBrush</c> 撞名（CS0104）。
/// 平台代码里请写全名。
/// </para>
/// </summary>
public sealed class LinearGradientBrush : Brush
{
    /// <summary>默认起点：左中。等价于 CSS 的 <c>to right</c>。</summary>
    public static Point DefaultStartPoint => new(0d, 0.5);

    /// <summary>默认终点：右中。</summary>
    public static Point DefaultEndPoint => new(1d, 0.5);

    /// <summary>
    /// 渐变轴起点（相对坐标，<c>(0,0)</c> 左上、<c>(1,1)</c> 右下）。
    /// 允许越界 —— 越界即意味着渐变只覆盖元素的一部分。
    /// </summary>
    public Point StartPoint { get; }

    /// <summary>渐变轴终点（相对坐标，规则同 <see cref="StartPoint"/>）。</summary>
    public Point EndPoint { get; }

    /// <summary>
    /// 色标序列，已按偏移量升序排序（稳定）。至少两个元素。
    /// </summary>
    /// <remarks>
    /// <b>为什么是 <c>ReadOnlyCollection</c> 而不是直接用数组</b>：
    /// 数组虽然能赋给 <see cref="IReadOnlyList{T}"/>，但调用方一句
    /// <c>(GradientStop[])brush.GradientStops</c> 就能把它转回来改写内部元素 ——
    /// 而 Brush 是不可变的值对象（见 <see cref="Brush"/> 的说明），
    /// 被外部改到之后 <see cref="Brush.GetHashCode"/> 会变，用作字典键的那份就再也找不回来了。
    /// 这是与 <see cref="RadialGradientBrush"/> 对称的同一条约定。
    /// </remarks>
    public IReadOnlyList<GradientStop> GradientStops { get; }

    /// <summary>How the gradient continues beyond its ends (standard GradientSpreadMethod): Pad extends the end colours,
    /// Reflect mirrors the gradient, Repeat restarts it.</summary>
    public GradientSpreadMethod SpreadMethod { get; init; }

    /// <summary>
    /// 最常用的两色构造：从 <paramref name="from"/> 到 <paramref name="to"/>，方向取默认的从左到右。
    /// </summary>
    public LinearGradientBrush(Color from, Color to)
        : this(DefaultStartPoint, DefaultEndPoint, new GradientStop(0d, from), new GradientStop(1d, to))
    {
    }

    /// <summary>
    /// 多色标构造，方向取默认的从左到右。
    /// 偏移量不必排好序 —— 构造时会被稳定排序。
    /// </summary>
    public LinearGradientBrush(params GradientStop[] stops)
        : this(DefaultStartPoint, DefaultEndPoint, stops)
    {
    }

    /// <summary>
    /// 完整构造：显式给渐变轴与色标。
    /// 偏移量不必排好序 —— 构造时会被稳定排序。
    /// </summary>
    /// <exception cref="ArgumentException">
    /// 色标少于两个，起止点含非有限坐标，或起止点重合（渐变轴长度为 0，各平台对它的处理不一致，
    /// 会画出随平台而变的"某种纯色"，故在入口直接拒绝）。
    /// </exception>
    public LinearGradientBrush(Point startPoint, Point endPoint, params GradientStop[] stops)
    {
        if (stops is null || stops.Length < 2)
        {
            throw new ArgumentException(
                "线性渐变至少需要 2 个色标。单色请用 SolidColorBrush。",
                nameof(stops));
        }

        if (!IsFinite(startPoint))
        {
            throw new ArgumentException(
                $"渐变起点必须使用有限坐标，实际为 {startPoint}。",
                nameof(startPoint));
        }

        if (!IsFinite(endPoint))
        {
            throw new ArgumentException(
                $"渐变终点必须使用有限坐标，实际为 {endPoint}。",
                nameof(endPoint));
        }

        if (startPoint.Equals(endPoint))
        {
            throw new ArgumentException(
                $"起止点重合（{startPoint}），渐变轴长度为 0。请给一个非零长度的方向。",
                nameof(endPoint));
        }

        StartPoint = startPoint;
        EndPoint = endPoint;

        // 稳定排序（OrderBy 是稳定的）—— 偏移量相同的两个色标的先后决定了硬边在哪一侧，
        // 用不稳定的 Array.Sort 会让同一份 Brush 每次构造出不同结果。
        // 外面包一层 ReadOnlyCollection 是为了堵住"把 IReadOnlyList 转回数组再改"这条路。
        GradientStops = new ReadOnlyCollection<GradientStop>(stops.OrderBy(s => s.Offset).ToArray());
    }

    private static bool IsFinite(Point point)
        => !double.IsNaN(point.X) && !double.IsInfinity(point.X) &&
           !double.IsNaN(point.Y) && !double.IsInfinity(point.Y);

    /// <inheritdoc />
    protected override bool EqualsCore(Brush other)
    {
        if (other is not LinearGradientBrush gradient) return false;
        if (!StartPoint.Equals(gradient.StartPoint)) return false;
        if (!EndPoint.Equals(gradient.EndPoint)) return false;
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
        // 而 Core 的目标框架是 netstandard2.0。手写组合与 Color / Rect 的写法保持一致。
        unchecked
        {
            int hash = StartPoint.GetHashCode();
            hash = (hash * 397) ^ EndPoint.GetHashCode();
            foreach (var stop in GradientStops) hash = (hash * 397) ^ stop.GetHashCode();
            hash = (hash * 397) ^ (int)SpreadMethod;
            return hash;
        }
    }

    /// <inheritdoc />
    public override string ToString()
        => $"LinearGradientBrush({StartPoint}->{EndPoint} [{string.Join(", ", GradientStops)}])";
}
