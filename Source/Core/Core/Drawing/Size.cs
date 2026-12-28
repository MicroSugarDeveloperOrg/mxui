namespace MicroSugar.Mxui;

/// <summary>
/// 平台无关的尺寸值类型。
///
/// netstandard2.0 下 System.Drawing / Windows.Foundation 均不可用，所以布局契约
/// 不能复用任何平台的 Size，必须自带一份 —— 与 <see cref="Media.Color"/> 同理。
/// 单位是逻辑像素（iOS 的 pt / Android 的 dp / Wasm 的 CSS px），不是物理像素。
/// </summary>
public readonly struct Size : IEquatable<Size>
{
    public double Width { get; }
    public double Height { get; }

    public Size(double width, double height)
    {
        Width = width;
        Height = height;
    }

    public static Size Zero => new(0d, 0d);

    /// <summary>
    /// 无穷大尺寸。Measure 传入的约束为无限时表示"该方向不受约束"
    /// （例如可滚动容器的滚动方向、StackPanel 的主轴方向）。
    /// </summary>
    public static Size Infinite => new(double.PositiveInfinity, double.PositiveInfinity);
    /// <summary>Standard Size.Infinity (same as <see cref="Infinite"/>).</summary>
    public static Size Infinity => Infinite;

    public bool IsEmpty => Width == 0d && Height == 0d;

    /// <summary>
    /// 扣掉四周 <see cref="Thickness"/> 后剩下的可用尺寸：宽减左右、高减上下，结果 &lt; 0 时钳到 0
    /// （负边距会让尺寸向外扩张，重叠布局合法，予以保留）。
    /// </summary>
    public Size Deflate(Thickness t) => new(
        Math.Max(0d, Width - t.Left - t.Right),
        Math.Max(0d, Height - t.Top - t.Bottom));

    public Size Intersect(Size other) => new(
        Math.Min(Width, other.Width),
        Math.Min(Height, other.Height));

    public Size Union(Size other) => new(
        Math.Max(Width, other.Width),
        Math.Max(Height, other.Height));

    public bool Equals(Size other) => Width == other.Width && Height == other.Height;
    public override bool Equals(object? obj) => obj is Size s && Equals(s);
    public override int GetHashCode() => (Width, Height).GetHashCode();
    public override string ToString() => $"{Width:0.##}x{Height:0.##}";

    public static bool operator ==(Size a, Size b) => a.Equals(b);
    public static bool operator !=(Size a, Size b) => !a.Equals(b);
}
