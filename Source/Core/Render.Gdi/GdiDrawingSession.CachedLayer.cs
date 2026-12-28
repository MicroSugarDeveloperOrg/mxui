using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an offscreen bitmap in the element's
// local space at the current device scale and drawn back while its content epoch is unchanged, also under a changed
// translation, opacity or projection. A device-scale change of more than 1% records again (stays sharp).
internal partial class GdiDrawingSession : ICachedLayerDrawingContext
{
    private sealed class CachedBitmap(Bitmap bitmap, Rect bounds) : IDisposable
    {
        internal void Draw(Graphics graphics) =>
            graphics.DrawImage(bitmap, new RectangleF((float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height),
                new RectangleF(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
        public void Dispose() => bitmap.Dispose();
    }
    private static readonly DrawingCachedLayerStore<CachedBitmap> CachedLayers = new();

    private (double X, double Y) DeviceScale()
    {
        using var matrix = _graphics.Transform; var e = matrix.Elements;
        return (Math.Sqrt(e[0] * e[0] + e[1] * e[1]), Math.Sqrt(e[2] * e[2] + e[3] * e[3]));
    }
    private static double ScaleKey(double sx, double sy) => Math.Round(sx * 100) * 100000 + Math.Round(sy * 100);

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        if (_reusedEffectDepth > 0) return true; // a reused effect layer already holds this subtree's pixels
        var (sx, sy) = DeviceScale();
        if (!CachedLayers.TryGetForReplay(key, ScaleKey(sx * renderAtScale, sy * renderAtScale), out var layer, this)) return false;
        layer.Draw(_graphics);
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
            var parent = _graphics; var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var parentBlendTarget = _blendTarget; var parentBlendGraphics = _blendGraphics;
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            Graphics? layer = null;
            try
            {
                layer = Graphics.FromImage(bitmap);
                layer.PageUnit = GraphicsUnit.Pixel; layer.PageScale = 1;
                layer.Transform = new Matrix((float)sx, 0, 0, (float)sy, (float)(-bounds.X * sx), (float)(-bounds.Y * sy));
                layer.CompositingMode = CompositingMode.SourceOver;
                layer.SmoothingMode = parent.SmoothingMode; layer.InterpolationMode = parent.InterpolationMode;
                layer.PixelOffsetMode = parent.PixelOffsetMode; layer.TextRenderingHint = parent.TextRenderingHint;
                _graphics = layer; _targetWidth = width; _targetHeight = height;
                _blendTarget = bitmap; _blendGraphics = layer; // its own layer: blends inside the cached subtree work
            }
            catch { layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _graphics = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                _blendTarget = parentBlendTarget; _blendGraphics = parentBlendGraphics;
                layer.Dispose();
                var cached = new CachedBitmap(bitmap, bounds);
                try { cached.Draw(parent); }
                catch { cached.Dispose(); throw; }
                CachedLayers.Set(key, ScaleKey(sx, sy), cached);
            };
        });
    }
}
