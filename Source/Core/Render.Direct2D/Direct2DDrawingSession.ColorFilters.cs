using TerraFX.Interop.DirectX;

namespace MicroSugar.Mxui.Rendering.Direct2D;

/// <summary>Color filters with the built-in Direct2D color matrix and table transfer effects.</summary>
/// <remarks>
/// Both effects un-premultiply their input and premultiply their output. Direct2D has no built-in
/// conversion between sRGB and linear RGB, so a 256-entry table transfer decodes or encodes around the
/// matrix; the effects run at 32-bit float precision so the linear intermediate is not quantized. The
/// working space of an advanced-color (scRGB) target is already linear, so the conversions there run the
/// other way round.
/// </remarks>
internal sealed unsafe partial class Direct2DDrawingSession : IColorFilterLayerDrawingContext
{
    private static readonly float[] DecodeTable = BuildTable(static c => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4));
    private static readonly float[] EncodeTable = BuildTable(static c => c <= .0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - .055);

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        RequireInterpolation(interpolation);
        if (matrix.IsIdentity) return PushEffect(budgetBytes, static source => source, sourceBounds: sourceBounds);
        // Transparent pixels that get a color need a bitmap: a command list ends where its drawing ends.
        var fills = DrawingColorFilterKernels.AffectsTransparent(matrix);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushEffect(budgetBytes, source =>
        {
            var (before, after) = Conversions(interpolation);
            var input = before is null ? source : Track(Transfer(source, before, before, before, null));
            var filtered = ColorMatrix(input, matrix);
            return after is null ? filtered : Transfer(Track(filtered), after, after, after, null);
        }, sourceBounds: sourceBounds, bitmap: fills));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        RequireInterpolation(interpolation);
        if (transfer.IsIdentity) return PushEffect(budgetBytes, static source => source, sourceBounds: sourceBounds);
        var (before, after) = Conversions(interpolation);
        // Each channel function is folded with the conversions into one table over the working-space value.
        float[]? Channel(DrawingTransferFunction function, bool color)
        {
            if (function.IsIdentity) return null;
            Func<double, double> decode = color && before is not null ? Lookup(before) : static c => c;
            Func<double, double> encode = color && after is not null ? Lookup(after) : static c => c;
            return BuildTable(c => encode(function.Evaluate(decode(c))));
        }
        var red = Channel(transfer.Red, true); var green = Channel(transfer.Green, true);
        var blue = Channel(transfer.Blue, true); var alpha = Channel(transfer.Alpha, false);
        var fills = DrawingColorFilterKernels.AffectsTransparent(transfer);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushEffect(budgetBytes,
            source => Transfer(source, red, green, blue, alpha), sourceBounds: sourceBounds, bitmap: fills));
    }

    // Tables applied before and after the filter to reach the requested color space from the working space.
    private (float[]? Before, float[]? After) Conversions(DrawingColorInterpolation interpolation)
        => (_device.ExtendedColor, interpolation) switch
        {
            (false, DrawingColorInterpolation.LinearRgb) => (DecodeTable, EncodeTable),
            (true, DrawingColorInterpolation.Srgb) => (EncodeTable, DecodeTable),
            _ => (null, null),
        };

    private D2DImage ColorMatrix(D2DImage source, DrawingColorMatrix m)
    {
        var effect = _device.Effect(TerraFX.Interop.Windows.CLSID.CLSID_D2D1ColorMatrix, source);
        try
        {
            // Direct2D multiplies the row vector [R G B A 1] by a 5×4 matrix: element [input, output].
            var native = new D2D_MATRIX_5X4_F
            {
                _11 = (float)m[0, 0], _12 = (float)m[1, 0], _13 = (float)m[2, 0], _14 = (float)m[3, 0],
                _21 = (float)m[0, 1], _22 = (float)m[1, 1], _23 = (float)m[2, 1], _24 = (float)m[3, 1],
                _31 = (float)m[0, 2], _32 = (float)m[1, 2], _33 = (float)m[2, 2], _34 = (float)m[3, 2],
                _41 = (float)m[0, 3], _42 = (float)m[1, 3], _43 = (float)m[2, 3], _44 = (float)m[3, 3],
                _51 = (float)m[0, 4], _52 = (float)m[1, 4], _53 = (float)m[2, 4], _54 = (float)m[3, 4],
            };
            effect.Set((uint)D2D1_COLORMATRIX_PROP.D2D1_COLORMATRIX_PROP_COLOR_MATRIX, native);
            effect.Set((uint)D2D1_COLORMATRIX_PROP.D2D1_COLORMATRIX_PROP_ALPHA_MODE,
                D2D1_COLORMATRIX_ALPHA_MODE.D2D1_COLORMATRIX_ALPHA_MODE_PREMULTIPLIED);
            effect.Set((uint)D2D1_COLORMATRIX_PROP.D2D1_COLORMATRIX_PROP_CLAMP_OUTPUT, 1);
            FloatPrecision(effect);
            return effect;
        }
        catch { effect.Dispose(); throw; }
    }

    private D2DImage Transfer(D2DImage source, float[]? red, float[]? green, float[]? blue, float[]? alpha)
    {
        var effect = _device.Effect(TerraFX.Interop.Windows.CLSID.CLSID_D2D1TableTransfer, source);
        try
        {
            Channel(D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_RED_TABLE, D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_RED_DISABLE, red);
            Channel(D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_GREEN_TABLE, D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_GREEN_DISABLE, green);
            Channel(D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_BLUE_TABLE, D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_BLUE_DISABLE, blue);
            Channel(D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_ALPHA_TABLE, D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_ALPHA_DISABLE, alpha);
            effect.Set((uint)D2D1_TABLETRANSFER_PROP.D2D1_TABLETRANSFER_PROP_CLAMP_OUTPUT, 1);
            FloatPrecision(effect);
            return effect;
        }
        catch { effect.Dispose(); throw; }

        void Channel(D2D1_TABLETRANSFER_PROP table, D2D1_TABLETRANSFER_PROP disable, float[]? values)
        {
            if (values is null) { effect.Set((uint)disable, 1); return; }
            effect.Set((uint)disable, 0);
            effect.SetFloats((uint)table, values);
        }
    }

    private static void FloatPrecision(D2DEffect effect)
        => effect.Set(unchecked((uint)D2D1_PROPERTY.D2D1_PROPERTY_PRECISION), D2D1_BUFFER_PRECISION.D2D1_BUFFER_PRECISION_32BPC_FLOAT);

    // Intermediate effects in a chain are owned by the session like the final image.
    private D2DImage Track(D2DImage image) { _resources.Add(image); return image; }

    private static Func<double, double> Lookup(float[] table) => c =>
    {
        var x = Math.Max(0, Math.Min(1, c)) * (table.Length - 1);
        var k = Math.Min(table.Length - 2, (int)x);
        return table[k] + (x - k) * (table[k + 1] - table[k]);
    };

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
