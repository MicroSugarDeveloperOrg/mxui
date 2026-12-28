using global::Android.Graphics;
using global::Android.Views;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Android.Rendering;

// Software-only retained pixels. Scene replay takes place before acquiring the
// SurfaceHolder lock, so it can also repair buffers with expanded native damage.
// Native Canvas/HWUI, EGL and Skia GPU never acquire this bitmap.
internal sealed class AndroidSoftwareFrameBuffer : IDisposable
{
    internal const long MaximumBytes = 64L * 1024 * 1024;
    private Bitmap? _bitmap;
    private long _generation;
    private bool _valid;
    private bool _rgb565;
    internal bool HasValidFrame(RenderSurfaceInfo info, Format format)
        => _valid && _generation == info.Generation && _rgb565 == (format == Format.Rgb565) &&
           _bitmap is { } bitmap && bitmap.Width == info.PixelWidth && bitmap.Height == info.PixelHeight;

    internal Bitmap? Acquire(RenderSurfaceInfo info, Format format, out bool repaintAll)
    {
        repaintAll = !_valid;
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0 ||
            (long)info.PixelWidth * info.PixelHeight > MaximumBytes / 4)
        { Dispose(); return null; }
        var rgb565 = format == Format.Rgb565;
        if (_bitmap is null || _rgb565 != rgb565 || _bitmap.Width != info.PixelWidth || _bitmap.Height != info.PixelHeight ||
            _generation != info.Generation)
        {
            Dispose();
            _bitmap = Bitmap.CreateBitmap(info.PixelWidth, info.PixelHeight, rgb565 ? Bitmap.Config.Rgb565! : Bitmap.Config.Argb8888!)
                ?? throw new InvalidOperationException("Cannot create the software frame buffer.");
            _generation = info.Generation;
            _rgb565 = rgb565;
            repaintAll = true;
        }
        return _bitmap;
    }

    internal void Present(ISurfaceHolder holder, RenderSurfaceInfo info, Rect? damage)
    {
        var bitmap = _bitmap ?? throw new InvalidOperationException("No software frame buffer.");
        using var dirty = _valid ? AndroidDrawingSession.ToPhysicalDamage(damage, info) : null;
        var partial = dirty is not null && (dirty.Width() < bitmap.Width || dirty.Height() < bitmap.Height);
        _valid = false;
        global::Android.Graphics.Canvas canvas;
        using (RenderPerformanceDiagnostics.Begin("Android.Canvas.Lock", partial ? "software.partial" : "software.full"))
            canvas = (partial ? holder.LockCanvas(dirty!) : holder.LockCanvas())
                ?? throw new InvalidOperationException("Android surface cannot be locked for drawing.");
        var matchesSize = canvas.Width == bitmap.Width && canvas.Height == bitmap.Height;
        try
        {
            // The lock may expand dirty to repair a recycled buffer. The retained
            // bitmap contains current pixels for that entire region.
            var repair = partial && matchesSize ? dirty : null;
            var subject = RenderPerformanceDiagnostics.Sink is null ? "software"
                : $"software {(repair?.Width() ?? canvas.Width)}x{(repair?.Height() ?? canvas.Height)}/{canvas.Width}x{canvas.Height}";
            using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Copy", subject);
            using var paint = new Paint();
            using var replace = new PorterDuffXfermode(PorterDuff.Mode.Src!);
            paint.SetXfermode(replace);
            // Explicit physical rectangles ignore Bitmap/Canvas density metadata.
            // At steady size this is an unfiltered 1:1 copy; a native resize that
            // precedes SurfaceChanged discards retained validity below.
            if (repair is not null) canvas.DrawBitmap(bitmap, repair, repair, paint);
            else
            {
                using var bounds = new global::Android.Graphics.Rect(0, 0, canvas.Width, canvas.Height);
                canvas.DrawBitmap(bitmap, null, bounds, paint);
            }
        }
        finally
        {
            using var timing = RenderPerformanceDiagnostics.Begin("Android.Canvas.Post", "software");
            holder.UnlockCanvasAndPost(canvas);
        }
        _valid = matchesSize;
    }

    internal void Invalidate() => _valid = false;
    public void Dispose()
    { _valid = false; var bitmap = _bitmap; _bitmap = null; bitmap?.Dispose(); }
}
