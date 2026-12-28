using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Win2D;

// Blend layers (opacity mask, element / image blend modes): the subtree is captured like an effect layer.
// Porter-Duff modes (masks use DestinationIn) draw it back with Win2D's native composite mode. The separable / HSL modes
// run BlendEffect on a copy of the backdrop (the parent pixels under the layer) and the layer; the area is cleared
// (DestinationOut with an opaque, cropped color source) and the cropped result drawn source-over. They need a readable
// parent render target: unbounded effect layers record into command lists, so SupportsBlendMode is false there.
internal sealed partial class Win2DRasterDrawingSession : IBlendLayerDrawingContext
{
    public bool SupportsBlendMode(DrawingBlendMode mode) =>
        Composite(mode) is not null || mode == DrawingBlendMode.Destination || Separable(mode) is not null && _current.Target is not null;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (blendMode == DrawingBlendMode.Destination) opacity = 0; // keeps what is drawn
        var alpha = (float)opacity;
        if (Separable(blendMode) is not { } separable)
            return PushEffect(budgetBytes, source => alpha >= 1 ? source : new OpacityEffect { Source = source, Opacity = alpha },
                sourceBounds: sourceBounds, composite: Composite(blendMode) ?? CanvasComposite.SourceOver);
        var parent = _current; var backdrop = parent.Target!; var m = parent.Drawing.Transform;
        var area = sourceBounds is { } ink
            ? DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, parent.Width, parent.Height)
            : new DrawingEffectLayerBounds(0, 0, parent.Width, parent.Height);
        return PushEffect(budgetBytes, source => BlendWithBackdrop(source, parent, backdrop, area, separable, alpha), sourceBounds: sourceBounds);
    }

    private ICanvasImage BlendWithBackdrop(ICanvasImage source, Frame parent, CanvasRenderTarget target, DrawingEffectLayerBounds area, BlendEffectMode mode, float alpha)
    {
        var width = Math.Max(1, area.Width); var height = Math.Max(1, area.Height);
        parent.Drawing.Flush();
        var copy = new CanvasRenderTarget(_device, width, height, 96, Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);
        _resources.Add(copy);
        copy.CopyPixelsFromBitmap(target, 0, 0, area.X, area.Y,
            Math.Min(width, (int)target.SizeInPixels.Width - area.X), Math.Min(height, (int)target.SizeInPixels.Height - area.Y));
        ICanvasImage layer = alpha >= 1 ? source : new OpacityEffect { Source = source, Opacity = alpha };
        var blend = new BlendEffect { Background = copy, Foreground = layer, Mode = mode };
        var bounds = new Windows.Foundation.Rect(0, 0, width, height);
        var cover = new CropEffect { Source = new ColorSourceEffect { Color = Windows.UI.Color.FromArgb(255, 0, 0, 0) }, SourceRectangle = bounds };
        var old = parent.Drawing.Transform;
        try
        {
            parent.Drawing.Transform = Matrix3x2.Identity;
            parent.Drawing.DrawImage(cover, new Vector2(area.X, area.Y), bounds, 1f, CanvasImageInterpolation.Linear, CanvasComposite.DestinationOut);
        }
        finally { parent.Drawing.Transform = old; }
        return new CropEffect { Source = blend, SourceRectangle = bounds };
    }

    private static CanvasComposite? Composite(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.SourceOver => CanvasComposite.SourceOver,
        DrawingBlendMode.Source => CanvasComposite.BoundedCopy,
        DrawingBlendMode.DestinationOver => CanvasComposite.DestinationOver,
        DrawingBlendMode.SourceIn => CanvasComposite.SourceIn,
        DrawingBlendMode.DestinationIn => CanvasComposite.DestinationIn,
        DrawingBlendMode.SourceOut => CanvasComposite.SourceOut,
        DrawingBlendMode.DestinationOut => CanvasComposite.DestinationOut,
        DrawingBlendMode.SourceAtop => CanvasComposite.SourceAtop,
        DrawingBlendMode.DestinationAtop => CanvasComposite.DestinationAtop,
        DrawingBlendMode.Xor => CanvasComposite.Xor,
        DrawingBlendMode.Plus => CanvasComposite.Add,
        _ => null,
    };

    private static BlendEffectMode? Separable(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Multiply => BlendEffectMode.Multiply, DrawingBlendMode.Screen => BlendEffectMode.Screen,
        DrawingBlendMode.Darken => BlendEffectMode.Darken, DrawingBlendMode.Lighten => BlendEffectMode.Lighten,
        DrawingBlendMode.ColorBurn => BlendEffectMode.ColorBurn, DrawingBlendMode.ColorDodge => BlendEffectMode.ColorDodge,
        DrawingBlendMode.Overlay => BlendEffectMode.Overlay, DrawingBlendMode.SoftLight => BlendEffectMode.SoftLight,
        DrawingBlendMode.HardLight => BlendEffectMode.HardLight, DrawingBlendMode.Difference => BlendEffectMode.Difference,
        DrawingBlendMode.Exclusion => BlendEffectMode.Exclusion, DrawingBlendMode.Hue => BlendEffectMode.Hue,
        DrawingBlendMode.Saturation => BlendEffectMode.Saturation, DrawingBlendMode.Color => BlendEffectMode.Color,
        DrawingBlendMode.Luminosity => BlendEffectMode.Luminosity,
        _ => null,
    };
}
