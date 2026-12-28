using MicroSugar.Mxui.Rendering;
using TerraFX.Interop.DirectX;

namespace MicroSugar.Mxui.Rendering.Direct2D;

// Blend layers (opacity mask, element / image blend modes): the subtree is captured like an effect layer.
// Porter-Duff modes (masks use DestinationIn) draw it back with Direct2D's native composite mode. The separable / HSL
// modes run the built-in Blend effect on a copy of the backdrop (the parent pixels under the layer) and the layer, then
// replace that region with the result. They need a readable parent bitmap: unbounded effect layers record into command
// lists, so SupportsBlendMode is false there and those elements draw source-over.
internal sealed unsafe partial class Direct2DDrawingSession : IBlendLayerDrawingContext
{
    private static readonly Guid OpacityEffect = new("811d79a4-de28-4454-8094-c64685f8bd4c");
    private static readonly Guid BlendEffect = new("81c5b77b-13f8-4cdd-ad20-c890547ac65d");
    private static readonly Guid CropEffect = new("e23f7110-0e9a-4324-af47-6a2c0c46f35b");
    private static readonly Guid FloodEffect = new("61c23c20-ae69-4d8e-94cf-50078df638f2");

    public bool SupportsBlendMode(DrawingBlendMode mode) =>
        Composite(mode) is not null || mode == DrawingBlendMode.Destination || Separable(mode) is not null && _current.Target is not null;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        // Destination keeps what is drawn: the layer contributes nothing.
        if (blendMode == DrawingBlendMode.Destination) opacity = 0;
        var alpha = (float)opacity;
        if (Separable(blendMode) is not { } separable)
            return PushEffect(budgetBytes, source => alpha >= 1 ? source : Fade(source, alpha), sourceBounds: sourceBounds,
                composite: Composite(blendMode) ?? D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER);
        // The capture rectangle PushEffect will use (device pixels of the parent frame).
        var parent = _current; var backdrop = parent.Target!; var m = parent.Drawing.Transform;
        var area = sourceBounds is { } ink
            ? DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32, parent.Width, parent.Height)
            : new DrawingEffectLayerBounds(0, 0, parent.Width, parent.Height);
        return PushEffect(budgetBytes, source => BlendWithBackdrop(source, parent, backdrop, area, separable, alpha), sourceBounds: sourceBounds,
            composite: D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER);
    }

    private D2DImage BlendWithBackdrop(D2DImage source, Frame parent, D2DBitmap target, DrawingEffectLayerBounds area, uint mode, float alpha)
    {
        var width = Math.Max(1, area.Width); var height = Math.Max(1, area.Height);
        parent.Drawing.Flush();
        var copy = _device.CreateBitmap(width, height); _resources.Add(copy);
        copy.CopyFrom(target, area.X, area.Y, Math.Min(width, target.Width - area.X), Math.Min(height, target.Height - area.Y));
        var layer = alpha >= 1 ? source : Fade(source, alpha);
        if (!ReferenceEquals(layer, source)) _resources.Add(layer);
        var blend = _device.Effect(BlendEffect, copy);
        // Inputs: 0 = destination (backdrop), 1 = source (layer); D2D1_BLEND_PROP_MODE = 0.
        try { blend.Input(1, layer); blend.Set(0, mode); }
        catch { blend.Dispose(); throw; }
        _resources.Add(blend);
        // The blend output already contains the backdrop: clear the layer area (DestinationOut with an opaque, cropped flood,
        // which leaves everything outside it untouched even inside clip layers), then draw the output source-over.
        var flood = _device.Effect(FloodEffect); _resources.Add(flood);
        flood.Set(0, new System.Numerics.Vector4(0, 0, 0, 1)); // D2D1_FLOOD_PROP_COLOR = 0
        var cover = Crop(flood, width, height);
        var old = parent.Drawing.Transform;
        try { parent.Drawing.Transform = System.Numerics.Matrix3x2.Identity; parent.Drawing.DrawImage(cover, area.X, area.Y, D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_OUT); }
        finally { parent.Drawing.Transform = old; }
        return Crop(blend, width, height);
    }

    private D2DImage Crop(D2DImage source, int width, int height)
    {
        var crop = _device.Effect(CropEffect, source);
        // D2D1_CROP_PROP_RECT = 0 (left, top, right, bottom).
        try { crop.Set(0, new System.Numerics.Vector4(0, 0, width, height)); }
        catch { crop.Dispose(); throw; }
        _resources.Add(crop); return crop;
    }

    private D2DImage Fade(D2DImage source, float opacity)
    {
        var effect = _device.Effect(OpacityEffect, source);
        // D2D1_OPACITY_PROP_OPACITY = 0.
        try { effect.Set(0, opacity); return effect; }
        catch { effect.Dispose(); throw; }
    }

    private static D2D1_COMPOSITE_MODE? Composite(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.SourceOver => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER,
        DrawingBlendMode.Source => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_BOUNDED_SOURCE_COPY,
        DrawingBlendMode.DestinationOver => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_OVER,
        DrawingBlendMode.SourceIn => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_IN,
        DrawingBlendMode.DestinationIn => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_IN,
        DrawingBlendMode.SourceOut => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OUT,
        DrawingBlendMode.DestinationOut => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_OUT,
        DrawingBlendMode.SourceAtop => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_ATOP,
        DrawingBlendMode.DestinationAtop => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_ATOP,
        DrawingBlendMode.Xor => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_XOR,
        DrawingBlendMode.Plus => D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_PLUS,
        _ => null,
    };

    /// <summary>D2D1_BLEND_MODE for the separable / HSL modes.</summary>
    private static uint? Separable(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Multiply => 0u, DrawingBlendMode.Screen => 1u, DrawingBlendMode.Darken => 2u, DrawingBlendMode.Lighten => 3u,
        DrawingBlendMode.ColorBurn => 5u, DrawingBlendMode.ColorDodge => 9u, DrawingBlendMode.Overlay => 11u, DrawingBlendMode.SoftLight => 12u,
        DrawingBlendMode.HardLight => 13u, DrawingBlendMode.Difference => 18u, DrawingBlendMode.Exclusion => 19u, DrawingBlendMode.Hue => 20u,
        DrawingBlendMode.Saturation => 21u, DrawingBlendMode.Color => 22u, DrawingBlendMode.Luminosity => 23u,
        _ => null,
    };
}
