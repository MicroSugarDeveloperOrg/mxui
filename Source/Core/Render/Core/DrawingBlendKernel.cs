namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// CPU compositing of a premultiplied BGRA layer onto a premultiplied BGRA destination with a <see cref="DrawingBlendMode"/>
/// (W3C Compositing: Porter-Duff coverage modes and the separable blend modes). For desktop CPU backends only (GDI+);
/// GPU, Wasm and mobile backends composite natively. Non-separable modes (Hue, Saturation, Color, Luminosity) are not
/// provided here: <see cref="Supports"/> reports them unsupported.
/// </summary>
public static class DrawingBlendKernel
{
    public static bool Supports(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Multiply;

    /// <summary>Composites <paramref name="source"/> onto <paramref name="destination"/> (same size, 4 bytes per pixel, BGRA
    /// premultiplied, rows of <paramref name="width"/> pixels at the given strides).</summary>
    public static void Composite(Span<byte> destination, int destinationStride, ReadOnlySpan<byte> source, int sourceStride,
        int width, int height, DrawingBlendMode mode, double opacity)
    {
        if (!Supports(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (width < 0 || height < 0 || destinationStride < width * 4 || sourceStride < width * 4) throw new ArgumentOutOfRangeException(nameof(width));
        var alpha = (float)Math.Max(0, Math.Min(1, opacity));
        if (alpha == 1 && mode is DrawingBlendMode.DestinationIn or DrawingBlendMode.DestinationOut)
        {
            CompositeCoverage(destination, destinationStride, source, sourceStride, width, height, CoverageTable(mode));
            return;
        }
        for (var y = 0; y < height; y++)
        {
            var d = destination.Slice(y * destinationStride, width * 4);
            var s = source.Slice(y * sourceStride, width * 4);
            for (var x = 0; x < width * 4; x += 4)
            {
                // Premultiplied components in [0, 1]; the layer opacity scales the whole source.
                float sb = s[x] / 255f * alpha, sg = s[x + 1] / 255f * alpha, sr = s[x + 2] / 255f * alpha, sa = s[x + 3] / 255f * alpha;
                float db = d[x] / 255f, dg = d[x + 1] / 255f, dr = d[x + 2] / 255f, da = d[x + 3] / 255f;
                float ob, og, or, oa;
                if (mode <= DrawingBlendMode.Plus)
                {
                    var (fa, fb) = Factors(mode, sa, da);
                    ob = fa * sb + fb * db; og = fa * sg + fb * dg; or = fa * sr + fb * dr; oa = fa * sa + fb * da;
                }
                else
                {
                    // co = (1 - ab) Cs + (1 - as) Cb + as ab B(cb, cs), on unpremultiplied cb / cs.
                    oa = sa + da - sa * da;
                    ob = Separable(mode, sb, sa, db, da); og = Separable(mode, sg, sa, dg, da); or = Separable(mode, sr, sa, dr, da);
                }
                d[x] = Byte(ob); d[x + 1] = Byte(og); d[x + 2] = Byte(or); d[x + 3] = Byte(oa);
            }
        }
    }

    private static byte[]? _destinationIn, _destinationOut;

    /// <summary>
    /// DestinationIn / DestinationOut at full opacity scale every destination component by a factor of the source alpha
    /// alone (track mattes and opacity masks). The result for each (source alpha, destination byte) pair comes from a
    /// table built with the general path's float arithmetic, so the bytes are identical and the per-pixel work is four
    /// lookups instead of the float pipeline.
    /// </summary>
    private static void CompositeCoverage(Span<byte> destination, int destinationStride, ReadOnlySpan<byte> source,
        int sourceStride, int width, int height, byte[] table)
    {
        for (var y = 0; y < height; y++)
        {
            var d = destination.Slice(y * destinationStride, width * 4);
            var s = source.Slice(y * sourceStride, width * 4);
            for (var x = 0; x < d.Length; x += 4)
            {
                var row = s[x + 3] << 8;
                d[x] = table[row | d[x]]; d[x + 1] = table[row | d[x + 1]];
                d[x + 2] = table[row | d[x + 2]]; d[x + 3] = table[row | d[x + 3]];
            }
        }
    }

    private static byte[] CoverageTable(DrawingBlendMode mode)
    {
        var cached = mode == DrawingBlendMode.DestinationIn ? _destinationIn : _destinationOut;
        if (cached is not null) return cached;
        var table = new byte[256 * 256];
        for (var a = 0; a < 256; a++)
        {
            var sa = a / 255f * 1f;
            var (fa, fb) = Factors(mode, sa, 0);
            for (var c = 0; c < 256; c++)
                table[a << 8 | c] = Byte(fa * 0f + fb * (c / 255f)); // fa is 0 for both modes, as in the general path
        }
        if (mode == DrawingBlendMode.DestinationIn) _destinationIn = table; else _destinationOut = table;
        return table;
    }

    private static (float Source, float Destination) Factors(DrawingBlendMode mode, float sa, float da) => mode switch
    {
        DrawingBlendMode.Source => (1, 0),
        DrawingBlendMode.Destination => (0, 1),
        DrawingBlendMode.DestinationOver => (1 - da, 1),
        DrawingBlendMode.SourceIn => (da, 0),
        DrawingBlendMode.DestinationIn => (0, sa),
        DrawingBlendMode.SourceOut => (1 - da, 0),
        DrawingBlendMode.DestinationOut => (0, 1 - sa),
        DrawingBlendMode.SourceAtop => (da, 1 - sa),
        DrawingBlendMode.DestinationAtop => (1 - da, sa),
        DrawingBlendMode.Xor => (1 - da, 1 - sa),
        DrawingBlendMode.Plus => (1, 1),
        _ => (1, 1 - sa), // SourceOver
    };

    private static float Separable(DrawingBlendMode mode, float cs, float sa, float cb, float da)
    {
        var s = sa > 0 ? cs / sa : 0; var b = da > 0 ? cb / da : 0;
        var blended = mode switch
        {
            DrawingBlendMode.Multiply => s * b,
            DrawingBlendMode.Screen => s + b - s * b,
            DrawingBlendMode.Overlay => HardLight(b, s),
            DrawingBlendMode.Darken => Math.Min(s, b),
            DrawingBlendMode.Lighten => Math.Max(s, b),
            DrawingBlendMode.ColorDodge => b == 0 ? 0 : s >= 1 ? 1 : Math.Min(1, b / (1 - s)),
            DrawingBlendMode.ColorBurn => b >= 1 ? 1 : s <= 0 ? 0 : 1 - Math.Min(1, (1 - b) / s),
            DrawingBlendMode.HardLight => HardLight(s, b),
            DrawingBlendMode.SoftLight => SoftLight(s, b),
            DrawingBlendMode.Difference => Math.Abs(s - b),
            DrawingBlendMode.Exclusion => s + b - 2 * s * b,
            _ => s,
        };
        return (1 - da) * cs + (1 - sa) * cb + sa * da * blended;
    }
    private static float HardLight(float s, float b) => s <= .5f ? b * 2 * s : Screen(b, 2 * s - 1);
    private static float Screen(float b, float s) => b + s - b * s;
    private static float SoftLight(float s, float b)
    {
        if (s <= .5f) return b - (1 - 2 * s) * b * (1 - b);
        var d = b <= .25f ? ((16 * b - 12) * b + 4) * b : (float)Math.Sqrt(b);
        return b + (2 * s - 1) * (d - b);
    }
    private static byte Byte(float value) => (byte)Math.Round(Math.Max(0, Math.Min(1, value)) * 255, MidpointRounding.AwayFromZero);
}
