namespace MicroSugar.Mxui;

/// <summary>
/// 四角的圆角半径（逻辑像素）：TopLeft / TopRight / BottomRight / BottomLeft。
///
/// <para>
/// 语义与 WPF / MAUI 的 <c>CornerRadius</c> 一致，<b>角的顺序是顺时针</b>：
/// 左上 → 右上 → 右下 → 左下；CSS 圆角同样按此顺序。
/// </para>
///
/// <para>
/// <b>为什么单独一个类型而不是复用 <see cref="Thickness"/></b>：
/// Thickness 是"四条边"，CornerRadius 是"四个角"（顺时针）。
/// 既有构造函数将每个角的水平/垂直半径设为同值；八参数构造支持自绘椭圆圆角。
/// 复用同一个类型会让
/// <c>border.CornerRadius = new Thickness(1, 2, 3, 4)</c> 编译通过但含义错位，
/// 而"读代码时看不出错"正是最贵的那种 bug。名字分开之后，参数含义在类型上就固定了。
/// </para>
///
/// <para>
/// <b>负值在平台侧钳到 0</b>，构造时不做拦截 —— 与 <see cref="Thickness"/> 允许负值、
/// 由 <c>Deflate</c> 钳制的既有做法一致：入口不拦，落地点收敛。
/// </para>
/// </summary>
public readonly struct CornerRadius : IEquatable<CornerRadius>
{
    public double TopLeft { get; }
    public double TopRight { get; }
    public double BottomRight { get; }
    public double BottomLeft { get; }
    public double TopLeftY { get; }
    public double TopRightY { get; }
    public double BottomRightY { get; }
    public double BottomLeftY { get; }
    /// <summary>Horizontal and vertical corner radii differ.</summary>
    public bool IsElliptical => TopLeft != TopLeftY || TopRight != TopRightY || BottomRight != BottomRightY || BottomLeft != BottomLeftY;

    public CornerRadius(double topLeft, double topRight, double bottomRight, double bottomLeft)
        : this(topLeft, topRight, bottomRight, bottomLeft, topLeft, topRight, bottomRight, bottomLeft)
    { }

    /// <summary>Clockwise horizontal radii followed by clockwise vertical radii.</summary>
    public CornerRadius(double topLeft, double topRight, double bottomRight, double bottomLeft,
        double topLeftY, double topRightY, double bottomRightY, double bottomLeftY)
    {
        TopLeft = topLeft;
        TopRight = topRight;
        BottomRight = bottomRight;
        BottomLeft = bottomLeft;
        TopLeftY = topLeftY; TopRightY = topRightY; BottomRightY = bottomRightY; BottomLeftY = bottomLeftY;
    }

    /// <summary>四角同值（如 <c>CornerRadius = 8</c>）。</summary>
    public CornerRadius(double uniform)
        : this(uniform, uniform, uniform, uniform)
    {
    }

    /// <summary>
    /// 对角同值：<paramref name="topLeftBottomRight"/> 给左上与右下，
    /// <paramref name="topRightBottomLeft"/> 给右上与左下。
    /// </summary>
    public CornerRadius(double topLeftBottomRight, double topRightBottomLeft)
        : this(topLeftBottomRight, topRightBottomLeft, topLeftBottomRight, topRightBottomLeft)
    {
    }

    public static CornerRadius Zero => new(0d);

    /// <summary>
    /// 是否四角都为 0 —— <b>平台侧不需要处理圆角的快路径判据</b>。
    ///
    /// <para>
    /// 之所以值得单开一个属性：圆角一旦非 0，很多平台就不能再用"原生填充色"那条路
    /// （WinForms 的 <c>BackColor</c> 画不出圆角），必须切到自绘。
    /// 平台 handler 用本属性把"方角"这个绝大多数情况和一个 4 次比较短路掉。
    /// </para>
    /// </summary>
    public bool IsZero => TopLeft == 0d && TopRight == 0d && BottomRight == 0d && BottomLeft == 0d && TopLeftY == 0d && TopRightY == 0d && BottomRightY == 0d && BottomLeftY == 0d;

    /// <summary>四角中的最大值 —— 需要"取一个代表值"时用（如判断是否有任何圆角、上报最紧的约束）。</summary>
    public double Max => Math.Max(Math.Max(Math.Max(TopLeft, TopRight), Math.Max(BottomRight, BottomLeft)), Math.Max(Math.Max(TopLeftY, TopRightY), Math.Max(BottomRightY, BottomLeftY)));
    public CornerRadius Scale(double factor) => new(TopLeft * factor, TopRight * factor, BottomRight * factor, BottomLeft * factor,
        TopLeftY * factor, TopRightY * factor, BottomRightY * factor, BottomLeftY * factor);
    public CornerRadius Deflate(double inset) => new(Math.Max(0, TopLeft - inset), Math.Max(0, TopRight - inset), Math.Max(0, BottomRight - inset), Math.Max(0, BottomLeft - inset),
        Math.Max(0, TopLeftY - inset), Math.Max(0, TopRightY - inset), Math.Max(0, BottomRightY - inset), Math.Max(0, BottomLeftY - inset));

    public CornerRadius Deflate(Thickness inset) => new(
        Math.Max(0, TopLeft - inset.Left), Math.Max(0, TopRight - inset.Right),
        Math.Max(0, BottomRight - inset.Right), Math.Max(0, BottomLeft - inset.Left),
        Math.Max(0, TopLeftY - inset.Top), Math.Max(0, TopRightY - inset.Top),
        Math.Max(0, BottomRightY - inset.Bottom), Math.Max(0, BottomLeftY - inset.Bottom));

    public static implicit operator CornerRadius(double uniform) => new(uniform);

    public bool Equals(CornerRadius other) =>
        TopLeft == other.TopLeft
        && TopRight == other.TopRight
        && BottomRight == other.BottomRight
        && BottomLeft == other.BottomLeft && TopLeftY == other.TopLeftY && TopRightY == other.TopRightY && BottomRightY == other.BottomRightY && BottomLeftY == other.BottomLeftY;

    public override bool Equals(object? obj) => obj is CornerRadius c && Equals(c);

    public override int GetHashCode() => (TopLeft, TopRight, BottomRight, BottomLeft, TopLeftY, TopRightY, BottomRightY, BottomLeftY).GetHashCode();

    public override string ToString() =>
        $"{TopLeft:0.##},{TopRight:0.##},{BottomRight:0.##},{BottomLeft:0.##}" + (IsElliptical ? $" / {TopLeftY:0.##},{TopRightY:0.##},{BottomRightY:0.##},{BottomLeftY:0.##}" : "");

    public static bool operator ==(CornerRadius a, CornerRadius b) => a.Equals(b);
    public static bool operator !=(CornerRadius a, CornerRadius b) => !a.Equals(b);
}
