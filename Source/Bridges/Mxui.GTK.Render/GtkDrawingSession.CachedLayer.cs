using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an image surface in the element's local
// space at the current device scale and painted back while its content epoch is unchanged, also under a changed
// translation, opacity or projection. A device-scale change of more than 1% records again (stays sharp).
internal sealed partial class GtkDrawingSession : ICachedLayerDrawingContext
{
    private sealed class CachedSurface(Cairo.ImageSurface surface, double left, double top, double scaleX, double scaleY) : IDisposable
    {
        internal void Draw(Cairo.Context context)
        {
            context.Save();
            try
            {
                context.Translate(left, top); context.Scale(1 / scaleX, 1 / scaleY);
                context.SetSourceSurface(surface, 0, 0); context.Paint();
            }
            finally { context.Restore(); }
        }
        public void Dispose() => surface.Dispose();
    }
    private static readonly DrawingCachedLayerStore<CachedSurface> Layers = new();

    private (double X, double Y) DeviceScale()
    {
        var m = _context.Matrix;
        return (Math.Sqrt(m.Xx * m.Xx + m.Yx * m.Yx), Math.Sqrt(m.Xy * m.Xy + m.Yy * m.Yy));
    }
    private static double ScaleKey(double sx, double sy) => Math.Round(sx * 100) * 100000 + Math.Round(sy * 100);

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        var (sx, sy) = DeviceScale();
        if (!Layers.TryGetForReplay(key, ScaleKey(sx * renderAtScale, sy * renderAtScale), out var layer, this)) return false;
        layer.Draw(_context); CheckStatus();
        return true;
    }

    public IDrawingState PushCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale, long budgetBytes)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var (dx, dy) = DeviceScale();
        double sx = dx * renderAtScale, sy = dy * renderAtScale;
        if (!(sx > 1e-6) || !(sy > 1e-6)) sx = sy = 1;
        var width = Math.Max(1, (int)Math.Ceiling(bounds.Width * sx)); var height = Math.Max(1, (int)Math.Ceiling(bounds.Height * sy));
        if (checked((long)width * height * 4) > budgetBytes) throw new InvalidOperationException("Drawing cached layer budget exceeded.");
        return _states.Save(() =>
        {
            var parent = _context;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, width, height);
            Cairo.Context? layer = null;
            try
            {
                if (surface.Status != Cairo.Status.Success) throw new InvalidOperationException($"Cairo cached layer failed: {surface.Status}.");
                layer = new Cairo.Context(surface) { Matrix = new Cairo.Matrix(sx, 0, 0, sy, -bounds.X * sx, -bounds.Y * sy) };
                _context = layer; _targetWidth = width; _targetHeight = height;
                CheckStatus();
            }
            catch { _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight; layer?.Dispose(); surface.Dispose(); throw; }
            return () =>
            {
                _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                surface.Flush();
                var cached = new CachedSurface(surface, bounds.X, bounds.Y, sx, sy);
                try { cached.Draw(parent); CheckStatus(); }
                catch { cached.Dispose(); throw; }
                Layers.Set(key, ScaleKey(sx, sy), cached);
            };
        });
    }
}
