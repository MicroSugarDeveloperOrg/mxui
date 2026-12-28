namespace MicroSugar.Mxui;

/// <summary>
/// 平台无关的矩形值类型（相对父容器的位置 + 尺寸）。
///
/// 这是布局结果的载体：Core 的 Arrange 阶段算出每个子视图的 <see cref="Rect"/>，
/// 再通过 Handler 命令落到平台原生视图上。单位同样是逻辑像素。
/// </summary>
[MicroSugar.Mxui.Markup.XamlValue("rect-value")]
public readonly struct Rect : IEquatable<Rect>
{
    /// <summary>Parses the XAML form "x,y,width,height" (commas or spaces, invariant culture).</summary>
    public static Rect Parse(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        var parts = text.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4) throw new FormatException("A rect is x,y,width,height.");
        var values = new double[4];
        for (var i = 0; i < 4; i++)
            if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out values[i]) ||
                double.IsNaN(values[i]) || double.IsInfinity(values[i])) throw new FormatException("A rect is x,y,width,height.");
        if (values[2] < 0 || values[3] < 0) throw new FormatException("A rect has a non-negative size.");
        return new Rect(values[0], values[1], values[2], values[3]);
    }

    public double X { get; }
    public double Y { get; }
    public double Width { get; }
    public double Height { get; }

    public Rect(double x, double y, double width, double height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public Rect(Size size) : this(0d, 0d, size.Width, size.Height)
    {
    }

    public static Rect Zero => new(0d, 0d, 0d, 0d);

    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public Size Size => new(Width, Height);

    public bool IsEmpty => Width <= 0d || Height <= 0d;

    public bool Contains(double x, double y) =>
        x >= X && x < X + Width && y >= Y && y < Y + Height;

    public Rect Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    /// <summary>
    /// 扣掉四周 <see cref="Thickness"/> 后剩下的内部区域：坐标原点右移 <c>Left</c> / 下移 <c>Top</c>，
    /// 尺寸各减对应方向之和。正边距撑爆时（结果 &lt; 0）钳到 0；负边距会让区域向外扩张（重叠布局），予以保留。
    /// </summary>
    public Rect Deflate(Thickness t) => new(
        X + t.Left,
        Y + t.Top,
        Math.Max(0d, Width - t.Left - t.Right),
        Math.Max(0d, Height - t.Top - t.Bottom));

    public bool Equals(Rect other) =>
        X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

    public override bool Equals(object? obj) => obj is Rect r && Equals(r);
    public override int GetHashCode() => (X, Y, Width, Height).GetHashCode();
    public override string ToString() => $"{X:0.##},{Y:0.##} {Width:0.##}x{Height:0.##}";

    public static bool operator ==(Rect a, Rect b) => a.Equals(b);
    public static bool operator !=(Rect a, Rect b) => !a.Equals(b);
}
