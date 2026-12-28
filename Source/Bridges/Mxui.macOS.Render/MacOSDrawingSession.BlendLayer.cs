using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

// Blend layers (opacity mask, element / image blend modes): a CoreGraphics transparency layer begun with the
// opacity and blend mode in the graphics state (CG resets both inside the layer and composites with them when it ends).
// Destination keeps what is drawn, so the layer is composited with zero alpha.
internal sealed partial class MacOSDrawingSession : IBlendLayerDrawingContext
{
    public bool SupportsBlendMode(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        return _states.Save(() =>
        {
            _context.SaveState();
            try
            {
                if (sourceBounds is Rect bounds) _context.ClipToRect(new CGRect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
                _context.SetAlpha((nfloat)(blendMode == DrawingBlendMode.Destination ? 0 : opacity));
                _context.SetBlendMode(ToCoreGraphics(blendMode));
                _context.BeginTransparencyLayer();
            }
            catch { _context.RestoreState(); throw; }
            return () => { try { _context.EndTransparencyLayer(); } finally { _context.RestoreState(); } };
        });
    }

    private static CGBlendMode ToCoreGraphics(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Source => CGBlendMode.Copy,
        DrawingBlendMode.DestinationOver => CGBlendMode.DestinationOver,
        DrawingBlendMode.SourceIn => CGBlendMode.SourceIn,
        DrawingBlendMode.DestinationIn => CGBlendMode.DestinationIn,
        DrawingBlendMode.SourceOut => CGBlendMode.SourceOut,
        DrawingBlendMode.DestinationOut => CGBlendMode.DestinationOut,
        DrawingBlendMode.SourceAtop => CGBlendMode.SourceAtop,
        DrawingBlendMode.DestinationAtop => CGBlendMode.DestinationAtop,
        DrawingBlendMode.Xor => CGBlendMode.XOR,
        DrawingBlendMode.Plus => CGBlendMode.PlusLighter,
        DrawingBlendMode.Screen => CGBlendMode.Screen,
        DrawingBlendMode.Overlay => CGBlendMode.Overlay,
        DrawingBlendMode.Darken => CGBlendMode.Darken,
        DrawingBlendMode.Lighten => CGBlendMode.Lighten,
        DrawingBlendMode.ColorDodge => CGBlendMode.ColorDodge,
        DrawingBlendMode.ColorBurn => CGBlendMode.ColorBurn,
        DrawingBlendMode.HardLight => CGBlendMode.HardLight,
        DrawingBlendMode.SoftLight => CGBlendMode.SoftLight,
        DrawingBlendMode.Difference => CGBlendMode.Difference,
        DrawingBlendMode.Exclusion => CGBlendMode.Exclusion,
        DrawingBlendMode.Multiply => CGBlendMode.Multiply,
        DrawingBlendMode.Hue => CGBlendMode.Hue,
        DrawingBlendMode.Saturation => CGBlendMode.Saturation,
        DrawingBlendMode.Color => CGBlendMode.Color,
        DrawingBlendMode.Luminosity => CGBlendMode.Luminosity,
        _ => CGBlendMode.Normal,
    };
}
