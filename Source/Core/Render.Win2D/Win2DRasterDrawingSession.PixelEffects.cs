using Microsoft.Graphics.Canvas;

namespace MicroSugar.Mxui.Rendering.Win2D;

internal sealed partial class Win2DRasterDrawingSession : IPixelEffectLayerDrawingContext
{
    /// <summary>The layer is a bitmap that is read back, computed on the CPU and uploaded again.</summary>
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        CheckAccess();
        var m = _current.Drawing.Transform; var scale = DrawingPixelEffects.ScaleOf(m.M11, m.M12, m.M21, m.M22);
        return PushEffect(budgetBytes, source =>
        {
            var layer = (CanvasRenderTarget)source; var size = layer.SizeInPixels; int width = (int)size.Width, height = (int)size.Height;
            var pixels = DrawingPixelEffects.Run(effect, layer.GetPixelBytes(), width, height, scale, bgra: true);
            return CanvasBitmap.CreateFromBytes(_device, pixels, width, height,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, 96, CanvasAlphaMode.Premultiplied);
        }, sourceBounds: layerBounds, bitmap: true);
    }
}
