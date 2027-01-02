namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Reference implementation of the color filters on straight RGBA32 snapshots. Backends without a
/// native color matrix or table transfer filter their captured layer with it; GPU and native backends are
/// checked against it.
/// </summary>
/// <remarks>Channels are unpremultiplied and in 0–1. With <see cref="DrawingColorInterpolation.LinearRgb"/>
/// the color channels are decoded from sRGB first and encoded again afterwards; alpha is never converted.
/// A fully transparent pixel is transparent black, as in SVG.</remarks>
public static class DrawingColorFilterKernels
{
    private static readonly double[] Linear = BuildLinear();

    /// <summary>True when the filter turns transparent black into a visible color, so the whole layer must be
    /// filtered rather than only the pixels with ink.</summary>
    internal static bool AffectsTransparent(DrawingColorMatrix matrix) => matrix[3, 4] > 0;

    internal static bool AffectsTransparent(DrawingComponentTransfer transfer) => transfer.Alpha.Evaluate(0) > 0;

    internal static string FormatSvgColorMatrix(DrawingColorMatrix matrix)
    {
        var values = matrix.ToArray();
        return string.Join(" ", System.Array.ConvertAll(values,
            static v => v.ToString("G17", System.Globalization.CultureInfo.InvariantCulture)));
    }

    internal static string FormatSvgComponentTransfer(DrawingComponentTransfer transfer)
        => string.Join("\n",
            transfer.Red.FormatSvgTransferChannel(),
            transfer.Green.FormatSvgTransferChannel(),
            transfer.Blue.FormatSvgTransferChannel(),
            transfer.Alpha.FormatSvgTransferChannel());

    internal static DrawingImage Apply(DrawingImage source, DrawingColorMatrix matrix, DrawingColorInterpolation interpolation)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (matrix.IsIdentity) return source;
        var linear = interpolation == DrawingColorInterpolation.LinearRgb;
        var m = matrix.ToArray();
        var input = source.PixelsForReadOnlyUse;
        var output = new byte[input.Length];
        for (var i = 0; i < input.Length; i += 4)
        {
            var a = input[i + 3] / 255d;
            double r = 0, g = 0, b = 0;
            if (input[i + 3] != 0)
            {
                r = Decode(input[i], linear); g = Decode(input[i + 1], linear); b = Decode(input[i + 2], linear);
            }
            var alpha = Clamp(m[15] * r + m[16] * g + m[17] * b + m[18] * a + m[19]);
            var outA = (byte)Math.Round(alpha * 255, MidpointRounding.AwayFromZero);
            output[i + 3] = outA;
            if (outA == 0) continue;
            output[i] = Encode(Clamp(m[0] * r + m[1] * g + m[2] * b + m[3] * a + m[4]), linear);
            output[i + 1] = Encode(Clamp(m[5] * r + m[6] * g + m[7] * b + m[8] * a + m[9]), linear);
            output[i + 2] = Encode(Clamp(m[10] * r + m[11] * g + m[12] * b + m[13] * a + m[14]), linear);
        }
        return DrawingImage.FromOwnedRgba32(source.PixelWidth, source.PixelHeight, output);
    }

    internal static DrawingImage Apply(DrawingImage source, DrawingComponentTransfer transfer,
        DrawingColorInterpolation interpolation)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        if (transfer.IsIdentity) return source;
        var linear = interpolation == DrawingColorInterpolation.LinearRgb;
        // Inputs are 8-bit, so each channel function becomes a 256-entry table.
        var red = Table(transfer.Red, linear); var green = Table(transfer.Green, linear);
        var blue = Table(transfer.Blue, linear); var alpha = Table(transfer.Alpha, false);
        var input = source.PixelsForReadOnlyUse;
        var output = new byte[input.Length];
        for (var i = 0; i < input.Length; i += 4)
        {
            var transparent = input[i + 3] == 0;
            var outA = alpha[input[i + 3]];
            output[i + 3] = outA;
            if (outA == 0) continue;
            output[i] = red[transparent ? 0 : input[i]];
            output[i + 1] = green[transparent ? 0 : input[i + 1]];
            output[i + 2] = blue[transparent ? 0 : input[i + 2]];
        }
        return DrawingImage.FromOwnedRgba32(source.PixelWidth, source.PixelHeight, output);
    }

    /// <summary>The 256-entry table of a channel function on 8-bit sRGB-encoded input.</summary>
    public static byte[] Table(DrawingTransferFunction function, bool linear)
    {
        var table = new byte[256];
        for (var i = 0; i < 256; i++) table[i] = Encode(function.Evaluate(Decode((byte)i, linear)), linear);
        return table;
    }

    // Five vec4s: four RGBA rows followed by their biases.
    internal static float[] MatrixUniforms(DrawingColorMatrix matrix)
    {
        var result = new float[20];
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++) result[row * 4 + column] = (float)matrix[row, column];
            result[16 + row] = (float)matrix[row, 4];
        }
        return result;
    }

    // Pack two bytes into each highp float so a full transfer fits even on
    // ES 3.0 implementations with only 224 fragment uniform vectors.
    internal static float[] TransferUniforms(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        var linear = interpolation == DrawingColorInterpolation.LinearRgb;
        var result = new float[128 * 4];
        Pack(Table(transfer.Red, linear), 0);
        Pack(Table(transfer.Green, linear), 1);
        Pack(Table(transfer.Blue, linear), 2);
        Pack(Table(transfer.Alpha, false), 3);
        return result;

        void Pack(byte[] table, int channel)
        {
            for (int i = 0; i < 128; i++) result[4 * i + channel] = table[2 * i] + 256 * table[2 * i + 1];
        }
    }

    private static double Decode(byte value, bool linear) => linear ? Linear[value] : value / 255d;

    private static byte Encode(double value, bool linear)
    {
        var encoded = linear
            ? value <= .0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - .055
            : value;
        return (byte)Math.Round(Clamp(encoded) * 255, MidpointRounding.AwayFromZero);
    }

    private static double Clamp(double value) => value <= 0 ? 0 : value >= 1 ? 1 : value;

    private static double[] BuildLinear()
    {
        var table = new double[256];
        for (var i = 0; i < 256; i++)
        {
            var c = i / 255d;
            table[i] = c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return table;
    }
}
