namespace MicroSugar.Mxui.Media;

/// <summary>
/// 渐变上的一个色标：在渐变轴的某个位置放一个颜色。
///
/// <para>
/// <b>偏移量是相对值</b>：0 表示渐变轴的起点、1 表示终点，与
/// <see cref="LinearGradientBrush.StartPoint"/> / <see cref="LinearGradientBrush.EndPoint"/>
/// 用的是同一套相对坐标系。所以「色标 0 → 色标 1」正好铺满起止点之间的那段轴，
/// 与元素的实际像素尺寸无关。
/// </para>
///
/// <para>
/// <b>构造时会自动收敛</b>：偏移量被钳到 <c>[0, 1]</c>，<c>NaN</c> 按 0 处理。
/// 这样做的理由是<b>跨平台视觉一致性</b> ——
/// 同样的 Brush 在八个平台上必须画出同样的东西，而各平台对越界偏移量的处理并不一致
/// （有的钳位、有的外推、有的直接抛）。与其在每个平台各写一遍收敛逻辑，
/// 不如在值对象构造时收口一次。属于"能不抛就不抛"的一贯态度。
/// </para>
/// </summary>
public readonly struct GradientStop : IEquatable<GradientStop>
{
    /// <summary>在渐变轴上的位置，已收敛到 <c>[0, 1]</c>。</summary>
    public double Offset { get; }

    /// <summary>该位置的颜色。带 alpha 通道，含义与 <see cref="Color"/> 一致。</summary>
    public Color Color { get; }

    public GradientStop(double offset, Color color)
    {
        // NaN 必须先处理：它与任何值比较都返回 false，会静默穿过下面两个范围判断。
        if (double.IsNaN(offset)) offset = 0d;
        Offset = offset < 0d ? 0d : offset > 1d ? 1d : offset;
        Color = color;
    }

    /// <summary>
    /// 便捷构造：位置 + RGB（不透明）。
    /// <c>new GradientStop(0.5, 255, 0, 0)</c> 比多套一层 <see cref="Media.Color"/> 少点噪音。
    /// </summary>
    public GradientStop(double offset, byte r, byte g, byte b)
        : this(offset, new Color(255, r, g, b))
    {
    }

    /// <summary>便捷构造：位置 + ARGB。</summary>
    public GradientStop(double offset, byte a, byte r, byte g, byte b)
        : this(offset, new Color(a, r, g, b))
    {
    }

    public bool Equals(GradientStop other) => Offset == other.Offset && Color == other.Color;

    public override bool Equals(object? obj) => obj is GradientStop s && Equals(s);

    public override int GetHashCode() => (Offset, Color).GetHashCode();

    public override string ToString() => $"{Offset:0.###}:{Color}";
}
