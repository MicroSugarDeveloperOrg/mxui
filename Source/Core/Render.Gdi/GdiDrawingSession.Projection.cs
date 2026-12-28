using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

// 3D projection (Rotate3DTransform). GDI+ has no perspective: the subtree is captured in a premultiplied bitmap and
// resampled through the device homography by the shared CPU kernel (desktop only), then drawn at its device extent.
internal partial class GdiDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        if (_reusedEffectDepth > 0) return _states.Save(() => static () => { });
        if (_targetWidth <= 0 || _targetHeight <= 0) throw new InvalidOperationException("Cannot create a projection layer for an empty surface.");
        using var matrix = _graphics.Transform;
        var m = matrix.Elements;
        var bounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m[0], m[1], m[2], m[3], m[4], m[5], _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        var width = Math.Max(1, bounds.Width); var height = Math.Max(1, bounds.Height);
        if (checked((long)width * height * 8) > budgetBytes) throw new InvalidOperationException("Drawing projection layer budget exceeded.");
        var composite = transform.ToDeviceComposite(new DrawingTransform(m[0], m[1], m[2], m[3], m[4], m[5]), bounds.X, bounds.Y);
        return _states.Save(() =>
        {
            var parent = _graphics;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            Graphics? layer = null;
            try
            {
                layer = Graphics.FromImage(bitmap);
                layer.PageUnit = GraphicsUnit.Pixel; layer.PageScale = 1;
                using (var current = parent.Transform) layer.Transform = current;
                layer.TranslateTransform(-bounds.X, -bounds.Y, MatrixOrder.Append);
                layer.CompositingMode = CompositingMode.SourceOver;
                layer.SmoothingMode = parent.SmoothingMode; layer.InterpolationMode = parent.InterpolationMode;
                layer.PixelOffsetMode = parent.PixelOffsetMode; layer.TextRenderingHint = parent.TextRenderingHint;
                _graphics = layer; _targetWidth = width; _targetHeight = height;
            }
            catch { layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _graphics = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                try { CompositeProjection(parent, bitmap, composite, parentWidth, parentHeight); }
                finally { bitmap.Dispose(); }
            };
        });
    }

    private static void CompositeProjection(Graphics parent, Bitmap layer, DrawingProjectiveTransform composite, int surfaceWidth, int surfaceHeight)
    {
        if (!DrawingProjectiveResampler.TryGetBounds(composite, layer.Width, layer.Height, surfaceWidth, surfaceHeight, out var area)) return;
        var source = new byte[layer.Width * layer.Height * 4];
        var read = layer.LockBits(new Rectangle(0, 0, layer.Width, layer.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try { for (var y = 0; y < layer.Height; y++) Marshal.Copy(read.Scan0 + y * read.Stride, source, y * layer.Width * 4, layer.Width * 4); }
        finally { layer.UnlockBits(read); }
        var pixels = new byte[area.Width * area.Height * 4];
        DrawingProjectiveResampler.Resample(source, layer.Width, layer.Height, layer.Width * 4, composite, pixels, area, area.Width * 4);
        using var projected = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        var write = projected.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try { for (var y = 0; y < area.Height; y++) Marshal.Copy(pixels, y * area.Width * 4, write.Scan0 + y * write.Stride, area.Width * 4); }
        finally { projected.UnlockBits(write); }
        var state = parent.Save();
        try
        {
            parent.ResetTransform();
            parent.DrawImage(projected, new Rectangle(area.X, area.Y, area.Width, area.Height), 0, 0, area.Width, area.Height, GraphicsUnit.Pixel);
        }
        finally { parent.Restore(state); }
    }
}
