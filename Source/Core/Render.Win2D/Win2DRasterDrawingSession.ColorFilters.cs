using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;

namespace MicroSugar.Mxui.Rendering.Win2D;

/// <summary>Color filters with Win2D's color matrix and table transfer effects.</summary>
/// <remarks>
/// Both effects un-premultiply their input and premultiply their output. Like the Direct2D session, linear
/// RGB is reached through 256-entry decode and encode tables around the matrix, at 32-bit float precision so
/// the linear intermediate is not quantized. The Win2D session draws into sRGB targets only.
/// </remarks>
internal sealed partial class Win2DRasterDrawingSession : IColorFilterLayerDrawingContext
{
    private static readonly float[] DecodeTable = BuildTable(static c => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4));
    private static readonly float[] EncodeTable = BuildTable(static c => c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055);

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        RequireInterpolation(interpolation);
        if (matrix.IsIdentity) return PushEffect(budgetBytes, static source => source, sourceBounds: sourceBounds);
        var linear = interpolation == DrawingColorInterpolation.LinearRgb;
        // Transparent pixels that get a color need a bitmap: a command list ends where its drawing ends.
        var fills = DrawingColorFilterKernels.AffectsTransparent(matrix);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushEffect(budgetBytes, source =>
        {
            var input = linear ? Transfer(source, DecodeTable, DecodeTable, DecodeTable, null) : source;
            var filtered = new ColorMatrixEffect
            {
                Source = input, ColorMatrix = Native(matrix), AlphaMode = CanvasAlphaMode.Premultiplied,
                ClampOutput = true, BufferPrecision = CanvasBufferPrecision.Precision32Float,
            };
            return linear ? Transfer(filtered, EncodeTable, EncodeTable, EncodeTable, null) : filtered;
        }, sourceBounds: sourceBounds, bitmap: fills));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        RequireInterpolation(interpolation);
        if (transfer.IsIdentity) return PushEffect(budgetBytes, static source => source, sourceBounds: sourceBounds);
        var linear = interpolation == DrawingColorInterpolation.LinearRgb;
        // Each channel function is folded with the conversions into one table over the sRGB value.
        float[]? Channel(DrawingTransferFunction function, bool color)
            => function.IsIdentity ? null : BuildTable(c => color && linear
                ? Encode(function.Evaluate(Decode(c)))
                : function.Evaluate(c));
        var red = Channel(transfer.Red, true); var green = Channel(transfer.Green, true);
        var blue = Channel(transfer.Blue, true); var alpha = Channel(transfer.Alpha, false);
        var fills = DrawingColorFilterKernels.AffectsTransparent(transfer);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushEffect(budgetBytes,
            source => Transfer(source, red, green, blue, alpha), sourceBounds: sourceBounds, bitmap: fills));
    }

    private static ICanvasImage Transfer(ICanvasImage source, float[]? red, float[]? green, float[]? blue, float[]? alpha)
        => new TableTransferEffect
        {
            Source = source,
            RedTable = red ?? [0f, 1f], RedDisable = red is null,
            GreenTable = green ?? [0f, 1f], GreenDisable = green is null,
            BlueTable = blue ?? [0f, 1f], BlueDisable = blue is null,
            AlphaTable = alpha ?? [0f, 1f], AlphaDisable = alpha is null,
            ClampOutput = true, BufferPrecision = CanvasBufferPrecision.Precision32Float,
        };

    // Win2D multiplies the row vector [R G B A 1] by a 5×4 matrix: element [input, output].
    private static Matrix5x4 Native(DrawingColorMatrix m) => new()
    {
        M11 = (float)m[0, 0], M12 = (float)m[1, 0], M13 = (float)m[2, 0], M14 = (float)m[3, 0],
        M21 = (float)m[0, 1], M22 = (float)m[1, 1], M23 = (float)m[2, 1], M24 = (float)m[3, 1],
        M31 = (float)m[0, 2], M32 = (float)m[1, 2], M33 = (float)m[2, 2], M34 = (float)m[3, 2],
        M41 = (float)m[0, 3], M42 = (float)m[1, 3], M43 = (float)m[2, 3], M44 = (float)m[3, 3],
        M51 = (float)m[0, 4], M52 = (float)m[1, 4], M53 = (float)m[2, 4], M54 = (float)m[3, 4],
    };

    private static double Decode(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
    private static double Encode(double c) => c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055;

    private static float[] BuildTable(Func<double, double> function)
    {
        var table = new float[256];
        for (var i = 0; i < table.Length; i++) table[i] = (float)Math.Max(0, Math.Min(1, function(i / 255d)));
        return table;
    }

    private static void RequireInterpolation(DrawingColorInterpolation interpolation)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
    }
}
