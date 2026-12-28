using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

// Blend layers (opacity mask, element / image blend modes): a Cairo group, popped and painted with the blend
// operator and the opacity. Cairo has every DrawingBlendMode (Porter-Duff and the separable / HSL blend operators); the
// optional bounds clip the group, so unbounded operators (DestIn for masks) only affect the layer's area.
internal sealed partial class Gtk4DrawingSession : IBlendLayerDrawingContext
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
        DrawingBlendMode.Screen => Cairo.Operator.Screen,
        DrawingBlendMode.Overlay => Cairo.Operator.Overlay,
        DrawingBlendMode.Darken => Cairo.Operator.Darken,
        DrawingBlendMode.Lighten => Cairo.Operator.Lighten,
        DrawingBlendMode.ColorDodge => Cairo.Operator.ColorDodge,
        DrawingBlendMode.ColorBurn => Cairo.Operator.ColorBurn,
        DrawingBlendMode.HardLight => Cairo.Operator.HardLight,
        DrawingBlendMode.SoftLight => Cairo.Operator.SoftLight,
        DrawingBlendMode.Difference => Cairo.Operator.Difference,
        DrawingBlendMode.Exclusion => Cairo.Operator.Exclusion,
        DrawingBlendMode.Multiply => Cairo.Operator.Multiply,
        DrawingBlendMode.Hue => Cairo.Operator.HslHue,
        DrawingBlendMode.Saturation => Cairo.Operator.HslSaturation,
        DrawingBlendMode.Color => Cairo.Operator.HslColor,
        DrawingBlendMode.Luminosity => Cairo.Operator.HslLuminosity,
        _ => Cairo.Operator.Over,
    };
}
