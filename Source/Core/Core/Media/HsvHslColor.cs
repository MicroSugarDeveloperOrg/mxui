using System.Globalization;
using MicroSugar.Mxui.Markup;

namespace MicroSugar.Mxui.Media;

/// <summary>
/// A color in hue / saturation / value form (standard HsvColor): H 0-360, S / V / A 0-1. A thin value type over
/// <see cref="Color.FromHsv"/> / <see cref="Color.ToHsv"/> that keeps the hue when saturation or value is 0 (an 8-bit
/// <see cref="Color"/> cannot), for color editing step by step. XAML: "hsv(210, 80%, 50%)", "hsva(210, 80%, 50%, 0.5)"
/// or "210, 0.8, 0.5[, 0.5]".
/// </summary>
[XamlValue("hsv-color")]
public readonly struct HsvColor : IEquatable<HsvColor>
{
    public double H { get; }
    public double S { get; }
    public double V { get; }
    public double A { get; }

    public HsvColor(double h, double s, double v, double a = 1)
    {
        if (!HueSaturation.Valid(h, s, v, a)) throw new ArgumentOutOfRangeException(nameof(h));
        H = HueSaturation.Hue(h); S = s; V = v; A = a;
    }
    public static HsvColor FromColor(Color color) { var (h, s, v) = color.ToHsv(); return new HsvColor(h, s, v, color.A / 255d); }
    public Color ToColor() => Color.FromHsv(H, S, V, HueSaturation.Alpha(A));
    public HslColor ToHsl()
    {
        var l = V * (1 - S / 2);
        var s = l is 0 or 1 ? 0 : (V - l) / Math.Min(l, 1 - l);
        return new HslColor(H, s, l, A);
    }
    public static HsvColor Parse(string text)
    {
        var values = HueSaturation.Parse(text, "hsv");
        return new HsvColor(values[0], values[1], values[2], values.Length > 3 ? values[3] : 1);
    }
    public bool Equals(HsvColor other) => H.Equals(other.H) && S.Equals(other.S) && V.Equals(other.V) && A.Equals(other.A);
    public override bool Equals(object? obj) => obj is HsvColor other && Equals(other);
    public override int GetHashCode() => (H, S, V, A).GetHashCode();
    public static bool operator ==(HsvColor left, HsvColor right) => left.Equals(right);
    public static bool operator !=(HsvColor left, HsvColor right) => !left.Equals(right);
    public override string ToString() => string.Format(CultureInfo.InvariantCulture, "hsva({0}, {1}%, {2}%, {3})", H, S * 100, V * 100, A);
}

/// <summary>
/// A color in hue / saturation / lightness form (standard HslColor): H 0-360, S / L / A 0-1. A thin value type over
/// <see cref="Color.FromHsl"/> / <see cref="Color.ToHsl"/> that keeps the hue when saturation is 0 or lightness is 0 / 1.
/// XAML: "hsl(210, 80%, 50%)", "hsla(210, 80%, 50%, 0.5)" or "210, 0.8, 0.5[, 0.5]".
/// </summary>
[XamlValue("hsl-color")]
public readonly struct HslColor : IEquatable<HslColor>
{
    public double H { get; }
    public double S { get; }
    public double L { get; }
    public double A { get; }

    public HslColor(double h, double s, double l, double a = 1)
    {
        if (!HueSaturation.Valid(h, s, l, a)) throw new ArgumentOutOfRangeException(nameof(h));
        H = HueSaturation.Hue(h); S = s; L = l; A = a;
    }
    public static HslColor FromColor(Color color) { var (h, s, l) = color.ToHsl(); return new HslColor(h, s, l, color.A / 255d); }
    public Color ToColor() => Color.FromHsl(H, S, L, HueSaturation.Alpha(A));
    public HsvColor ToHsv()
    {
        var v = L + S * Math.Min(L, 1 - L);
        var s = v == 0 ? 0 : 2 * (1 - L / v);
        return new HsvColor(H, s, v, A);
    }
    public static HslColor Parse(string text)
    {
        var values = HueSaturation.Parse(text, "hsl");
        return new HslColor(values[0], values[1], values[2], values.Length > 3 ? values[3] : 1);
    }
    public bool Equals(HslColor other) => H.Equals(other.H) && S.Equals(other.S) && L.Equals(other.L) && A.Equals(other.A);
    public override bool Equals(object? obj) => obj is HslColor other && Equals(other);
    public override int GetHashCode() => (H, S, L, A).GetHashCode();
    public static bool operator ==(HslColor left, HslColor right) => left.Equals(right);
    public static bool operator !=(HslColor left, HslColor right) => !left.Equals(right);
    public override string ToString() => string.Format(CultureInfo.InvariantCulture, "hsla({0}, {1}%, {2}%, {3})", H, S * 100, L * 100, A);
}

internal static class HueSaturation
{
    internal static bool Valid(double h, double a, double b, double alpha) =>
        !double.IsNaN(h) && !double.IsInfinity(h) && a is >= 0 and <= 1 && b is >= 0 and <= 1 && alpha is >= 0 and <= 1;
    internal static double Hue(double h) => (h % 360 + 360) % 360;
    internal static byte Alpha(double a) => (byte)Math.Round(a * 255);

    /// <summary>"name(h, s, x[, a])" / "namea(...)" (s, x as fractions or percentages) or "h, s, x[, a]".</summary>
    internal static double[] Parse(string text, string name)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        var body = text.Trim();
        foreach (var prefix in new[] { name + "a(", name + "(" })
            if (body.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                if (!body.EndsWith(")", StringComparison.Ordinal)) throw new FormatException($"Missing ')' in '{text}'.");
                body = body.Substring(prefix.Length, body.Length - prefix.Length - 1);
                break;
            }
        var parts = body.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is not (3 or 4)) throw new FormatException($"Expected 3 or 4 components in '{text}'.");
        var values = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i].Trim(); var percent = i > 0 && part.EndsWith("%", StringComparison.Ordinal);
            if (!double.TryParse(percent ? part.Substring(0, part.Length - 1) : part, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new FormatException($"Invalid component '{part}' in '{text}'.");
            values[i] = percent ? value / 100 : value;
        }
        return values;
    }
}
