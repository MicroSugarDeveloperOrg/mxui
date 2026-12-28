using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Rendering.Gdi;

/// <summary>One GDI+ drawing session. <c>screen</c> enables the pixel-aligned fast paths; printing keeps plain GDI+ calls.</summary>
internal partial class GdiDrawingSession : IDrawingSession, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, ITextLayoutContext, IMultilineTextGeometryContext, IBrushDrawingContext, IBoundedOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext, IUnboundedElementKeyedRasterEffectLayerDrawingContext, IDrawingRasterScaleContext, ITextMaskDrawingContext
{
    public Point RasterScale { get { using var transform = _graphics.Transform; var m = transform.Elements; return new(Math.Sqrt(m[0] * m[0] + m[1] * m[1]), Math.Sqrt(m[2] * m[2] + m[3] * m[3])); } }
    private static readonly DrawingStrokeStyle UnitStroke = new();
    private Graphics _graphics;
    private readonly Graphics _rootGraphics;
    private readonly int _pixelWidth, _pixelHeight;
    private int _targetWidth, _targetHeight;
    private readonly double _scaleX, _scaleY;
    private readonly DrawingRasterEffectCache _effectCache;
    private readonly GraphicsState _state;
    private readonly Action _onDisposed;
    private readonly object _layoutOwner;
    private readonly long _generation;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _disposed;
    private int _reusedEffectDepth;
    private readonly bool _screen;
    private bool _insideUnboundedOpacityLayer;
    private readonly DrawingStateStack _states;
    private readonly Dictionary<DrawingImage, DrawingNativeImageCache<Bitmap>.Lease> _images = new();
    private readonly DrawingNativeImageCache<Bitmap> _imageCache;
    private readonly bool _ownsImageCache;
    // The host passes one scope for all frames of a surface generation. A session without a host owns its scope.
    private readonly TextLayoutScope _textScope;
    private readonly bool _ownsTextScope;
    private readonly GdiPathCache _pathCache;
    private readonly bool _ownsPathCache;
    internal int CachedImageCount => _images.Count;
    public IDrawingContext Context { get { CheckAccess(); return this; } }

    internal GdiDrawingSession(Graphics graphics, RenderSurfaceInfo info, Action onDisposed, bool screen = true)
        : this(graphics, info, new object(), onDisposed, new DrawingRasterEffectCache(), screen: screen) { }

    internal GdiDrawingSession(Graphics graphics, RenderSurfaceInfo info, object layoutOwner,
        Action onDisposed, DrawingRasterEffectCache effectCache, DrawingNativeImageCache<Bitmap>? imageCache = null, GdiPathCache? pathCache = null,
        TextLayoutScope? textScope = null, bool screen = true)
    {
        var scaleX = Finite(info.ScaleX);
        var scaleY = Finite(info.ScaleY);
        if (scaleX <= 0 || scaleY <= 0) throw new ArgumentOutOfRangeException(nameof(info));
        var width = Finite(info.LogicalSize.Width);
        var height = Finite(info.LogicalSize.Height);
        _screen = screen;
        _graphics = graphics;
        _rootGraphics = graphics;
        _pixelWidth = info.PixelWidth;
        _pixelHeight = info.PixelHeight;
        _targetWidth = _pixelWidth; _targetHeight = _pixelHeight;
        _scaleX = info.ScaleX;
        _scaleY = info.ScaleY;
        _layoutOwner = layoutOwner ?? throw new ArgumentNullException(nameof(layoutOwner));
        _generation = info.Generation;
        _ownsTextScope = textScope is null;
        _textScope = textScope ?? new TextLayoutScope(info);
        _onDisposed = onDisposed;
        _effectCache = effectCache;
        _ownsImageCache = imageCache is null;
        _imageCache = imageCache ?? new DrawingNativeImageCache<Bitmap>();
        _ownsPathCache = pathCache is null;
        _pathCache = pathCache ?? new GdiPathCache();
        _states = new DrawingStateStack(CheckAccess);
        _state = graphics.Save();
        try
        {
            graphics.PageUnit = GraphicsUnit.Pixel;
            graphics.PageScale = 1;
            graphics.ResetTransform();
            graphics.ScaleTransform(scaleX, scaleY);
            graphics.SetClip(new RectangleF(0, 0, width, height), CombineMode.Intersect);
            graphics.CompositingMode = CompositingMode.SourceOver;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // The GDI+ default places coordinates at pixel centers, so an edge on a pixel boundary covers half of two
            // pixels. Every other back end counts from the pixel's corner.
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            // Grayscale coverage is valid on both opaque targets and transparent
            // effect layers. SystemDefault can select aliased bitmap text.
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, () => graphics.Restore(_state));
            throw;
        }
    }

    /// <summary>Standard TextOptions as the GDI+ TextRenderingHint (rendering mode, and grid fitting for hinting); the graphics state saves it.</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options)
    {
        options.Validate();
        var fit = options.Hinting != MicroSugar.Mxui.Media.TextHintingMode.None;
        _graphics.TextRenderingHint = options.Rendering switch
        {
            MicroSugar.Mxui.Media.TextRenderingMode.Alias => fit ? System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit : System.Drawing.Text.TextRenderingHint.SingleBitPerPixel,
            MicroSugar.Mxui.Media.TextRenderingMode.SubpixelAntialias => System.Drawing.Text.TextRenderingHint.ClearTypeGridFit,
            _ => fit ? System.Drawing.Text.TextRenderingHint.AntiAliasGridFit : System.Drawing.Text.TextRenderingHint.AntiAlias
        };
    }
    /// <summary>Standard EdgeMode; the native graphics state saves and restores it.</summary>
    public void SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode mode)
    {
        if (mode is < MicroSugar.Mxui.Media.EdgeMode.Unspecified or > MicroSugar.Mxui.Media.EdgeMode.Aliased) throw new ArgumentOutOfRangeException(nameof(mode));
        _graphics.SmoothingMode = mode == MicroSugar.Mxui.Media.EdgeMode.Aliased ? SmoothingMode.None : SmoothingMode.AntiAlias;
    }
    public IDrawingState Save() => _states.Save(this,
        static session => session._graphics.Save(),
        static (session, state) => session._graphics.Restore(state));
    public IDrawingState PushOpacity(double opacity)
        => PushOpacityCore(opacity, null);
    public IDrawingState PushOpacity(double opacity, Rect sourceBounds)
        => PushOpacityCore(opacity, sourceBounds);
    private IDrawingState PushOpacityCore(double opacity, Rect? sourceBounds)
    {
        DrawingOpacity.Validate(opacity);
        if (_reusedEffectDepth > 0) return _states.Save(() => static () => { });
        using var matrix = _graphics.Transform;
        var m = matrix.Elements;
        var bounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m[0], m[1], m[2], m[3], m[4], m[5], _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        return _states.Save(() =>
        {
            if (_targetWidth <= 0 || _targetHeight <= 0)
                throw new InvalidOperationException("Cannot create an opacity layer for an empty surface.");
            var parent = _graphics;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            // Empty/offscreen groups must still accept balanced drawing commands.
            var width = Math.Max(1, bounds.Width); var height = Math.Max(1, bounds.Height);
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
                _graphics = layer;
                _targetWidth = width; _targetHeight = height;
            }
            catch { layer?.Dispose(); bitmap.Dispose(); throw; }
            var insideUnboundedOpacityLayer = _insideUnboundedOpacityLayer;
            _insideUnboundedOpacityLayer |= sourceBounds is null;
            return () =>
            {
                _graphics = parent;
                _targetWidth = parentWidth; _targetHeight = parentHeight;
                _insideUnboundedOpacityLayer = insideUnboundedOpacityLayer;
                layer.Dispose();
                try
                {
                    var state = parent.Save();
                    try
                    {
                        parent.ResetTransform();
                        using var attributes = new ImageAttributes();
                        attributes.SetColorMatrix(new ColorMatrix(new[]
                        {
                            new[] { 1f, 0f, 0f, 0f, 0f },
                            new[] { 0f, 1f, 0f, 0f, 0f },
                            new[] { 0f, 0f, 1f, 0f, 0f },
                            new[] { 0f, 0f, 0f, (float)opacity, 0f },
                            new[] { 0f, 0f, 0f, 0f, 1f }
                        }));
                        parent.DrawImage(bitmap, new Rectangle(bounds.X, bounds.Y, width, height),
                            0, 0, width, height, GraphicsUnit.Pixel, attributes);
                    }
                    finally { parent.Restore(state); }
                }
                finally { bitmap.Dispose(); }
            };
        });
    }
    public IDrawingState PushBlur(double sigma, long budgetBytes)
        => PushBlurCore(sigma, budgetBytes, null);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
        => PushBlurCore(sigma, budgetBytes, sourceBounds);
    public IDrawingState PushBlur(double sigma, long budgetBytes, EffectLayerKey key)
        => PushBlurCore(sigma, budgetBytes, null, key);
    public IDrawingState PushBlur(double sigma,long budgetBytes,Rect sourceBounds,EffectLayerKey key)=>PushBlurCore(sigma,budgetBytes,sourceBounds,key);
    private IDrawingState PushBlurCore(double sigma, long budgetBytes, Rect? sourceBounds,EffectLayerKey key=default)
    {
        _ = new DrawingBlurEffect(sigma);
        // Effect parameters are in element space and follow the current transform.
        var (sigmaX, sigmaY) = EffectSigma(sigma);
        return PushRasterEffect(image => _effectCache.Blur(image, sigmaX, sigmaY, budgetBytes),
            budgetBytes, sourceBounds,key,(0,sigma,budgetBytes));
    }
    private (double X, double Y) EffectSigma(double sigma)
    {
        using var matrix = _graphics.Transform;
        var e = matrix.Elements;
        return DrawingRasterEffectSpace.Sigma(sigma, e[0], e[1], e[2], e[3]);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect sourceBounds)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, EffectLayerKey key)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null, key);
    public IDrawingState PushDropShadow(double sigma,double offsetX,double offsetY,DrawingColor color,long budgetBytes,Rect sourceBounds,EffectLayerKey key)=>PushDropShadowCore(sigma,offsetX,offsetY,color,budgetBytes,sourceBounds,key);
    private IDrawingState PushDropShadowCore(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect? sourceBounds,EffectLayerKey key=default)
    {
        _ = new DrawingBlurEffect(sigma);
        if (double.IsNaN(offsetX) || double.IsInfinity(offsetX) ||
            double.IsNaN(offsetY) || double.IsInfinity(offsetY))
            throw new ArgumentOutOfRangeException(nameof(offsetX));
        var (sigmaX, sigmaY) = EffectSigma(sigma);
        (int X, int Y) offset;
        using (var matrix = _graphics.Transform)
        {
            var e = matrix.Elements;
            offset = DrawingRasterEffectSpace.PixelOffset(offsetX, offsetY, e[0], e[1], e[2], e[3]);
        }
        return PushRasterEffect(image => _effectCache.DropShadow(image, sigmaX, sigmaY,
            offset.X, offset.Y, color, budgetBytes), budgetBytes, sourceBounds,key,(1,sigma,offsetX,offsetY,color,budgetBytes));
    }
    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        var fills = DrawingColorFilterKernels.AffectsTransparent(matrix);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushRasterEffect(image => new DrawingRasterEffectResult(
                DrawingColorFilterKernels.Apply(image, matrix, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, (2, matrix, interpolation), fullLayer: fills));
    }
    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        var fills = DrawingColorFilterKernels.AffectsTransparent(transfer);
        return ClippedLayer.Push(this, fills ? sourceBounds : null, () => PushRasterEffect(image => new DrawingRasterEffectResult(
                DrawingColorFilterKernels.Apply(image, transfer, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, (3, transfer, interpolation), fullLayer: fills));
    }
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        using var matrix = _graphics.Transform; var e = matrix.Elements;
        var scale = DrawingPixelEffects.ScaleOf(e[0], e[1], e[2], e[3]);
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingPixelEffects.Apply(image, effect, scale), 0, 0),
            budgetBytes, layerBounds, default, (4, effect), fullLayer: true);
    }
    // fullLayer: filter every pixel of the layer, including transparent ones (filters that make
    // transparent black visible); otherwise only the box around the ink is captured.
    private IDrawingState PushRasterEffect(Func<DrawingImage, DrawingRasterEffectResult> filter,
        long budgetBytes, Rect? sourceBounds,EffectLayerKey key,object parameters, bool fullLayer = false)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_reusedEffectDepth > 0) return _states.Save(() => static () => { });
        using var parentMatrix = _graphics.Transform;
        var e = parentMatrix.Elements;
        var layerBounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, e[0], e[1], e[2], e[3], e[4], e[5],
                _targetWidth, _targetHeight)
            : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        object? signature = null;
        if (key.HasElement)
        {
            using var clipRegion = _graphics.Clip;
            var clipData = clipRegion.GetRegionData()?.Data;
            // If the native clip cannot be described, retain the uncached path.
            if (clipData is null) key = default;
            else signature = (parameters, e[0], e[1], e[2], e[3], e[4], e[5], layerBounds,
                Convert.ToBase64String(clipData), _generation, _graphics.SmoothingMode,
                _graphics.InterpolationMode, _graphics.PixelOffsetMode, _graphics.TextRenderingHint);
        }
        if (key.HasElement && _effectCache.KeyedLayers.TryGet(key, 0, 0, 0, 0, default,
            layerBounds.Width, layerBounds.Height, signature, out var retained))
            return _states.Save(() =>
            {
                var parent = _graphics;
                var saved = parent.Save();
                // Continue balanced drawing/measurement callbacks, but omit native raster work
                // for the unchanged subtree. Descendant clips intersect this empty clip.
                parent.SetClip(Rectangle.Empty, CombineMode.Replace);
                _reusedEffectDepth++;
                return () =>
                {
                    _reusedEffectDepth--;
                    parent.Restore(saved);
                    _effectCache.RecordRetainedHit();
                    CompositeRasterEffect(parent, layerBounds, retained.Result);
                };
            });
        return _states.Save(() =>
        {
            if (layerBounds.Width <= 0 || layerBounds.Height <= 0)
                throw new InvalidOperationException("Cannot create an effect layer for an empty surface.");
            var bytes = checked((long)layerBounds.Width * layerBounds.Height * 4);
            if (bytes * 2 > budgetBytes) throw new InvalidOperationException("Drawing effect layer budget exceeded.");
            var parent = _graphics;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var bitmap = new Bitmap(layerBounds.Width, layerBounds.Height, PixelFormat.Format32bppPArgb);
            Graphics? layer = null;
            try
            {
                layer = Graphics.FromImage(bitmap);
                layer.PageUnit = GraphicsUnit.Pixel;
                layer.PageScale = 1;
                using (var transform = parent.Transform) layer.Transform = transform;
                layer.TranslateTransform(-layerBounds.X, -layerBounds.Y, MatrixOrder.Append);
                using (var clip = parent.Clip) layer.SetClip(clip, CombineMode.Replace);
                layer.CompositingMode = CompositingMode.SourceOver;
                layer.SmoothingMode = parent.SmoothingMode;
                layer.InterpolationMode = parent.InterpolationMode;
                layer.PixelOffsetMode = parent.PixelOffsetMode;
                layer.TextRenderingHint = parent.TextRenderingHint;
                _graphics = layer;
                _targetWidth = layerBounds.Width; _targetHeight = layerBounds.Height;
            }
            catch { _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer?.Dispose(); bitmap.Dispose(); throw; }
            return () =>
            {
                _graphics = parent;
                _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                try
                {
                    var captureStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    var snapshot = SnapshotLayer(bitmap, fullLayer);
                    _effectCache.RecordCapture(checked(layerBounds.Width * layerBounds.Height),
                        checked(snapshot.Image.PixelWidth * snapshot.Image.PixelHeight),
                        System.Diagnostics.Stopwatch.GetTimestamp() - captureStart);
                    var result = filter(snapshot.Image);
                    var positioned = new DrawingRasterEffectResult(result.Image,
                        result.OffsetX + snapshot.OffsetX, result.OffsetY + snapshot.OffsetY);
                    if (key.HasElement && (long)result.Image.PixelWidth * result.Image.PixelHeight * 4 <= _effectCache.CapacityBytes)
                        _effectCache.KeyedLayers.Store(key, 0, 0, 0, 0, default,
                            layerBounds.Width, layerBounds.Height, positioned, result.Image, signature);
                    CompositeRasterEffect(parent, layerBounds, positioned);
                }
                finally { bitmap.Dispose(); }
            };
        });
    }
    private void CompositeRasterEffect(Graphics parent, DrawingEffectLayerBounds bounds, DrawingRasterEffectResult ink)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var filtered = GetBitmap(ink.Image);
        var state = parent.Save();
        try
        {
            parent.ResetTransform();
            // One layer pixel is one target pixel. Interpolation would mix the outermost pixels with the transparent outside.
            parent.InterpolationMode = InterpolationMode.NearestNeighbor; parent.PixelOffsetMode = PixelOffsetMode.Half;
            parent.DrawImage(filtered, checked(ink.OffsetX + bounds.X), checked(ink.OffsetY + bounds.Y),
                ink.Image.PixelWidth, ink.Image.PixelHeight);
        }
        finally { parent.Restore(state); }
        _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - started);
    }
    private static (DrawingImage Image, int OffsetX, int OffsetY) SnapshotLayer(Bitmap bitmap, bool fullLayer = false)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var row = new byte[width * 4];
            var left = width; var top = height; var right = 0; var bottom = 0;
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (var x = 0; x < width; x++)
                {
                    if (row[x * 4 + 3] == 0) continue;
                    left = Math.Min(left, x); top = Math.Min(top, y);
                    right = Math.Max(right, x + 1); bottom = Math.Max(bottom, y + 1);
                }
            }
            if (fullLayer) { left = 0; top = 0; right = width; bottom = height; }
            if (right == 0) return (DrawingImage.FromOwnedRgba32(1, 1, new byte[4]), 0, 0);
            var cropWidth = right - left; var cropHeight = bottom - top;
            var rgba = new byte[checked(cropWidth * cropHeight * 4)];
            for (var y = top; y < bottom; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                for (var x = left; x < right; x++)
                {
                    var source = x * 4;
                    var target = ((y - top) * cropWidth + x - left) * 4;
                    var a = row[source + 3];
                    rgba[target + 3] = a;
                    if (a == 0) continue;
                    rgba[target] = (byte)Math.Min(255, (row[source + 2] * 255 + a / 2) / a);
                    rgba[target + 1] = (byte)Math.Min(255, (row[source + 1] * 255 + a / 2) / a);
                    rgba[target + 2] = (byte)Math.Min(255, (row[source] * 255 + a / 2) / a);
                }
            }
            return (DrawingImage.FromOwnedRgba32(cropWidth, cropHeight, rgba), left, top);
        }
        finally { bitmap.UnlockBits(data); }
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, t) =>
    {
        using var matrix = new Matrix(Finite(t.M11), Finite(t.M12), Finite(t.M21), Finite(t.M22), Finite(t.OffsetX), Finite(t.OffsetY));
        if (!matrix.IsInvertible) throw new ArgumentOutOfRangeException(nameof(t));
        session._graphics.MultiplyTransform(matrix, MatrixOrder.Prepend);
    });
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Clip.Path", nameof(GdiDrawingSession));
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        using var pathLease = _pathCache.Acquire(path, fillRule);
        var native = pathLease.Value;
        // Explicit empty region: an empty path must hide everything, never reset the clip.
        using var region = new Region();
        region.MakeEmpty();
        if (native.PointCount > 0) region.Union(native);
        _graphics.SetClip(region, CombineMode.Intersect);
    }
    public void ClipRectangle(Rect bounds)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Clip.Rectangle", nameof(GdiDrawingSession));
        CheckAccess();
        _graphics.SetClip(ConvertBounds(bounds), CombineMode.Intersect);
    }

    void IDrawingContext.FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule)
    {
        CheckAccess();
        FillPath(DrawingPath.FromPath(path), color, fillRule);
    }
    void IDrawingContext.StrokePath(IDrawingPath path, DrawingColor color, double width)
    {
        CheckAccess();
        StrokePath(DrawingPath.FromPath(path), color, width);
    }

    public void FillPath(DrawingPath path, DrawingColor color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        using var pathLease = _pathCache.Acquire(path, fillRule);
        var native = pathLease.Value;
        if (native.PointCount == 0) return;
        using var brush = new SolidBrush(ConvertColor(color));
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Path.Fill", nameof(GdiDrawingSession));
        _graphics.FillPath(brush, native);
    }
    public void StrokePath(DrawingPath path, DrawingColor color, double width = 1)
    {
        CheckAccess();
        StrokePath(path, color, width == 1 ? UnitStroke : new DrawingStrokeStyle(width));
    }
    public void StrokePath(DrawingPath path, DrawingColor color, DrawingStrokeStyle style)
    {
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            FillPath(path.StrokeToFillPath(style), color);
            return;
        }
        var stroke = Finite(style.Width);
        if (stroke <= 0) throw new ArgumentOutOfRangeException(nameof(style));
        using var pathLease = _pathCache.Acquire(path, DrawingFillRule.NonZero);
        var native = pathLease.Value;
        if (native.PointCount == 0) return;
        var cap = style.Cap == DrawingLineCap.Round ? LineCap.Round : style.Cap == DrawingLineCap.Square ? LineCap.Square : LineCap.Flat;
        using var pen = new Pen(ConvertColor(color), stroke) { StartCap = cap, EndCap = cap,
            LineJoin = style.Join == DrawingLineJoin.Bevel ? LineJoin.Bevel : LineJoin.Round };
        if (style.DashPattern.Count > 0)
        {
            // GDI+ expresses lengths and phase as multiples of pen width.
            var dashes = new float[style.DashPattern.Count];
            for (var i = 0; i < dashes.Length; i++)
            {
                dashes[i] = Finite(style.DashPattern[i] / stroke);
                if (dashes[i] <= 0) throw new ArgumentOutOfRangeException(nameof(style));
            }
            pen.DashPattern = dashes;
            pen.DashOffset = Finite(style.DashOffset / stroke);
            pen.DashCap = DashCap.Flat;
        }
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Path.Stroke", nameof(GdiDrawingSession));
        if (_screen && _pathCache.GridStrokes.TryDraw(path, native, _graphics, pen, _targetWidth, _targetHeight)) return;
        // Preserve coverage at overlaps: the native compound path combines AA
        // masks differently from independent rectangles. The fast path needs
        // disjoint stroke + AA extents and a non-rotated device transform.
        var transform = _states.CurrentTransform;
        var scale = Math.Min(Math.Abs(transform.M11 * _scaleX), Math.Abs(transform.M22 * _scaleY));
        var rectangles = pathLease.Rectangles;
        var rectangular = color.A == 255 && style.Cap == DrawingLineCap.Flat && style.Join == DrawingLineJoin.Bevel &&
            style.DashPattern.Count == 0 && rectangles is { Length: > 0 } && transform.M12 == 0 && transform.M21 == 0 &&
            scale > 0 && pathLease.Separation > style.Width + 2 / scale;
        using var kindTiming = RenderPerformanceDiagnostics.Begin(rectangular ? "Gdi.Path.Stroke.Rectangles" : "Gdi.Path.Stroke.Other", nameof(GdiDrawingSession));
        if (rectangular) _graphics.DrawRectangles(pen, rectangles!);
        else _graphics.DrawPath(pen, native);
    }
    internal static GraphicsPath CreatePath(DrawingPath path)
    {
        var native = new GraphicsPath();
        var current = new PointF();
        try
        {
            foreach (var command in path.Commands)
            {
                var p = new PointF(Finite(command.P1.X), Finite(command.P1.Y));
                switch (command.Kind)
                {
                    case DrawingPathCommandKind.MoveTo: native.StartFigure(); current = p; break;
                    case DrawingPathCommandKind.LineTo: native.AddLine(current, p); current = p; break;
                    case DrawingPathCommandKind.CubicTo:
                        var p2 = new PointF(Finite(command.P2.X), Finite(command.P2.Y));
                        var end = new PointF(Finite(command.P3.X), Finite(command.P3.Y));
                        native.AddBezier(current, p, p2, end); current = end; break;
                    case DrawingPathCommandKind.Close: native.CloseFigure(); break;
                }
            }
            return native;
        }
        catch { native.Dispose(); throw; }
    }

    // Preserve GDI+ coverage at fractional edges. Inside an axis-aligned
    // opaque rectangle every sample is covered, so no AA is needed there.
    private bool TryFillInterior(RectangleF rect, SolidBrush brush)
    {
        using var matrix = _graphics.Transform;
        var m = matrix.Elements;
        if (m[1] != 0 || m[2] != 0 || m[0] <= 0 || m[3] <= 0 ||
            _graphics.PixelOffsetMode != PixelOffsetMode.Half ||
            _graphics.SmoothingMode != SmoothingMode.AntiAlias) return false;
        var left = MathF.Ceiling(rect.Left * m[0] + m[4]) + 1;
        var top = MathF.Ceiling(rect.Top * m[3] + m[5]) + 1;
        var right = MathF.Floor(rect.Right * m[0] + m[4]) - 1;
        var bottom = MathF.Floor(rect.Bottom * m[3] + m[5]) - 1;
        if (!(left >= -32768 && top >= -32768 && right <= 32768 && bottom <= 32768 &&
              right > left && bottom > top && (right - left) * (bottom - top) >= 65536)) return false;
        var interior = RectangleF.FromLTRB(left, top, right, bottom);
        var saved = _graphics.Save();
        try
        {
            _graphics.ResetTransform();
            _graphics.SmoothingMode = SmoothingMode.None;
            _graphics.FillRectangle(brush, interior);
            _graphics.SmoothingMode = SmoothingMode.AntiAlias;
            _graphics.SetClip(interior, CombineMode.Exclude);
            _graphics.Transform = matrix;
            _graphics.FillRectangle(brush, rect);
        }
        finally { _graphics.Restore(saved); }
        return true;
    }
    public void FillRectangle(Rect bounds, DrawingColor color)
    {
        CheckAccess();
        var rect = ConvertBounds(bounds);
        if (bounds.IsEmpty) return;
        using var brush = new SolidBrush(ConvertColor(color));

        if (!_screen || color.A != 255 || rect.Width * rect.Height < 32768 || !TryFillInterior(rect, brush))
            _graphics.FillRectangle(brush, rect);
    }

    public void FillEllipse(Rect bounds, DrawingColor color)
    {
        CheckAccess();
        var rect = ConvertBounds(bounds);
        if (bounds.IsEmpty) return;
        using var brush = new SolidBrush(ConvertColor(color));
        _graphics.FillEllipse(brush, rect);
    }

    public void DrawLine(Point start, Point end, DrawingColor color, double width = 1)
    {
        CheckAccess();
        var x1 = Finite(start.X); var y1 = Finite(start.Y);
        var x2 = Finite(end.X); var y2 = Finite(end.Y);
        var stroke = Finite(width);
        if (stroke <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if ((x1 == x2) != (y1 == y2))
        {
            // The same pixels as every other back end. GDI+ also covers part of the pixels after both ends of a line.
            using var brush = new SolidBrush(ConvertColor(color));
            var half = stroke / 2;
            _graphics.FillRectangle(brush, x1 == x2 ? RectangleF.FromLTRB(x1 - half, Math.Min(y1, y2), x1 + half, Math.Max(y1, y2))
                : RectangleF.FromLTRB(Math.Min(x1, x2), y1 - half, Math.Max(x1, x2), y1 + half));
            return;
        }
        using var pen = new Pen(ConvertColor(color), stroke) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
        _graphics.DrawLine(pen, x1, y1, x2, y2);
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        var interpolation = Interpolation(sampling);
        image.ValidateSourceRectangle(source);
        var target = ConvertBounds(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;
        if (target.Width <= 0 || target.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(destination),
                "The non-empty destination rectangle cannot be represented by GDI+.");
        var sourceBounds = ConvertBounds(source, nameof(source));
        if (sourceBounds.Width <= 0 || sourceBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(source),
                "The non-empty source rectangle cannot be represented by GDI+.");
        var bitmap = GetBitmap(image);
        var fullFrame = image.IsTransient && image.PixelWidth == _pixelWidth && image.PixelHeight == _pixelHeight &&
            source == new Rect(0, 0, _pixelWidth, _pixelHeight);
        DrawBitmap(bitmap, sourceBounds, target, sampling, interpolation, fullFrame);
    }

    internal void DrawBorrowedRasterFrame(Bitmap bitmap)
    {
        CheckAccess();
        var source = new RectangleF(0, 0, _pixelWidth, _pixelHeight);
        var target = new RectangleF(0, 0, (float)(_pixelWidth / _scaleX), (float)(_pixelHeight / _scaleY));
        DrawBitmap(bitmap, source, target, ImageSampling.Linear, InterpolationMode.Bilinear, fullFrame: true);
        // Finish reading the borrowed pixels before the bitmap and Skia surface are released.
        _graphics.Flush(FlushIntention.Sync);
    }

    private void DrawBitmap(Bitmap bitmap, RectangleF sourceBounds, RectangleF target,
        ImageSampling sampling, InterpolationMode interpolation, bool fullFrame)
    {
        if (fullFrame && TryDrawPixelAlignedFrame(bitmap, target, sampling)) return;
        var oldInterpolation = _graphics.InterpolationMode;
        var oldPixelOffset = _graphics.PixelOffsetMode;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        try
        {
            _graphics.InterpolationMode = interpolation;
            if (sampling == ImageSampling.Nearest) _graphics.PixelOffsetMode = PixelOffsetMode.Half;
            using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Image.Draw", nameof(GdiDrawingSession));
            _graphics.DrawImage(bitmap, new[]
            {
                new PointF(target.Left, target.Top),
                new PointF(target.Right, target.Top),
                new PointF(target.Left, target.Bottom)
            }, sourceBounds, GraphicsUnit.Pixel, attributes);
        }
        finally
        {
            _graphics.InterpolationMode = oldInterpolation;
            _graphics.PixelOffsetMode = oldPixelOffset;
        }
    }

    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        var target = ConvertBounds(bounds);
        if (bounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds), out var sourceBounds);

        var state = _graphics.Save();
        try
        {
            _graphics.SetClip(target, CombineMode.Intersect);
            DrawImageBrushTiles(brush, sourceBounds, tiles);
        }
        finally { _graphics.Restore(state); }
    }

    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        var brushClip = ConvertBounds(brushBounds, nameof(brushBounds));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(
            brush, brushBounds, nameof(brushBounds), out var sourceBounds);

        using var pathLease = _pathCache.Acquire(path, fillRule);
        var nativePath = pathLease.Value;
        var state = _graphics.Save();
        try
        {
            _graphics.SetClip(nativePath, CombineMode.Intersect);
            _graphics.SetClip(brushClip, CombineMode.Intersect);
            DrawImageBrushTiles(brush, sourceBounds, tiles);
        }
        finally { _graphics.Restore(state); }
    }

    private static IEnumerable<DrawingImageBrushTile> ValidateImageBrushTiles(
        DrawingImageBrush brush,
        Rect bounds,
        string boundsParameterName,
        out RectangleF sourceBounds)
    {
        sourceBounds = ConvertBounds(brush.Source, nameof(brush));
        if (sourceBounds.Width <= 0 || sourceBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(brush),
                "The image-brush source rectangle cannot be represented by GDI+.");

        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
        foreach (var tile in tiles)
        {
            var destination = ConvertBounds(tile.Destination, boundsParameterName);
            if (destination.Width <= 0 || destination.Height <= 0)
                throw new ArgumentOutOfRangeException(boundsParameterName,
                    "An image-brush tile cannot be represented by GDI+.");
        }
        return tiles;
    }

    private void DrawImageBrushTiles(
        DrawingImageBrush brush,
        RectangleF source,
        IEnumerable<DrawingImageBrushTile> tiles)
    {
        var bitmap = GetBitmap(brush.Image);
        // Tile boundaries are sampling partitions, not visible geometry. Antialiasing each image
        // parallelogram independently leaves partially covered pixels between fractional tiles.
        _graphics.SmoothingMode = SmoothingMode.None;
        _graphics.InterpolationMode = Interpolation(brush.Sampling);
        if (brush.Sampling == ImageSampling.Nearest) _graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var attributes = new ImageAttributes();
        attributes.SetWrapMode(WrapMode.TileFlipXY);
        foreach (var tile in tiles)
        {
            var destination = ConvertBounds(tile.Destination);
            if (!tile.FlipX && !tile.FlipY)
            {
                _graphics.DrawImage(bitmap, new[]
                {
                    new PointF(destination.Left, destination.Top),
                    new PointF(destination.Right, destination.Top),
                    new PointF(destination.Left, destination.Bottom)
                }, source, GraphicsUnit.Pixel, attributes);
                continue;
            }

            var points = new[]
            {
                new PointF(tile.FlipX ? destination.Right : destination.Left,
                    tile.FlipY ? destination.Bottom : destination.Top),
                new PointF(tile.FlipX ? destination.Left : destination.Right,
                    tile.FlipY ? destination.Bottom : destination.Top),
                new PointF(tile.FlipX ? destination.Right : destination.Left,
                    tile.FlipY ? destination.Top : destination.Bottom)
            };
            _graphics.DrawImage(bitmap, points, source, GraphicsUnit.Pixel, attributes);
        }
    }

    private static InterpolationMode Interpolation(ImageSampling sampling)
        => sampling switch
        {
            ImageSampling.Linear => InterpolationMode.Bilinear,
            ImageSampling.Nearest => InterpolationMode.NearestNeighbor,
            ImageSampling.HighQuality => InterpolationMode.HighQualityBicubic,
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };

    public void DrawText(string text, Point origin, DrawingColor color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        var x = Finite(origin.X); var y = Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();
        using var font = GdiFontFactory.Create(style, defaultFamily: DefaultFamily);
        using var brush = new SolidBrush(ConvertColor(color));
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip;
        // GenericTypographic's layout origin is its top edge; no baseline conversion leaks into the contract.
        var offset = _graphics.PixelOffsetMode;
        _graphics.PixelOffsetMode = PixelOffsetMode.Default; // Grid-fitted glyphs already stand on whole pixels.
        try { _graphics.DrawString(text, font, brush, x, y, format); }
        finally { _graphics.PixelOffsetMode = offset; }
    }
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        if (request is null) throw new ArgumentNullException(nameof(request));
        return GdiTextLayout.Create(_graphics, request, _layoutOwner, _generation, DefaultFamily)
            .BindGeometry(_textScope, _graphics, _scaleX, _scaleY);
    }
    public void StrokeTextLayout(TextLayout layout, Point origin, DrawingColor color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess(); DrawingTextStroke.Padding(style);
        if (layout is not GdiTextLayout native) throw new ArgumentException("The layout belongs to another text backend.", nameof(layout));
        native.Draw(_graphics, _layoutOwner, _generation, Finite(origin.X), Finite(origin.Y), ConvertColor(color), style);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, DrawingColor color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        var x = Finite(origin.X); var y = Finite(origin.Y);
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        var surfaceScale = _screen && _insideUnboundedOpacityLayer && _scaleX == _scaleY ? (float)_scaleX : 1;
        native.Draw(_graphics, _layoutOwner, _generation, x, y, ConvertColor(color), surfaceScale: surfaceScale);
    }
    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_graphics, _layoutOwner, _generation, textPosition);
    }
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, textPosition);
        CheckAccess();
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_graphics, _layoutOwner, _generation, textPosition);
    }
    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_graphics, _layoutOwner, _generation, point);
    }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_graphics, _layoutOwner, _generation, point);
    }
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not GdiTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_graphics, _layoutOwner, _generation, start, length);
    }
    public void FillRectangle(Rect bounds, MicroSugar.Mxui.Media.Brush brush)
    {
        CheckAccess();
        var rect = ConvertBounds(bounds);
        ValidateBrush(brush);
        if (bounds.IsEmpty) return;
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid) { FillRectangle(bounds, solid.Color); return; }
        if (brush is MicroSugar.Mxui.Media.RadialGradientBrush radial)
        {
            FillRadialRectangle(rect, radial);
            return;
        }
        FillLinear(rect, rect, RequireLinear(brush), native => _graphics.FillRectangle(native, rect));
    }
    public void FillPath(DrawingPath path, Rect brushBounds, MicroSugar.Mxui.Media.Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        var rect = ConvertBounds(brushBounds, nameof(brushBounds));
        ValidateBrush(brush);
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid) { FillPath(path, solid.Color, fillRule); return; }
        using var pathLease = _pathCache.Acquire(path, fillRule);
        var nativePath = pathLease.Value;
        if (brush is MicroSugar.Mxui.Media.RadialGradientBrush radial)
        {
            FillRadialPath(nativePath, rect, radial);
            return;
        }
        FillLinear(rect, RectangleF.Union(rect, nativePath.GetBounds()), RequireLinear(brush), native => _graphics.FillPath(native, nativePath));
    }
    private static MicroSugar.Mxui.Media.LinearGradientBrush RequireLinear(MicroSugar.Mxui.Media.Brush brush)
        => brush as MicroSugar.Mxui.Media.LinearGradientBrush ?? throw new NotSupportedException($"Drawing brush '{brush.GetType().Name}' is not supported by GDI+.");
    private static void ValidateBrush(MicroSugar.Mxui.Media.Brush brush)
    {
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush or
            MicroSugar.Mxui.Media.LinearGradientBrush or
            MicroSugar.Mxui.Media.RadialGradientBrush) return;
        throw new NotSupportedException($"Drawing brush '{brush.GetType().Name}' is not supported by GDI+.");
    }
    /// <summary>
    /// GDI+ linear brushes always wrap (there is no clamp mode). When a Pad gradient's axis does not span the filled
    /// area, the plane is partitioned into exclusive clip regions: the axis band keeps the unmodified brush, and the
    /// parts before and after it take the first and last stop colours. Extending the brush axis instead would put the
    /// pad stops into GDI+'s preset blend, which smooths each pad corner by several channel levels. The gradient
    /// parameter is affine in user space, so Graphics.Transform maps the fill and the regions alike.
    /// </summary>
    private void FillLinear(RectangleF bounds, RectangleF coverage, MicroSugar.Mxui.Media.LinearGradientBrush gradient,
        Action<System.Drawing.Brush> fill)
    {
        var pad = gradient.SpreadMethod == MicroSugar.Mxui.Media.GradientSpreadMethod.Pad;
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, new MicroSugar.Mxui.Size(bounds.Width, bounds.Height)); // standard SpreadMethod
        var axis = LinearGradientAxis.Resolve(new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height), gradient);
        var start = new PointF(Finite(axis.Start.X), Finite(axis.Start.Y));
        var end = new PointF(Finite(axis.End.X), Finite(axis.End.Y));
        using var native = new System.Drawing.Drawing2D.LinearGradientBrush(start, end, System.Drawing.Color.Black, System.Drawing.Color.Black);
        native.InterpolationColors = CreateLinearBlend(gradient.GradientStops);
        // Mirroring keeps the end colour on both sides of each axis end for antialiased pixels just past it.
        if (pad) native.WrapMode = WrapMode.TileFlipX;
        double sx = start.X, sy = start.Y, dx = end.X - sx, dy = end.Y - sy, length = dx * dx + dy * dy;
        double min = 0, max = 1, low = double.PositiveInfinity, high = double.NegativeInfinity;
        if (pad && length > 0 && !double.IsInfinity(length))
        {
            foreach (var (x, y) in new[] { (coverage.Left, coverage.Top), (coverage.Right, coverage.Top),
                (coverage.Left, coverage.Bottom), (coverage.Right, coverage.Bottom) })
            {
                var t = ((x - sx) * dx + (y - sy) * dy) / length; min = Math.Min(min, t); max = Math.Max(max, t);
                var s = ((x - sx) * -dy + (y - sy) * dx) / length; low = Math.Min(low, s); high = Math.Max(high, s);
            }
        }
        if (min >= 0 && max <= 1) { fill(native); return; }
        // Quadrilateral S + a*d + b*n (n is d turned a quarter), one axis length beyond the fill on every side.
        GraphicsPath Band(double a0, double a1)
        {
            var band = new GraphicsPath();
            PointF At(double a, double b) => new(Finite(sx + a * dx - b * dy), Finite(sy + a * dy + b * dx));
            band.AddPolygon(new[] { At(a0, low - 1), At(a1, low - 1), At(a1, high + 1), At(a0, high + 1) });
            return band;
        }
        using var whole = Band(min - 1, max + 1);
        using var beforePath = Band(min - 1, 0);
        using var afterPath = Band(1, max + 1);
        using var before = new Region(beforePath);
        using var after = new Region(afterPath);
        using var middle = new Region(whole);
        middle.Exclude(before); middle.Exclude(after);
        void FillWithin(Region region, System.Drawing.Brush brush)
        {
            var state = _graphics.Save();
            try { _graphics.SetClip(region, CombineMode.Intersect); fill(brush); }
            finally { _graphics.Restore(state); }
        }
        if (min < 0) { using var first = new SolidBrush(ConvertColor(gradient.GradientStops[0].Color)); FillWithin(before, first); }
        FillWithin(middle, native);
        if (max > 1) { using var last = new SolidBrush(ConvertColor(gradient.GradientStops[^1].Color)); FillWithin(after, last); }
    }
    private static ColorBlend CreateLinearBlend(
        IReadOnlyList<MicroSugar.Mxui.Media.GradientStop> stops)
    {
        var addStart = stops[0].Offset > 0 ? 1 : 0;
        var addEnd = stops[^1].Offset < 1 ? 1 : 0;
        var count = stops.Count + addStart + addEnd;
        var positions = new float[count];
        var colors = new System.Drawing.Color[count];
        var index = 0;
        if (addStart != 0)
        {
            positions[index] = 0;
            colors[index++] = ConvertColor(stops[0].Color);
        }
        foreach (var stop in stops)
        {
            positions[index] = (float)stop.Offset;
            colors[index++] = ConvertColor(stop.Color);
        }
        if (addEnd != 0)
        {
            positions[index] = 1;
            colors[index] = ConvertColor(stops[^1].Color);
        }
        return new ColorBlend(count)
        {
            Positions = positions,
            Colors = colors
        };
    }
    private void FillRadialRectangle(RectangleF bounds, MicroSugar.Mxui.Media.RadialGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, new MicroSugar.Mxui.Size(bounds.Width, bounds.Height)); // standard SpreadMethod
        if (!gradient.Center.Equals(gradient.Origin))
        {
            FillFocalRadial(bounds, bounds, gradient, null);
            return;
        }
        var native = CreateRadialBrush(bounds, gradient, out var ellipse);
        using (ellipse)
        using (native)
        using (var edge = new SolidBrush(ConvertColor(gradient.GradientStops[^1].Color)))
        using (var outside = new Region(bounds))
        {
            var state = _graphics.Save();
            try
            {
                _graphics.SetClip(bounds, CombineMode.Intersect);
                outside.Exclude(ellipse);
                _graphics.FillRegion(edge, outside);
                _graphics.FillPath(native, ellipse);
            }
            finally { _graphics.Restore(state); }
        }
    }
    private void FillRadialPath(GraphicsPath path, RectangleF bounds, MicroSugar.Mxui.Media.RadialGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, new MicroSugar.Mxui.Size(bounds.Width, bounds.Height)); // standard SpreadMethod
        if (!gradient.Center.Equals(gradient.Origin))
        {
            var target = path.GetBounds();
            if (target.Width > 0 && target.Height > 0) FillFocalRadial(bounds, target, gradient, path);
            return;
        }
        var native = CreateRadialBrush(bounds, gradient, out var ellipse);
        using (ellipse)
        using (native)
        using (var edge = new SolidBrush(ConvertColor(gradient.GradientStops[^1].Color)))
        using (var outside = new Region(path))
        {
            var state = _graphics.Save();
            try
            {
                _graphics.SetClip(path, CombineMode.Intersect);
                outside.Exclude(ellipse);
                _graphics.FillRegion(edge, outside);
                _graphics.FillPath(native, ellipse);
            }
            finally { _graphics.Restore(state); }
        }
    }
    private void FillFocalRadial(RectangleF bounds, RectangleF target,
        MicroSugar.Mxui.Media.RadialGradientBrush gradient, GraphicsPath? clip)
    {
        using var transform = _graphics.Transform;
        var m = transform.Elements;
        var sx = Math.Sqrt(m[0] * m[0] + m[1] * m[1]);
        var sy = Math.Sqrt(m[2] * m[2] + m[3] * m[3]);
        var image = RadialGradientSampler.Rasterize(gradient, new Size(bounds.Width, bounds.Height),
            new Rect(target.X - bounds.X, target.Y - bounds.Y, target.Width, target.Height), sx, sy);
        using var bitmap = CreateBitmap(image);
        var state = _graphics.Save();
        try
        {
            if (clip is not null) _graphics.SetClip(clip, CombineMode.Intersect);
            else _graphics.SetClip(target, CombineMode.Intersect);
            _graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            _graphics.PixelOffsetMode = PixelOffsetMode.Half;
            _graphics.DrawImage(bitmap, new[] { new PointF(target.Left, target.Top),
                new PointF(target.Right, target.Top), new PointF(target.Left, target.Bottom) },
                new RectangleF(0, 0, bitmap.Width, bitmap.Height), GraphicsUnit.Pixel);
        }
        finally { _graphics.Restore(state); }
    }
    private static PathGradientBrush CreateRadialBrush(
        RectangleF bounds,
        MicroSugar.Mxui.Media.RadialGradientBrush gradient,
        out GraphicsPath ellipse)
    {
        var projection = MicroSugar.Mxui.Media.RadialGradientProjection.Project(
            gradient, new MicroSugar.Mxui.Size(bounds.Width, bounds.Height));
        if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        if (!projection.IsOriginCentered)
            throw new NotSupportedException("GDI+ immediate drawing supports only concentric radial gradients (R1).");

        var ellipseBounds = new RectangleF(
            Finite(bounds.X + projection.CenterPx.X - projection.RadiusXPx),
            Finite(bounds.Y + projection.CenterPx.Y - projection.RadiusYPx),
            Finite(projection.RadiusXPx * 2),
            Finite(projection.RadiusYPx * 2));
        ellipse = new GraphicsPath();
        PathGradientBrush? native = null;
        try
        {
            ellipse.AddEllipse(ellipseBounds);
            native = new PathGradientBrush(ellipse)
            {
                CenterPoint = new PointF(
                    Finite(bounds.X + projection.CenterPx.X),
                    Finite(bounds.Y + projection.CenterPx.Y)),
                CenterColor = ConvertColor(projection.GradientStops[0].Color)
            };
            var edge = ConvertColor(projection.GradientStops[^1].Color);
            var surround = new System.Drawing.Color[native.SurroundColors.Length];
            Array.Fill(surround, edge);
            native.SurroundColors = surround;
            native.InterpolationColors = CreateRadialBlend(projection.GradientStops);
            return native;
        }
        catch
        {
            native?.Dispose();
            ellipse.Dispose();
            throw;
        }
    }
    private static ColorBlend CreateRadialBlend(IReadOnlyList<MicroSugar.Mxui.Media.GradientStop> stops)
    {
        var addCenter = stops[0].Offset > 0 ? 1 : 0;
        var addEdge = stops[^1].Offset < 1 ? 1 : 0;
        var count = stops.Count + addCenter + addEdge;
        var sourcePositions = new double[count];
        var sourceColors = new System.Drawing.Color[count];
        var index = 0;
        if (addCenter != 0)
        {
            sourcePositions[index] = 0;
            sourceColors[index++] = ConvertColor(stops[0].Color);
        }
        foreach (var stop in stops)
        {
            sourcePositions[index] = stop.Offset;
            sourceColors[index++] = ConvertColor(stop.Color);
        }
        if (addEdge != 0)
        {
            sourcePositions[index] = 1;
            sourceColors[index] = ConvertColor(stops[^1].Color);
        }

        var positions = new float[count];
        var colors = new System.Drawing.Color[count];
        for (var i = 0; i < count; i++)
        {
            var source = count - 1 - i;
            positions[i] = (float)(1 - sourcePositions[source]);
            colors[i] = sourceColors[source];
        }
        return new ColorBlend(count) { Positions = positions, Colors = colors };
    }

    private Bitmap GetBitmap(DrawingImage image)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Image.Prepare", nameof(GdiDrawingSession));
        if (_images.TryGetValue(image, out var existing)) return existing.Value;
        var lease = _imageCache.Acquire(image, CreateBitmap);
        try { _images.Add(image, lease); return lease.Value; }
        catch { lease.Dispose(); throw; }
    }

    private bool TryDrawPixelAlignedFrame(Bitmap bitmap, RectangleF target, ImageSampling sampling)
    {
        // Complete backing frames can bypass the general image sampler when their device edges align.
        if (!ReferenceEquals(_graphics, _rootGraphics) || target.X != 0 || target.Y != 0 ||
            (double)target.Width * (float)_scaleX != _pixelWidth ||
            (double)target.Height * (float)_scaleY != _pixelHeight) return false;
        using var transform = _graphics.Transform;
        var elements = transform.Elements;
        if (elements[0] != (float)_scaleX || elements[3] != (float)_scaleY ||
            elements[1] != 0 || elements[2] != 0 || elements[4] != 0 || elements[5] != 0) return false;
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Image.Draw.PixelAligned", nameof(GdiDrawingSession));
        var state = _graphics.Save();
        try
        {
            // Clip remains in device space when the world transform is reset.
            _graphics.ResetTransform();
            _graphics.InterpolationMode = Interpolation(sampling);
            if (sampling == ImageSampling.Nearest) _graphics.PixelOffsetMode = PixelOffsetMode.Half;
            _graphics.DrawImageUnscaled(bitmap, 0, 0);
        }
        finally { _graphics.Restore(state); }
        return true;
    }

    private static Bitmap CreateBitmap(DrawingImage image)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gdi.Image.CreateBitmap", nameof(GdiDrawingSession));
        var bitmap = new Bitmap(image.PixelWidth, image.PixelHeight, PixelFormat.Format32bppArgb);
        try
        {
            var rgba = image.PixelsForReadOnlyUse;
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[bitmap.Width * 4];
                for (var y = 0; y < bitmap.Height; y++)
                {
                    var sourceOffset = y * row.Length;
                    for (var x = 0; x < row.Length; x += 4)
                    {
                        row[x] = rgba[sourceOffset + x + 2];
                        row[x + 1] = rgba[sourceOffset + x + 1];
                        row[x + 2] = rgba[sourceOffset + x];
                        row[x + 3] = rgba[sourceOffset + x + 3];
                    }
                    Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }

            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    private static RectangleF ConvertBounds(Rect bounds, string parameterName = "bounds")
    {
        if (!NativeFinite(bounds.X) || !NativeFinite(bounds.Y) ||
            !NativeFinite(bounds.Width) || !NativeFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !NativeFinite(bounds.Right) || !NativeFinite(bounds.Bottom))
            throw new ArgumentOutOfRangeException(parameterName);
        return new RectangleF((float)bounds.X, (float)bounds.Y,
            (float)bounds.Width, (float)bounds.Height);
    }
    private static bool NativeFinite(double value) => !double.IsNaN(value) &&
        !double.IsInfinity(value) && value <= float.MaxValue && value >= -float.MaxValue;
    private static float Finite(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value > float.MaxValue || value < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
    private static System.Drawing.Color ConvertColor(DrawingColor color)
        => System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
    /// <summary>The family of text without an available font; null uses the Windows message font.</summary>
    private protected virtual Func<System.Drawing.FontFamily>? DefaultFamily => null;

    private protected void CheckAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId) throw new InvalidOperationException("Drawing must run on the host UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(GdiDrawingSession));
    }
    public void Dispose()
    {
        if (Environment.CurrentManagedThreadId != _threadId) throw new InvalidOperationException("Drawing must run on the host UI thread.");
        if (_disposed) return;
        _disposed = true;
        DrawingSessionCleanup.Run(
            () => _states.Close(),
            () => DrawingSessionCleanup.DisposeAll(_images.Values),
            () => _images.Clear(),
            () => { if (_ownsImageCache) _imageCache.Dispose(); },
            () => { if (_ownsPathCache) _pathCache.Dispose(); },
            () => { if (_ownsTextScope) _textScope.Retire(); },
            () => _rootGraphics.Restore(_state),
            _onDisposed);
    }
}
