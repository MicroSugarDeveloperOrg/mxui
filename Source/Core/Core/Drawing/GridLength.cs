namespace MicroSugar.Mxui;

/// <summary>
/// 网格行 / 列的尺寸单位。
/// <list type="bullet">
/// <item><see cref="Auto"/>：按子视图 <c>DesiredSize</c> 取实际尺寸。</item>
/// <item><see cref="Pixel"/>：固定逻辑像素，<see cref="GridLength.Value"/> 即像素值。</item>
/// <item><see cref="Star"/>：按权重瓜分 Grid 自身剩余空间。<see cref="GridLength.Value"/> 是权重（非负）。</item>
/// </list>
/// </summary>
public enum GridUnitType
{
    Auto,
    Pixel,
    Star,
}

/// <summary>
/// 网格行 / 列的尺寸描述。值类型，避免装箱。
///
/// 用法：
/// <code>
/// new GridLength(60);                       // 60 px
/// new GridLength(1, GridUnitType.Star);     // 1*
/// new GridLength(0, GridUnitType.Auto);     // Auto（默认构造就是这个）
/// </code>
/// </summary>
public readonly struct GridLength : IEquatable<GridLength>
{
    public GridUnitType GridUnitType { get; }
    public double Value { get; }

    public GridLength(double value)
    {
        Value = value;
        GridUnitType = GridUnitType.Pixel;
    }

    public GridLength(double value, GridUnitType unit)
    {
        Value = value;
        GridUnitType = unit;
    }

    /// <summary>Auto 长度（值为 0 即可，与像素语义无关）。</summary>
    public static GridLength Auto => new GridLength(0d, GridUnitType.Auto);

    /// <summary>像素长度的简写。</summary>
    public static GridLength Pixels(double value) => new GridLength(value, GridUnitType.Pixel);

    /// <summary>Star 加权。常见 <c>GridLength.Star(1)</c> 等同 <c>1*</c>。</summary>
    public static GridLength Star(double weight) => new GridLength(weight, GridUnitType.Star);

    public bool IsAbsolute => GridUnitType == GridUnitType.Pixel;
    public bool IsAuto => GridUnitType == GridUnitType.Auto;
    public bool IsStar => GridUnitType == GridUnitType.Star;

    public bool Equals(GridLength other) =>
        GridUnitType == other.GridUnitType && Value.Equals(other.Value);

    public override bool Equals(object? obj) => obj is GridLength other && Equals(other);

    public override int GetHashCode()
    {
        // netstandard2.0 没有 System.HashCode.Combine，手写位混合。
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + (int)GridUnitType;
            hash = hash * 31 + Value.GetHashCode();
            return hash;
        }
    }

    public static bool operator ==(GridLength left, GridLength right) => left.Equals(right);
    public static bool operator !=(GridLength left, GridLength right) => !left.Equals(right);

    public override string ToString() => GridUnitType switch
    {
        GridUnitType.Auto => "Auto",
        GridUnitType.Pixel => Value.ToString(),
        GridUnitType.Star => $"{Value}*",
        _ => Value.ToString(),
    };
}
