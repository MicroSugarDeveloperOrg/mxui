using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

// Blend layers (opacity mask, element / image blend modes): a Cairo group, popped and painted with the blend
// operator and the opacity (GtkSharp named only the Porter-Duff operators; the blend operators use their native cairo values). Cairo has every DrawingBlendMode (Porter-Duff and the separable / HSL blend operators); the
// optional bounds clip the group, so unbounded operators (DestIn for masks) only affect the layer's area.
internal sealed partial class GtkDrawingSession : IBlendLayerDrawingContext
{
    public bool SupportsBlendMode(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var op = ToCairo(blendMode);
        return _states.Save(() =>
        {
            _context.Save();
            if (sourceBounds is Rect bounds) { _context.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height); _context.Clip(); }
            _context.PushGroup();
            CheckStatus();
            return () =>
            {
                try
                {
                    _context.PopGroupToSource();
                    _context.Operator = op;
                    _context.PaintWithAlpha(opacity);
                    CheckStatus();
                }
                finally { _context.Restore(); }
            };
        });
    }

    private static Cairo.Operator ToCairo(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Source => Cairo.Operator.Source,
        DrawingBlendMode.Destination => Cairo.Operator.Dest,
        DrawingBlendMode.DestinationOver => Cairo.Operator.DestOver,
        DrawingBlendMode.SourceIn => Cairo.Operator.In,
        DrawingBlendMode.DestinationIn => Cairo.Operator.DestIn,
        DrawingBlendMode.SourceOut => Cairo.Operator.Out,
        DrawingBlendMode.DestinationOut => Cairo.Operator.DestOut,
        DrawingBlendMode.SourceAtop => Cairo.Operator.Atop,
        DrawingBlendMode.DestinationAtop => Cairo.Operator.DestAtop,
        DrawingBlendMode.Xor => Cairo.Operator.Xor,
        DrawingBlendMode.Plus => Cairo.Operator.Add,
        DrawingBlendMode.Screen => (Cairo.Operator)15 /* Screen */,
        DrawingBlendMode.Overlay => (Cairo.Operator)16 /* Overlay */,
        DrawingBlendMode.Darken => (Cairo.Operator)17 /* Darken */,
        DrawingBlendMode.Lighten => (Cairo.Operator)18 /* Lighten */,
        DrawingBlendMode.ColorDodge => (Cairo.Operator)19 /* ColorDodge */,
        DrawingBlendMode.ColorBurn => (Cairo.Operator)20 /* ColorBurn */,
        DrawingBlendMode.HardLight => (Cairo.Operator)21 /* HardLight */,
        DrawingBlendMode.SoftLight => (Cairo.Operator)22 /* SoftLight */,
        DrawingBlendMode.Difference => (Cairo.Operator)23 /* Difference */,
        DrawingBlendMode.Exclusion => (Cairo.Operator)24 /* Exclusion */,
        DrawingBlendMode.Multiply => (Cairo.Operator)14 /* Multiply */,
        DrawingBlendMode.Hue => (Cairo.Operator)25 /* HslHue */,
        DrawingBlendMode.Saturation => (Cairo.Operator)26 /* HslSaturation */,
        DrawingBlendMode.Color => (Cairo.Operator)27 /* HslColor */,
        DrawingBlendMode.Luminosity => (Cairo.Operator)28 /* HslLuminosity */,
        _ => Cairo.Operator.Over,
    };
}
