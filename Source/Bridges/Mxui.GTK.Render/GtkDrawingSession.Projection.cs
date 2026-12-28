using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

// 3D projection (Rotate3DTransform). Cairo has no perspective: the subtree is captured in an ARGB32 layer and resampled
// through the device homography by the shared CPU kernel (desktop only), then painted at its device extent.
internal sealed partial class GtkDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var m = _context.Matrix;
        var layerBounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m.Xx, m.Yx, m.Xy, m.Yy, m.X0, m.Y0, _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        var width = Math.Max(1, layerBounds.Width); var height = Math.Max(1, layerBounds.Height);
        if (checked((long)width * height * 8) > budgetBytes) throw new InvalidOperationException("Drawing projection layer budget exceeded.");
        var composite = transform.ToDeviceComposite(new DrawingTransform(m.Xx, m.Yx, m.Xy, m.Yy, m.X0, m.Y0), layerBounds.X, layerBounds.Y);
        return _states.Save(() =>
        {
            var parent = _context;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
            Cairo.Context? layer = null;
            try
            {
                if (surface.Status != Cairo.Status.Success) throw new InvalidOperationException($"Cairo projection layer failed: {surface.Status}.");
                var matrix = parent.Matrix;
                layer = new Cairo.Context(surface)
                {
                    Matrix = new Cairo.Matrix(matrix.Xx, matrix.Yx, matrix.Xy, matrix.Yy, matrix.X0 - layerBounds.X, matrix.Y0 - layerBounds.Y)
                };
                _context = layer; _targetWidth = width; _targetHeight = height;
                CheckStatus();
            }
            catch { _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight; layer?.Dispose(); surface.Dispose(); throw; }
            return () =>
            {
                _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                try
                {
                    surface.Flush();
                    if (!DrawingProjectiveResampler.TryGetBounds(composite, width, height, parentWidth, parentHeight, out var area)) return;
                    var pixels = new byte[checked(area.Width * area.Height * 4)];
                    DrawingProjectiveResampler.Resample(surface.Data, width, height, surface.Stride, composite, pixels, area, area.Width * 4);
                    using var projected = new CachedImage(pixels, area.Width, area.Height);
                    parent.Save();
                    try
                    {
                        parent.IdentityMatrix();
                        parent.SetSourceSurface(projected.Surface, area.X, area.Y);
                        parent.Paint();
                        CheckStatus();
                    }
                    finally { parent.Restore(); }
                }
                finally { surface.Dispose(); }
            };
        });
    }
}
