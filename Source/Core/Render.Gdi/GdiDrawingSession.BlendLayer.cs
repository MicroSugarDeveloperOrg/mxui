using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Rendering.Gdi;

// Blend layers on GDI+ (desktop CPU backend). A layer is an offscreen premultiplied bitmap. Source-over (with
// opacity) composites natively. Other modes need the destination pixels, which GDI+ can only read when the parent is
// itself a blend layer this session owns, so SupportsBlendMode is true for them only there. An opacity mask's
// DestinationIn layer always qualifies (its parent is the element's layer); an element blend over the window target
// does not and falls back to source-over. The pixel math is DrawingBlendKernel.
internal partial class GdiDrawingSession : IBlendLayerDrawingContext, IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext
{
    private Bitmap? _blendTarget;
    private Graphics? _blendGraphics;

    public bool SupportsBlendMode(DrawingBlendMode mode) => mode == DrawingBlendMode.SourceOver ||
        DrawingBlendKernel.Supports(mode) && _blendTarget is not null && ReferenceEquals(_graphics, _blendGraphics);

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_reusedEffectDepth > 0) return _states.Save(() => static () => { });
        using var matrix = _graphics.Transform;
        var m = matrix.Elements;
        var bounds = _targetWidth <= 0 || _targetHeight <= 0
            ? new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight)
            : BlendLayerBounds(sourceBounds, m);
        return _states.Save(() =>
        {
            if (_targetWidth <= 0 || _targetHeight <= 0) throw new InvalidOperationException("Cannot create a blend layer for an empty surface.");
            var parent = _graphics; var parentTarget = _blendTarget; var parentLayer = _blendGraphics;
            var readableParent = parentTarget is not null && ReferenceEquals(parent, parentLayer);
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var width = Math.Max(1, bounds.Width); var height = Math.Max(1, bounds.Height);
            if (checked((long)width * height * 4) > budgetBytes) throw new InvalidOperationException("Drawing layer budget exceeded.");
            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            Graphics? layer = null;
            try
            {
                layer = Graphics.FromImage(bitmap);
                layer.PageUnit = GraphicsUnit.Pixel;
                layer.PageScale = 1;
                using (var transform = parent.Transform) layer.Transform = transform;
                layer.TranslateTransform(-bounds.X, -bounds.Y, MatrixOrder.Append);
                layer.CompositingMode = CompositingMode.SourceOver;
                layer.SmoothingMode = parent.SmoothingMode;
                layer.InterpolationMode = parent.InterpolationMode;
                layer.PixelOffsetMode = parent.PixelOffsetMode;
                layer.TextRenderingHint = parent.TextRenderingHint;
                _graphics = layer; _targetWidth = width; _targetHeight = height;
                _blendTarget = bitmap; _blendGraphics = layer;
            }
            catch { layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _graphics = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                _blendTarget = parentTarget; _blendGraphics = parentLayer;
                layer.Dispose();
                try
                {
                    if (blendMode != DrawingBlendMode.SourceOver && readableParent) Blend(parentTarget!, bitmap, bounds.X, bounds.Y, width, height, blendMode, opacity);
                    else DrawWithOpacity(parent, bitmap, bounds.X, bounds.Y, width, height, opacity);
                }
                finally { bitmap.Dispose(); }
            };
        });
    }

    /// <summary>
    /// Target pixels of a blend layer: the ink (the whole target when unknown) within the current clip. Nothing outside
    /// the clip reaches the parent (Skia bounds SaveLayer by the clip the same way), so a layer sized to the whole target
    /// only adds pixels to allocate, clear and composite; on large or high-DPI windows that dominated Lottie track mattes.
    /// </summary>
    private DrawingEffectLayerBounds BlendLayerBounds(Rect? sourceBounds, float[] m)
    {
        var ink = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m[0], m[1], m[2], m[3], m[4], m[5], _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        using var region = _graphics.Clip;
        if (region.IsInfinite(_graphics) || region.IsEmpty(_graphics)) return ink;
        var clip = _graphics.ClipBounds; // world units, like the ink
        var visible = DrawingEffectLayerBounds.Map(new Rect(clip.X, clip.Y, clip.Width, clip.Height),
            m[0], m[1], m[2], m[3], m[4], m[5], _targetWidth, _targetHeight);
        var left = Math.Max(ink.X, visible.X); var top = Math.Max(ink.Y, visible.Y);
        var right = Math.Min(ink.X + ink.Width, visible.X + visible.Width);
        var bottom = Math.Min(ink.Y + ink.Height, visible.Y + visible.Height);
        // An empty intersection draws nothing visible; keep the ink layer so destination modes behave as before.
        return right > left && bottom > top ? new DrawingEffectLayerBounds(left, top, right - left, bottom - top) : ink;
    }

    private static void DrawWithOpacity(Graphics parent, Bitmap bitmap, int x, int y, int width, int height, double opacity)
    {
        var state = parent.Save();
        try
        {
            parent.ResetTransform();
            using var attributes = new ImageAttributes();
            attributes.SetColorMatrix(new ColorMatrix(new[]
            {
                new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f },
                new[] { 0f, 0f, 0f, (float)opacity, 0f }, new[] { 0f, 0f, 0f, 0f, 1f }
            }));
            parent.DrawImage(bitmap, new Rectangle(x, y, width, height), 0, 0, width, height, GraphicsUnit.Pixel, attributes);
        }
        finally { parent.Restore(state); }
    }

    /// <summary>Blends the layer into the parent layer bitmap over their intersection (both premultiplied BGRA).</summary>
    private static unsafe void Blend(Bitmap target, Bitmap layer, int x, int y, int width, int height, DrawingBlendMode mode, double opacity)
    {
        var left = Math.Max(0, x); var top = Math.Max(0, y);
        var right = Math.Min(target.Width, x + width); var bottom = Math.Min(target.Height, y + height);
        if (right <= left || bottom <= top) return;
        var area = new Rectangle(left, top, right - left, bottom - top);
        var destination = target.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        try
        {
            var source = layer.LockBits(new Rectangle(left - x, top - y, area.Width, area.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                // Both bitmaps are this session's top-down PArgb layers: composite in place, without managed copies.
                var rows = (area.Height - 1) * (long)destination.Stride + area.Width * 4L;
                var sourceRows = (area.Height - 1) * (long)source.Stride + area.Width * 4L;
                DrawingBlendKernel.Composite(new Span<byte>((void*)destination.Scan0, checked((int)rows)), destination.Stride,
                    new ReadOnlySpan<byte>((void*)source.Scan0, checked((int)sourceRows)), source.Stride, area.Width, area.Height, mode, opacity);
            }
            finally { layer.UnlockBits(source); }
        }
        finally { target.UnlockBits(destination); }
    }
}
