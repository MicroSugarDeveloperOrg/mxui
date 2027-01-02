namespace MicroSugar.Mxui.Rendering;

/// <summary>Color space in which a color filter computes, as SVG <c>color-interpolation-filters</c>.</summary>
public enum DrawingColorInterpolation
{
    /// <summary>Compute on sRGB-encoded channels. Default for element effects and CSS filter functions.</summary>
    Srgb,
    /// <summary>Convert to linear RGB first and back afterwards. SVG's default.</summary>
    LinearRgb,
}

/// <summary>
/// A 4×5 color matrix in row-major order, the layout of SVG <c>feColorMatrix type="matrix"</c>.
/// It applies to unpremultiplied RGBA channels in the range 0–1:
/// <c>R' = m[0,0]·R + m[0,1]·G + m[0,2]·B + m[0,3]·A + m[0,4]</c>, and so on for G', B' and A'.
/// Results are clamped to 0–1.
/// </summary>
public readonly struct DrawingColorMatrix : IEquatable<DrawingColorMatrix>
{
    private const int Count = 20;
    private readonly double[]? _values;

    /// <summary>Creates a matrix from exactly 20 finite values in row-major order.</summary>
    public DrawingColorMatrix(ReadOnlySpan<double> values)
    {
        if (values.Length != Count) throw new ArgumentException("A color matrix needs exactly 20 values.", nameof(values));
        var copy = values.ToArray();
        foreach (var value in copy)
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(values), "Color matrix values must be finite.");
        _values = copy;
    }

    private DrawingColorMatrix(double[] values) => _values = values;

    /// <summary>The element at <paramref name="row"/> (0–3: R, G, B, A) and <paramref name="column"/>
    /// (0–3: R, G, B, A; 4: offset).</summary>
    public double this[int row, int column]
    {
        get
        {
            if ((uint)row > 3) throw new ArgumentOutOfRangeException(nameof(row));
            if ((uint)column > 4) throw new ArgumentOutOfRangeException(nameof(column));
            return _values is null ? (column == row ? 1 : 0) : _values[row * 5 + column];
        }
    }

    /// <summary>True when the matrix leaves every color unchanged.</summary>
    public bool IsIdentity
    {
        get
        {
            for (var row = 0; row < 4; row++)
            for (var column = 0; column < 5; column++)
                if (this[row, column] != (row == column ? 1 : 0)) return false;
            return true;
        }
    }

    /// <summary>The matrix that leaves every color unchanged. <c>default</c> is also the identity.</summary>
    public static DrawingColorMatrix Identity => default;

    /// <summary>SVG <c>type="saturate"</c>; 0 is grayscale, 1 leaves colors unchanged.</summary>
    public static DrawingColorMatrix Saturate(double value)
    {
        RequireNonNegative(value, nameof(value));
        return Rgb(
            .213 + .787 * value, .715 - .715 * value, .072 - .072 * value,
            .213 - .213 * value, .715 + .285 * value, .072 - .072 * value,
            .213 - .213 * value, .715 - .715 * value, .072 + .928 * value);
    }

    /// <summary>SVG <c>type="hueRotate"</c> and CSS <c>hue-rotate()</c>.</summary>
    public static DrawingColorMatrix HueRotate(double degrees)
    {
        if (double.IsNaN(degrees) || double.IsInfinity(degrees)) throw new ArgumentOutOfRangeException(nameof(degrees));
        var radians = degrees * Math.PI / 180;
        var c = Math.Cos(radians); var s = Math.Sin(radians);
        return Rgb(
            .213 + c * .787 - s * .213, .715 - c * .715 - s * .715, .072 - c * .072 + s * .928,
            .213 - c * .213 + s * .143, .715 + c * .285 + s * .140, .072 - c * .072 - s * .283,
            .213 - c * .213 - s * .787, .715 - c * .715 + s * .715, .072 + c * .928 + s * .072);
    }

    /// <summary>SVG <c>type="luminanceToAlpha"</c>: alpha becomes the luminance, color becomes black.</summary>
    public static DrawingColorMatrix LuminanceToAlpha => new(new double[]
    {
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        .2125, .7154, .0721, 0, 0,
    });

    /// <summary>CSS <c>grayscale()</c>; <paramref name="amount"/> 1 is fully gray (values above 1 act as 1).</summary>
    public static DrawingColorMatrix Grayscale(double amount)
    {
        var a = 1 - Clamp01(amount, nameof(amount));
        return Rgb(
            .2126 + .7874 * a, .7152 - .7152 * a, .0722 - .0722 * a,
            .2126 - .2126 * a, .7152 + .2848 * a, .0722 - .0722 * a,
            .2126 - .2126 * a, .7152 - .7152 * a, .0722 + .9278 * a);
    }

    /// <summary>CSS <c>sepia()</c>; <paramref name="amount"/> 1 is fully sepia (values above 1 act as 1).</summary>
    public static DrawingColorMatrix Sepia(double amount)
    {
        var a = 1 - Clamp01(amount, nameof(amount));
        return Rgb(
            .393 + .607 * a, .769 - .769 * a, .189 - .189 * a,
            .349 - .349 * a, .686 + .314 * a, .168 - .168 * a,
            .272 - .272 * a, .534 - .534 * a, .131 + .869 * a);
    }

    /// <summary>CSS <c>invert()</c>; <paramref name="amount"/> 1 is fully inverted (values above 1 act as 1).</summary>
    public static DrawingColorMatrix Invert(double amount)
    {
        var a = Clamp01(amount, nameof(amount));
        var slope = 1 - 2 * a;
        return new(new double[]
        {
            slope, 0, 0, 0, a,
            0, slope, 0, 0, a,
            0, 0, slope, 0, a,
            0, 0, 0, 1, 0,
        });
    }

    /// <summary>CSS <c>opacity()</c>; <paramref name="amount"/> 0 is transparent (values above 1 act as 1).</summary>
    public static DrawingColorMatrix Opacity(double amount)
    {
        var a = Clamp01(amount, nameof(amount));
        return new(new double[]
        {
            1, 0, 0, 0, 0,
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            0, 0, 0, a, 0,
        });
    }

    /// <summary>CSS <c>brightness()</c>; 1 leaves colors unchanged, 0 is black.</summary>
    public static DrawingColorMatrix Brightness(double amount)
    {
        RequireNonNegative(amount, nameof(amount));
        return Rgb(amount, 0, 0, 0, amount, 0, 0, 0, amount);
    }

    /// <summary>CSS <c>contrast()</c>; 1 leaves colors unchanged, 0 is mid gray.</summary>
    public static DrawingColorMatrix Contrast(double amount)
    {
        RequireNonNegative(amount, nameof(amount));
        var offset = .5 - .5 * amount;
        return new(new double[]
        {
            amount, 0, 0, 0, offset,
            0, amount, 0, 0, offset,
            0, 0, amount, 0, offset,
            0, 0, 0, 1, 0,
        });
    }

    /// <summary>The matrix that applies this matrix and then <paramref name="next"/>. Composition does
    /// not clamp in between, unlike two separate filter layers.</summary>
    public DrawingColorMatrix Then(DrawingColorMatrix next)
    {
        var result = new double[Count];
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 5; column++)
        {
            var sum = column == 4 ? next[row, 4] : 0;
            for (var k = 0; k < 4; k++) sum += next[row, k] * this[k, column];
            result[row * 5 + column] = sum;
        }
        return new(result);
    }

    /// <summary>Copies the 20 values in row-major order.</summary>
    public double[] ToArray()
    {
        var values = new double[Count];
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 5; column++)
            values[row * 5 + column] = this[row, column];
        return values;
    }

    public bool Equals(DrawingColorMatrix other)
    {
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 5; column++)
            if (this[row, column] != other[row, column]) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is DrawingColorMatrix other && Equals(other);

    public override int GetHashCode()
    {
        var hash = 17;
        for (var row = 0; row < 4; row++)
        for (var column = 0; column < 5; column++)
            hash = unchecked(hash * 31 + this[row, column].GetHashCode());
        return hash;
    }

    public static bool operator ==(DrawingColorMatrix left, DrawingColorMatrix right) => left.Equals(right);
    public static bool operator !=(DrawingColorMatrix left, DrawingColorMatrix right) => !left.Equals(right);

    private static DrawingColorMatrix Rgb(double rr, double rg, double rb, double gr, double gg, double gb,
        double br, double bg, double bb) => new(new double[]
    {
        rr, rg, rb, 0, 0,
        gr, gg, gb, 0, 0,
        br, bg, bb, 0, 0,
        0, 0, 0, 1, 0,
    });

    private static void RequireNonNegative(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0) throw new ArgumentOutOfRangeException(name);
    }

    private static double Clamp01(double value, string name)
    {
        RequireNonNegative(value, name);
        return Math.Min(1, value);
    }
}

/// <summary>One channel of SVG <c>feComponentTransfer</c>. Inputs and outputs are 0–1; results are clamped.</summary>
public readonly struct DrawingTransferFunction : IEquatable<DrawingTransferFunction>
{
    private enum Kind : byte { Identity, Table, Discrete, Linear, Gamma }
    private readonly Kind _kind;
    private readonly double[]? _values;
    private readonly double _a, _b, _c;

    private DrawingTransferFunction(Kind kind, double[]? values, double a, double b, double c)
    { _kind = kind; _values = values; _a = a; _b = b; _c = c; }

    /// <summary>Leaves the channel unchanged. <c>default</c> is also the identity.</summary>
    public static DrawingTransferFunction Identity => default;

    /// <summary>SVG <c>type="table"</c>: linear interpolation between the values. An empty table is the identity.</summary>
    public static DrawingTransferFunction Table(ReadOnlySpan<double> values)
        => values.Length == 0 ? default : new(Kind.Table, Finite(values), 0, 0, 0);

    /// <summary>SVG <c>type="discrete"</c>: a step function over the values. An empty table is the identity.</summary>
    public static DrawingTransferFunction Discrete(ReadOnlySpan<double> values)
        => values.Length == 0 ? default : new(Kind.Discrete, Finite(values), 0, 0, 0);

    /// <summary>SVG <c>type="linear"</c>: <c>slope·C + intercept</c>.</summary>
    public static DrawingTransferFunction Linear(double slope, double intercept)
        => new(Kind.Linear, null, Finite(slope, nameof(slope)), Finite(intercept, nameof(intercept)), 0);

    /// <summary>SVG <c>type="gamma"</c>: <c>amplitude·C^exponent + offset</c>.</summary>
    public static DrawingTransferFunction Gamma(double amplitude, double exponent, double offset)
        => new(Kind.Gamma, null, Finite(amplitude, nameof(amplitude)), Finite(exponent, nameof(exponent)),
            Finite(offset, nameof(offset)));

    /// <summary>True when the function leaves every value unchanged.</summary>
    public bool IsIdentity => _kind == Kind.Identity;

    internal string FormatSvgTransferChannel()
    {
        static string Fmt(double value) => value.ToString("G17", System.Globalization.CultureInfo.InvariantCulture);
        switch (_kind)
        {
            case Kind.Table:
                if (_values!.Length == 1)
                {
                    var single = Fmt(_values[0]);
                    return "table\t" + single + " " + single;
                }
                return "table\t" + string.Join(" ", System.Array.ConvertAll(_values, Fmt));
            case Kind.Discrete:
                return "discrete\t" + string.Join(" ", System.Array.ConvertAll(_values!, Fmt));
            case Kind.Linear:
                return $"linear\t{Fmt(_a)}\t{Fmt(_b)}";
            case Kind.Gamma:
                return $"gamma\t{Fmt(_a)}\t{Fmt(_b)}\t{Fmt(_c)}";
            default:
                return "identity";
        }
    }

    /// <summary>Evaluates the function for a channel value in 0–1; the result is clamped to 0–1.</summary>
    public double Evaluate(double value)
    {
        var c = Math.Max(0, Math.Min(1, value));
        double result;
        switch (_kind)
        {
            case Kind.Table:
            {
                var n = _values!.Length - 1;
                if (n == 0) { result = _values[0]; break; }
                var k = Math.Min(n - 1, (int)Math.Floor(c * n));
                result = _values[k] + (c * n - k) * (_values[k + 1] - _values[k]);
                break;
            }
            case Kind.Discrete:
            {
                var n = _values!.Length;
                result = _values[Math.Min(n - 1, (int)Math.Floor(c * n))];
                break;
            }
            case Kind.Linear: result = _a * c + _b; break;
            case Kind.Gamma: result = _a * Math.Pow(c, _b) + _c; break;
            default: result = c; break;
        }
        return Math.Max(0, Math.Min(1, result));
    }

    public bool Equals(DrawingTransferFunction other)
    {
        if (_kind != other._kind || _a != other._a || _b != other._b || _c != other._c) return false;
        if (_values is null || other._values is null) return _values is null && other._values is null;
        if (_values.Length != other._values.Length) return false;
        for (var i = 0; i < _values.Length; i++) if (_values[i] != other._values[i]) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is DrawingTransferFunction other && Equals(other);

    public override int GetHashCode()
    {
        var hash = ((int)_kind * 397) ^ _a.GetHashCode() ^ (_b.GetHashCode() * 7) ^ (_c.GetHashCode() * 13);
        if (_values is not null) foreach (var value in _values) hash = unchecked(hash * 31 + value.GetHashCode());
        return hash;
    }

    public static bool operator ==(DrawingTransferFunction left, DrawingTransferFunction right) => left.Equals(right);
    public static bool operator !=(DrawingTransferFunction left, DrawingTransferFunction right) => !left.Equals(right);

    private static double[] Finite(ReadOnlySpan<double> values)
    {
        var copy = values.ToArray();
        foreach (var value in copy)
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(values), "Transfer values must be finite.");
        return copy;
    }

    private static double Finite(double value, string name)
        => double.IsNaN(value) || double.IsInfinity(value) ? throw new ArgumentOutOfRangeException(name) : value;
}

/// <summary>The four channel functions of SVG <c>feComponentTransfer</c>, applied to unpremultiplied RGBA.</summary>
public sealed class DrawingComponentTransfer : IEquatable<DrawingComponentTransfer>
{
    public DrawingComponentTransfer(DrawingTransferFunction red, DrawingTransferFunction green,
        DrawingTransferFunction blue, DrawingTransferFunction alpha)
    { Red = red; Green = green; Blue = blue; Alpha = alpha; }

    public DrawingTransferFunction Red { get; }
    public DrawingTransferFunction Green { get; }
    public DrawingTransferFunction Blue { get; }
    public DrawingTransferFunction Alpha { get; }

    /// <summary>True when every channel is unchanged.</summary>
    public bool IsIdentity => Red.IsIdentity && Green.IsIdentity && Blue.IsIdentity && Alpha.IsIdentity;

    public bool Equals(DrawingComponentTransfer? other)
        => other is not null && Red == other.Red && Green == other.Green && Blue == other.Blue && Alpha == other.Alpha;
    public override bool Equals(object? obj) => Equals(obj as DrawingComponentTransfer);
    public override int GetHashCode()
        => unchecked(((Red.GetHashCode() * 31 + Green.GetHashCode()) * 31 + Blue.GetHashCode()) * 31 + Alpha.GetHashCode());
}

/// <summary>
/// Optional backend capability for color filters. Like the blend and raster-effect layers, the scope
/// draws into an isolated layer; disposing it (LIFO) filters the layer per pixel and composites the
/// result source-over. Color filters work per pixel, so the element's transform does not affect them.
/// <c>sourceBounds</c> and <c>budgetBytes</c> mean the same as for
/// <see cref="IBoundedRasterEffectLayerDrawingContext"/>.
/// </summary>
public interface IColorFilterLayerDrawingContext : IDrawingContext
{
    IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes);
    IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes);
}
