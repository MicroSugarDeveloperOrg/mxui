using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

// A single bounded software mask for a large, repeated orthogonal line grid.
// No brush/clip state or GPU resource is shared with another surface/backend.
internal sealed class GdiGridStrokeCache : IDisposable
{
    private const long MaximumBytes = 16 * 1024 * 1024;
    private Bitmap? _bitmap;
    private Key? _key;
    private readonly record struct Key(DrawingPath Path, int Width, int Height, int Color, float Stroke,
        LineJoin Join, float XScale, float YScale, float X, float Y, PixelOffsetMode Offset, CompositingQuality Quality);
    internal long Bytes => _bitmap is null ? 0 : (long)_bitmap.Width * _bitmap.Height * 4;
    internal long Creations { get; private set; }
    internal long Rasterizations { get; private set; }
    internal bool TryDraw(DrawingPath path, GraphicsPath native, Graphics graphics, Pen pen, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 > MaximumBytes) { Dispose(); return false; }
        if (pen.DashStyle != DashStyle.Solid ||
            pen.StartCap != LineCap.Flat || pen.EndCap != LineCap.Flat || graphics.SmoothingMode != SmoothingMode.AntiAlias ||
            graphics.CompositingMode != CompositingMode.SourceOver || graphics.CompositingQuality != CompositingQuality.Default) return false;
        using var transform = graphics.Transform;
        var values = transform.Elements;
        if (values[1] != 0 || values[2] != 0 || values[0] <= 0 || values[3] <= 0 || !IsGrid(path)) return false;
        var bounds = native.GetBounds();
        if (bounds.Width * values[0] < width * .5 || bounds.Height * values[3] < height * .5) return false;
        var key = new Key(path, width, height, pen.Color.ToArgb(), pen.Width, pen.LineJoin,
            values[0], values[3], values[4], values[5], graphics.PixelOffsetMode, graphics.CompositingQuality);
        if (_key != key)
        {
            if (_bitmap is null || _bitmap.Width != width || _bitmap.Height != height)
            {
                Dispose(); _bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb); Creations++;
            }
            _key = null;
            var bitmap = _bitmap;
            try
            {
                using var raster = Graphics.FromImage(bitmap);
                raster.Clear(Color.Transparent);
                raster.PageUnit = GraphicsUnit.Pixel; raster.PageScale = 1;
                raster.Transform = transform;
                raster.SmoothingMode = graphics.SmoothingMode;
                raster.PixelOffsetMode = graphics.PixelOffsetMode;
                raster.CompositingQuality = graphics.CompositingQuality;
                using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Grid.Rasterize", nameof(GdiGridStrokeCache));
                raster.DrawPath(pen, native);
                _key = key; Rasterizations++;
            }
            catch { Dispose(); throw; }
        }
        var state = graphics.Save();
        try
        {
            graphics.ResetTransform();
            using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Grid.Replay", nameof(GdiGridStrokeCache));
            // Pixel-aligned replay keeps the destination's current clip, including
            // path clips and damage. The cached mask itself contains no backdrop.
            graphics.DrawImageUnscaled(_bitmap!, 0, 0);
        }
        finally { graphics.Restore(state); }
        return true;
    }
    private static bool IsGrid(DrawingPath path)
    {
        var commands = path.Commands;
        if (commands.Count < 64 || commands.Count > 1024 || commands.Count % 2 != 0) return false;
        var vertical = 0; var horizontal = 0;
        for (var i = 0; i < commands.Count; i += 2)
        {
            var a = commands[i]; var b = commands[i + 1];
            if (a.Kind != DrawingPathCommandKind.MoveTo || b.Kind != DrawingPathCommandKind.LineTo) return false;
            if (a.P1.X == b.P1.X && a.P1.Y != b.P1.Y) vertical++;
            else if (a.P1.Y == b.P1.Y && a.P1.X != b.P1.X) horizontal++;
            else return false;
        }
        return vertical >= 8 && horizontal >= 8;
    }
    public void Dispose() { _bitmap?.Dispose(); _bitmap = null; _key = null; }
}
