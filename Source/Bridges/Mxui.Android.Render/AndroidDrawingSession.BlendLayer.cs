using Android.Graphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

// Blend layers (opacity mask, element / image blend modes): Canvas.SaveLayer with a paint carrying the opacity and
// the blend mode, composited natively on restore. API 29+ has every mode (Paint.BlendMode); earlier versions use the
// PorterDuff modes (coverage modes plus Screen, Overlay, Darken, Lighten, Multiply); other modes report unsupported and
// the element draws with source-over.
internal sealed partial class AndroidDrawingSession : IBlendLayerDrawingContext
{
    public bool SupportsBlendMode(DrawingBlendMode mode) =>
        mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity &&
        (OperatingSystem.IsAndroidVersionAtLeast(29) || PorterDuffMode(mode) is not null);

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        return _states.Save(() =>
        {
            var transform = _currentTransform;
            using var paint = new Paint { Alpha = (int)Math.Round(opacity * 255, MidpointRounding.AwayFromZero) };
            PorterDuffXfermode? xfermode = null;
            try
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(29)) paint.BlendMode = ToBlendMode(blendMode);
                else { xfermode = new PorterDuffXfermode(PorterDuffMode(blendMode)!); paint.SetXfermode(xfermode); }
                using var area = sourceBounds is Rect bounds ? new RectF(Finite(bounds.Left), Finite(bounds.Top), Finite(bounds.Right), Finite(bounds.Bottom)) : null;
                var count = _canvas!.SaveLayer(area, paint);
                return () => { _canvas!.RestoreToCount(count); _currentTransform = transform; };
            }
            finally { xfermode?.Dispose(); }
        });
    }

    [System.Runtime.Versioning.SupportedOSPlatform("android29.0")]
    private static BlendMode ToBlendMode(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Source => BlendMode.Src!,
        DrawingBlendMode.Destination => BlendMode.Dst!,
        DrawingBlendMode.DestinationOver => BlendMode.DstOver!,
        DrawingBlendMode.SourceIn => BlendMode.SrcIn!,
        DrawingBlendMode.DestinationIn => BlendMode.DstIn!,
        DrawingBlendMode.SourceOut => BlendMode.SrcOut!,
        DrawingBlendMode.DestinationOut => BlendMode.DstOut!,
        DrawingBlendMode.SourceAtop => BlendMode.SrcAtop!,
        DrawingBlendMode.DestinationAtop => BlendMode.DstAtop!,
        DrawingBlendMode.Xor => BlendMode.Xor!,
        DrawingBlendMode.Plus => BlendMode.Plus!,
        DrawingBlendMode.Screen => BlendMode.Screen!,
        DrawingBlendMode.Overlay => BlendMode.Overlay!,
        DrawingBlendMode.Darken => BlendMode.Darken!,
        DrawingBlendMode.Lighten => BlendMode.Lighten!,
        DrawingBlendMode.ColorDodge => BlendMode.ColorDodge!,
        DrawingBlendMode.ColorBurn => BlendMode.ColorBurn!,
        DrawingBlendMode.HardLight => BlendMode.HardLight!,
        DrawingBlendMode.SoftLight => BlendMode.SoftLight!,
        DrawingBlendMode.Difference => BlendMode.Difference!,
        DrawingBlendMode.Exclusion => BlendMode.Exclusion!,
        DrawingBlendMode.Multiply => BlendMode.Multiply!,
        DrawingBlendMode.Hue => BlendMode.Hue!,
        DrawingBlendMode.Saturation => BlendMode.Saturation!,
        DrawingBlendMode.Color => BlendMode.Color!,
        DrawingBlendMode.Luminosity => BlendMode.Luminosity!,
        _ => BlendMode.SrcOver!,
    };

    private static PorterDuff.Mode? PorterDuffMode(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.SourceOver => PorterDuff.Mode.SrcOver,
        DrawingBlendMode.Source => PorterDuff.Mode.Src,
        DrawingBlendMode.Destination => PorterDuff.Mode.Dst,
        DrawingBlendMode.DestinationOver => PorterDuff.Mode.DstOver,
        DrawingBlendMode.SourceIn => PorterDuff.Mode.SrcIn,
        DrawingBlendMode.DestinationIn => PorterDuff.Mode.DstIn,
        DrawingBlendMode.SourceOut => PorterDuff.Mode.SrcOut,
        DrawingBlendMode.DestinationOut => PorterDuff.Mode.DstOut,
        DrawingBlendMode.SourceAtop => PorterDuff.Mode.SrcAtop,
        DrawingBlendMode.DestinationAtop => PorterDuff.Mode.DstAtop,
        DrawingBlendMode.Xor => PorterDuff.Mode.Xor,
        DrawingBlendMode.Plus => PorterDuff.Mode.Add,
        DrawingBlendMode.Screen => PorterDuff.Mode.Screen,
        DrawingBlendMode.Overlay => PorterDuff.Mode.Overlay,
        DrawingBlendMode.Darken => PorterDuff.Mode.Darken,
        DrawingBlendMode.Lighten => PorterDuff.Mode.Lighten,
        DrawingBlendMode.Multiply => PorterDuff.Mode.Multiply,
        _ => null,
    };
}
