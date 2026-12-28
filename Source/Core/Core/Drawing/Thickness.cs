namespace MicroSugar.Mxui;

/// <summary>
/// 四周的边距（逻辑像素）：Left / Top / Right / Bottom。
///
/// <para>语义与 WPF / MAUI 的 <c>Thickness</c> 一致：它是"视图外部、与父容器之间的间隙"，
/// 由视图<b>自己</b>在 Measure 与 Arrange 阶段扣掉 —— 父容器和桥接层都不需要感知它
/// （见 <see cref="View.Measure"/> / <see cref="View.Arrange"/>）。</para>
///
/// <para>允许负值（与 MAUI 一致，用来做重叠布局）；越界的正边距在 Deflate 里被钳到 0，
/// 不会把约束算成负数。</para>
/// </summary>
public readonly struct Thickness : IEquatable<Thickness>
{
    public double Left { get; }
    public double Top { get; }
    public double Right { get; }
    public double Bottom { get; }

    public Thickness(double left, double top, double right, double bottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    /// <summary>四边同值（如 <c>Margin = 10</c>）。</summary>
    public Thickness(double uniform) : this(uniform, uniform, uniform, uniform)
    {
    }

    /// <summary>水平 / 垂直分别同值（如 <c>new Thickness(5, 10)</c> = 左右 5、上下 10）。</summary>
    public Thickness(double horizontal, double vertical)
        : this(horizontal, vertical, horizontal, vertical)
    {
    }

    public static Thickness Zero => new(0d);

    public bool IsZero => Left == 0d && Top == 0d && Right == 0d && Bottom == 0d;

    public bool IsUniform => Left == Top && Top == Right && Right == Bottom;

    public double Max => Math.Max(Math.Max(Left, Top), Math.Max(Right, Bottom));

    public Thickness Scale(double factor) => new(Left * factor, Top * factor, Right * factor, Bottom * factor);

    /// <summary>左右之和。</summary>
    public double Horizontal => Left + Right;

    /// <summary>上下之和。</summary>
    public double Vertical => Top + Bottom;

    public static implicit operator Thickness(double uniform) => new(uniform);

    public bool Equals(Thickness other) =>
        Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;

    public override bool Equals(object? obj) => obj is Thickness t && Equals(t);
    public override int GetHashCode() => (Left, Top, Right, Bottom).GetHashCode();
    public override string ToString() => $"{Left:0.##},{Top:0.##},{Right:0.##},{Bottom:0.##}";

    public static bool operator ==(Thickness a, Thickness b) => a.Equals(b);
    public static bool operator !=(Thickness a, Thickness b) => !a.Equals(b);
}
