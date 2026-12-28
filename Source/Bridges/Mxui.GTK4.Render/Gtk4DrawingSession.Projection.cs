using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

// 3D projection (Rotate3DTransform). Cairo has no perspective: the subtree is captured in an ARGB32 layer and resampled
// through the device homography by the shared CPU kernel (desktop only), then painted at its device extent.
internal sealed partial class Gtk4DrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        var parentMatrix = new Cairo.Matrix();
        (double M11, double M12, double M21, double M22, double Tx, double Ty) m;
        try { _context.GetMatrix(parentMatrix); m = MatrixValues(parentMatrix); }
        finally { parentMatrix.Handle.Dispose(); }
        var layerBounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m.M11, m.M12, m.M21, m.M22, m.Tx, m.Ty, _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        var width = Math.Max(1, layerBounds.Width); var height = Math.Max(1, layerBounds.Height);
        if (checked((long)width * height * 8) > budgetBytes) throw new InvalidOperationException("Drawing projection layer budget exceeded.");
        var composite = transform.ToDeviceComposite(new DrawingTransform(m.M11, m.M12, m.M21, m.M22, m.Tx, m.Ty), layerBounds.X, layerBounds.Y);
        return _states.Save(() =>
        {
            var parent = _context;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
            Cairo.Context? layer = null;
            try
            {
                if (surface.Status != Cairo.Status.Success) throw new InvalidOperationException($"Cairo projection layer failed: {surface.Status}.");
                layer = new Cairo.Context(surface);
                var matrix = new Cairo.Matrix();
                try
                {
                    matrix.Init(m.M11, m.M12, m.M21, m.M22, m.Tx - layerBounds.X, m.Ty - layerBounds.Y);
                    layer.SetMatrix(matrix);
                }
                finally { matrix.Handle.Dispose(); }
                _context = layer; _targetWidth = width; _targetHeight = height;
                CheckStatus();
            }
            catch { _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight; layer?.Dispose(); surface.Dispose(); throw; }
            return () =>
            {
                _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                Cairo.ImageSurface? projected = null;
                try
                {
                    surface.Flush();
                    if (!DrawingProjectiveResampler.TryGetBounds(composite, width, height, parentWidth, parentHeight, out var area)) return;
                    projected = new Cairo.ImageSurface(Cairo.Format.Argb32, area.Width, area.Height);
                    if (projected.Status != Cairo.Status.Success) throw new InvalidOperationException($"Cairo projection output failed: {projected.Status}.");
                    DrawingProjectiveResampler.Resample(surface.GetData(), width, height, surface.Stride, composite, projected.GetData(), area, projected.Stride);
                    projected.MarkDirty();
                    parent.Save();
                    try
                    {
                        parent.IdentityMatrix();
                        parent.SetSourceSurface(projected, area.X, area.Y);
                        parent.Paint();
                        CheckStatus();
                    }
                    finally { parent.Restore(); }
                }
                finally { projected?.Dispose(); surface.Dispose(); }
            };
        });
    }
}
