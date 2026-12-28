using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Rendering.Direct2D;

internal sealed unsafe partial class Direct2DDrawingSession : IPixelEffectLayerDrawingContext
{
    /// <summary>The layer is a bitmap that is read back, computed on the CPU and uploaded again.</summary>
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        CheckAccess();
        var m = _current.Drawing.Transform; var scale = DrawingPixelEffects.ScaleOf(m.M11, m.M12, m.M21, m.M22);
        return PushEffect(budgetBytes, source =>
        {
            var layer = (D2DBitmap)source;
            byte[] pixels;
            if (!_device.ExtendedColor) pixels = layer.ReadPixels();
            else
            {
                // The working space is linear and wider than 8 bits: encode it as sRGB first.
                using var encoded = _device.CreateBitmap(layer.Width, layer.Height, format: Composition.GpuPixelFormat.Bgra8, colorSpace: Composition.GpuColorSpace.Srgb);
                using (var drawing = encoded.CreateDrawingSession())
                {
                    drawing.Clear(new DrawingColor(0, 0, 0, 0));
                    drawing.DrawImage(Track(Transfer(layer, EncodeTable, EncodeTable, EncodeTable, null)), 0, 0);
                }
                pixels = encoded.ReadPixels();
            }
            var result = (D2DBitmap)Track(_device.CreateBitmap(layer.Width, layer.Height,
                DrawingPixelEffects.Run(effect, pixels, layer.Width, layer.Height, scale, bgra: true)));
            return result.WorkingImage;
        }, sourceBounds: layerBounds, bitmap: true);
    }
}
