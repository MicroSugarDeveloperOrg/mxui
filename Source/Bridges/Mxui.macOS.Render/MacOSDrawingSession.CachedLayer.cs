using CoreGraphics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

// Retained subtree layers (CacheMode / BitmapCache): the subtree is recorded into an offscreen bitmap context in the
// element's local space at the current device scale (flipped like the root so text and images draw the same) and the
// captured image is drawn back while its content epoch is unchanged, also under a changed translation, opacity or
// projection. A device-scale change of more than 1% records again (stays sharp).
internal sealed partial class MacOSDrawingSession : ICachedLayerDrawingContext
{
    private static readonly DrawingCachedLayerStore<CGImage> Layers = new();

    private (double X, double Y) DeviceScale()
    {
        var m = _context.GetCTM();
        return (Math.Sqrt((double)(m.A * m.A + m.B * m.B)), Math.Sqrt((double)(m.C * m.C + m.D * m.D)));
    }
    private static double ScaleKey(double sx, double sy) => Math.Round(sx * 100) * 100000 + Math.Round(sy * 100);

    public bool TryDrawCachedLayer(EffectLayerKey key, Rect bounds, double renderAtScale)
    {
        var (sx, sy) = DeviceScale();
        if (!Layers.TryGetForReplay(key, ScaleKey(sx * renderAtScale, sy * renderAtScale), out var image, this)) return false;
        DrawLayerImage(_context, image, bounds);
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
            using var colorSpace = CGColorSpace.CreateSrgb();
            var layer = new CGBitmapContext(IntPtr.Zero, width, height, 8, checked(width * 4), colorSpace, CGImageAlphaInfo.PremultipliedLast);
            try
            {
                if (layer.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics cached layer has no pixel storage.");
                layer.ClearRect(new CGRect(0, 0, width, height));
                // Bitmap contexts are y-up: flip like the root, then local (bounds.X, bounds.Y) maps to the top-left pixel.
                layer.TranslateCTM(0, height); layer.ScaleCTM(1, -1);
                layer.ScaleCTM((nfloat)sx, (nfloat)sy); layer.TranslateCTM((nfloat)(-bounds.X), (nfloat)(-bounds.Y));
                _context = layer;
            }
            catch { _context = parent; layer.Dispose(); throw; }
            return () =>
            {
                _context = parent;
                try
                {
                    var image = layer.ToImage();
                    if (image is null) return;
                    DrawLayerImage(parent, image, bounds);
                    Layers.Set(key, ScaleKey(sx, sy), image);
                }
                finally { layer.Dispose(); }
            };
        });
    }

    /// <summary>Draws a captured layer into its local rectangle (the user space is y-down: flip the image locally).</summary>
    private static void DrawLayerImage(CGBitmapContext context, CGImage image, Rect bounds)
    {
        context.SaveState();
        try
        {
            context.TranslateCTM((nfloat)bounds.X, (nfloat)(bounds.Y + bounds.Height)); context.ScaleCTM(1, -1);
            context.DrawImage(new CGRect(0, 0, bounds.Width, bounds.Height), image);
        }
        finally { context.RestoreState(); }
    }
}
