using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.GTK4.Rendering;

/// <summary>Borrowed Cairo target. GTK already supplies the logical transform and damage clip.</summary>
internal sealed partial class Gtk4DrawingSession : IDrawingSession, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, ITextMaskDrawingContext, IMultilineTextGeometryContext, IBrushDrawingContext, IPixelEffectLayerDrawingContext, IColorFilterLayerDrawingContext, IOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext, IUnboundedElementKeyedRasterEffectLayerDrawingContext
{
    private static readonly DrawingStrokeStyle UnitStroke = new();
    private Cairo.Context _context;
    private readonly Cairo.Context _rootContext;
    private readonly Cairo.Path _path;
    private readonly Action _onDisposed;
    private readonly object _layoutOwner;
    private readonly long _generation;
    private readonly int _pixelWidth, _pixelHeight;
    private int _targetWidth, _targetHeight;
    private readonly double _scaleX, _scaleY;
    private readonly DrawingRasterEffectCache _effectCache;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private bool _disposed;
    private readonly DrawingStateStack _states;
    private readonly Dictionary<DrawingImage, DrawingNativeImageCache<CachedImage>.Lease> _images = new();
    private readonly DrawingNativeImageCache<CachedImage> _imageCache;
    private readonly bool _ownsImageCache;
    internal int CachedImageCount => _images.Count;
    public IDrawingContext Context { get { CheckAccess(); return this; } }

    public Gtk4DrawingSession(Cairo.Context context, RenderSurfaceInfo info, Action onDisposed)
        : this(context, info, new object(), onDisposed, new DrawingRasterEffectCache()) { }

    internal Gtk4DrawingSession(Cairo.Context context, RenderSurfaceInfo info, object layoutOwner, Action onDisposed)
        : this(context, info, layoutOwner, onDisposed, new DrawingRasterEffectCache()) { }

    internal Gtk4DrawingSession(Cairo.Context context, RenderSurfaceInfo info, object layoutOwner,
        Action onDisposed, DrawingRasterEffectCache effectCache, DrawingNativeImageCache<CachedImage>? imageCache = null)
    {
        _context = context;
        _rootContext = context;
        _layoutOwner = layoutOwner;
        _generation = info.Generation;
        _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight;
        _targetWidth = _pixelWidth; _targetHeight = _pixelHeight;
        _scaleX = info.ScaleX; _scaleY = info.ScaleY;
        _effectCache = effectCache;
        _ownsImageCache = imageCache is null;
        _imageCache = imageCache ?? new DrawingNativeImageCache<CachedImage>();
        _onDisposed = onDisposed;
        _states = new DrawingStateStack(CheckAccess);
        CheckStatus();
        _path = context.CopyPath();
        var saved = false;
        try
        {
            context.Save();
            CheckStatus();
            saved = true;
            context.NewPath();
            context.Rectangle(0, 0, info.LogicalSize.Width, info.LogicalSize.Height);
            context.Clip();
            context.Operator = Cairo.Operator.Over;
            context.LineCap = Cairo.LineCap.Butt;
            context.SetDash(Array.Empty<double>(), 0);
            CheckStatus();
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error,
                () => { if (saved) Restore(); },
                () => _path.Handle.Dispose());
            throw;
        }
    }

    /// <summary>Standard EdgeMode; the native graphics state saves and restores it.</summary>
    public void SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode mode)
    {
        if (mode is < MicroSugar.Mxui.Media.EdgeMode.Unspecified or > MicroSugar.Mxui.Media.EdgeMode.Aliased) throw new ArgumentOutOfRangeException(nameof(mode));
        _context.Antialias = mode == MicroSugar.Mxui.Media.EdgeMode.Aliased ? Cairo.Antialias.None : Cairo.Antialias.Default;
    }
    public IDrawingState Save() => _states.Save(this, static session =>
    {
        session._context.Save();
        return session._textOptions;
    }, static (session, saved) => { session._context.Restore(); session._textOptions = saved; session.CheckStatus(); });
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions;
    /// <summary>Standard TextOptions for later text layouts (Cairo font options on the Pango context); saved with the state.</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options) { CheckAccess(); options.Validate(); _textOptions = options; }
    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();_=GetCaretBounds(layout,0);Finite(bounds.X);Finite(bounds.Y);Finite(bounds.Width);Finite(bounds.Height);
        var scope=_states.Save(()=>
        {
            _context.Save();_context.Rectangle(bounds.X,bounds.Y,bounds.Width,bounds.Height);_context.Clip();_context.PushGroup();
            return ()=>
            {
                try
                {
                    using var paint=_context.PopGroup();_context.PushGroup();
                    try{DrawingTextCoverage.Draw(this,layout,origin);}
                    catch{using var discard=_context.PopGroup();throw;}
                    using var alpha=_context.PopGroup();_context.SetSource(paint);_context.Mask(alpha);CheckStatus();
                }
                finally{_context.Restore();}
            };
        });
        return new(this,scope);
    }
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return _states.Save(() =>
        {
            _context.Save();
            _context.PushGroup();
            CheckStatus();
            return () =>
            {
                try
                {
                    _context.PopGroupToSource();
                    _context.PaintWithAlpha(opacity);
                    CheckStatus();
                }
                finally { _context.Restore(); }
            };
        });
    }
    public IDrawingState PushBlur(double sigma, long budgetBytes)
        => PushBlurCore(sigma, budgetBytes, null);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
        => PushBlurCore(sigma, budgetBytes, sourceBounds);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds, EffectLayerKey key)
        => PushBlurCore(sigma, budgetBytes, sourceBounds, key);
    public IDrawingState PushBlur(double sigma, long budgetBytes, EffectLayerKey key)
        => PushBlurCore(sigma, budgetBytes, null, key);
    private IDrawingState PushBlurCore(double sigma, long budgetBytes, Rect? sourceBounds, EffectLayerKey key = default)
    {
        _ = new DrawingBlurEffect(sigma);
        return PushRasterEffect(image => _effectCache.Blur(image,
            sigma * Math.Max(_scaleX, _scaleY), budgetBytes), budgetBytes, sourceBounds, key, sigma);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, Rect sourceBounds)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, Rect sourceBounds, EffectLayerKey key)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds, key);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, EffectLayerKey key)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null, key);
    private IDrawingState PushDropShadowCore(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes, Rect? sourceBounds, EffectLayerKey key = default)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        return PushRasterEffect(image => _effectCache.DropShadow(image,
            sigma * Math.Max(_scaleX, _scaleY),
            checked((int)Math.Round(offsetX * _scaleX)),
            checked((int)Math.Round(offsetY * _scaleY)), color, budgetBytes), budgetBytes, sourceBounds, key, sigma, (offsetX, offsetY, color));
    }
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? sourceBounds, long budgetBytes)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        var matrix = new Cairo.Matrix();
        double scale;
        try
        {
            _context.GetMatrix(matrix);
            var m = MatrixValues(matrix);
            scale = DrawingPixelEffects.ScaleOf(m.M11, m.M12, m.M21, m.M22);
        }
        finally { matrix.Handle.Dispose(); }
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingPixelEffects.Apply(image, effect, scale), 0, 0),
            budgetBytes, sourceBounds, default, 0, fullLayer: true);
    }

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingColorFilterKernels.Apply(image, matrix, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, 0, fullLayer: DrawingColorFilterKernels.AffectsTransparent(matrix));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new DrawingRasterEffectResult(DrawingColorFilterKernels.Apply(image, transfer, interpolation), 0, 0),
            budgetBytes, sourceBounds, default, 0, fullLayer: DrawingColorFilterKernels.AffectsTransparent(transfer));
    }

    private IDrawingState PushRasterEffect(Func<DrawingImage, DrawingRasterEffectResult> filter,
        long budgetBytes, Rect? sourceBounds, EffectLayerKey key, double sigma,
        (double X, double Y, Color Color)? shadow = null, bool fullLayer = false)
    {
        CheckAccess();
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var parentMatrix = new Cairo.Matrix();
        (double M11, double M12, double M21, double M22, double Tx, double Ty) transform;
        DrawingEffectLayerBounds layerBounds;
        try
        {
            _context.GetMatrix(parentMatrix);
            transform = MatrixValues(parentMatrix);
            layerBounds = sourceBounds is Rect rect
                ? DrawingEffectLayerBounds.Map(rect, transform.M11, transform.M12,
                    transform.M21, transform.M22, transform.Tx, transform.Ty,
                    _targetWidth, _targetHeight)
                : new DrawingEffectLayerBounds(0, 0, _targetWidth, _targetHeight);
        }
        finally { parentMatrix.Handle.Dispose(); }
        var bytes = checked((long)layerBounds.Width * layerBounds.Height * 4);
        if (bytes * 2 > budgetBytes) throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        if (_reusedEffectDepth != 0) return Save();
        object? signature = null;
        if (key.HasElement && TryGetSingleClip(_context, out var clip))
        {
            signature = (shadow, sourceBounds, layerBounds, transform, clip, _generation, _scaleX, _scaleY,
                _targetWidth, _targetHeight, _textOptions, budgetBytes);
            if (_effectCache.KeyedLayers.TryGet(key, 0, sigma, 0, 0, default,
                layerBounds.Width, layerBounds.Height, signature, out var retained))
            {
                // Preserve balanced subtree callbacks. No readback or offscreen surface on a hit.
                var image = retained.Result;
                return _states.Save(() =>
                {
                    _context.Save();
                    _context.NewPath();
                    _context.Clip();
                    _reusedEffectDepth++;
                    return () =>
                    {
                        _reusedEffectDepth--;
                        _context.Restore();
                        _effectCache.RecordRetainedHit();
                        CompositeEffect(layerBounds, image);
                    };
                });
            }
        }
        return _states.Save(() =>
        {
            var parent = _context;
            var parentWidth = _targetWidth; var parentHeight = _targetHeight;
            var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, layerBounds.Width, layerBounds.Height);
            Cairo.Context? layer = null;
            try
            {
                if (surface.Status != Cairo.Status.Success)
                    throw new InvalidOperationException($"Cairo effect layer failed: {surface.Status}.");
                layer = new Cairo.Context(surface);
                var matrix = new Cairo.Matrix();
                try
                {
                    matrix.Init(transform.M11, transform.M12, transform.M21, transform.M22,
                        transform.Tx - layerBounds.X, transform.Ty - layerBounds.Y);
                    layer.SetMatrix(matrix);
                }
                finally { matrix.Handle.Dispose(); }
                _context = layer;
                _targetWidth = layerBounds.Width; _targetHeight = layerBounds.Height;
                CheckStatus();
            }
            catch { _context = parent; _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer?.Dispose(); surface.Dispose(); throw; }
            return () =>
            {
                _context = parent;
                _targetWidth = parentWidth; _targetHeight = parentHeight;
                layer.Dispose();
                try
                {
                    surface.Flush();
                    var captureStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    var snapshot = SnapshotEffectLayer(surface, fullLayer);
                    _effectCache.RecordCapture(checked(layerBounds.Width * layerBounds.Height),
                        checked(snapshot.Image.PixelWidth * snapshot.Image.PixelHeight),
                        System.Diagnostics.Stopwatch.GetTimestamp() - captureStart);
                    var result = filter(snapshot.Image);
                    var positioned = new DrawingRasterEffectResult(result.Image,
                        checked(result.OffsetX + snapshot.OffsetX), checked(result.OffsetY + snapshot.OffsetY));
                    if (signature != null && (long)result.Image.PixelWidth * result.Image.PixelHeight * 4 <= _effectCache.CapacityBytes)
                        _effectCache.KeyedLayers.Store(key, 0, sigma, 0, 0, default,
                            layerBounds.Width, layerBounds.Height, positioned, result.Image, signature);
                    CompositeEffect(layerBounds, positioned, fullLayer ? sourceBounds : null);
                }
                finally { surface.Dispose(); }
            };
        });
    }

    private int _reusedEffectDepth;

    private void CompositeEffect(DrawingEffectLayerBounds bounds, DrawingRasterEffectResult result, Rect? clip = null)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        _context.Save();
        try
        {
            if (clip is Rect limit)
            {
                _context.Rectangle(limit.X, limit.Y, limit.Width, limit.Height);
                _context.Clip();
            }
            _context.IdentityMatrix();
            _context.SetSourceSurface(GetImage(result.Image).Surface,
                checked(result.OffsetX + bounds.X), checked(result.OffsetY + bounds.Y));
            _context.Paint();
            CheckStatus();
        }
        finally { _context.Restore(); }
        _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - start);
    }

    private static (double M11, double M12, double M21, double M22, double Tx, double Ty)
        MatrixValues(Cairo.Matrix matrix)
    {
        double x0 = 0, y0 = 0, x1 = 1, y1 = 0, x2 = 0, y2 = 1;
        matrix.TransformPoint(ref x0, ref y0);
        matrix.TransformPoint(ref x1, ref y1);
        matrix.TransformPoint(ref x2, ref y2);
        return (x1 - x0, y1 - y0, x2 - x0, y2 - y0, x0, y0);
    }
    private static (DrawingImage Image, int OffsetX, int OffsetY) SnapshotEffectLayer(Cairo.ImageSurface surface, bool fullLayer)
    {
        var width = surface.Width;
        var height = surface.Height;
        var stride = surface.Stride;
        var data = surface.GetData();
        var left = width; var top = height; var right = 0; var bottom = 0;
        for (var y = 0; !fullLayer && y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (data[y * stride + x * 4 + 3] == 0) continue;
            left = Math.Min(left, x); top = Math.Min(top, y);
            right = Math.Max(right, x + 1); bottom = Math.Max(bottom, y + 1);
        }
        if (fullLayer) { left = top = 0; right = width; bottom = height; }
        if (right == 0) return (DrawingImage.FromOwnedRgba32(1, 1, new byte[4]), 0, 0);
        var cropWidth = right - left; var cropHeight = bottom - top;
        var rgba = new byte[checked(cropWidth * cropHeight * 4)];
        for (var y = 0; y < cropHeight; y++)
        for (var x = 0; x < cropWidth; x++)
        {
            var source = (y + top) * stride + (x + left) * 4;
            var target = (y * cropWidth + x) * 4;
            var alpha = data[source + 3];
            rgba[target + 3] = alpha;
            if (alpha == 0) continue;
            rgba[target] = (byte)Math.Min(255, (data[source + 2] * 255 + alpha / 2) / alpha);
            rgba[target + 1] = (byte)Math.Min(255, (data[source + 1] * 255 + alpha / 2) / alpha);
            rgba[target + 2] = (byte)Math.Min(255, (data[source] * 255 + alpha / 2) / alpha);
        }
        return (DrawingImage.FromOwnedRgba32(cropWidth, cropHeight, rgba), left, top);
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, t) =>
    {
        // Layout offsets dominate scrolling. Cairo applies a translation directly without a matrix wrapper.
        if (t.M11 == 1 && t.M22 == 1 && t.M12 == 0 && t.M21 == 0)
        {
            session._context.Translate(t.OffsetX, t.OffsetY);
            return;
        }
        var matrix = new Cairo.Matrix();
        try { matrix.Init(t.M11, t.M12, t.M21, t.M22, t.OffsetX, t.OffsetY); session._context.Transform(matrix); }
        finally { matrix.Handle.Dispose(); }
        session.CheckStatus();
    });
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        AppendPath(path);
        _context.FillRule = fillRule == DrawingFillRule.EvenOdd ? Cairo.FillRule.EvenOdd : Cairo.FillRule.Winding;
        _context.Clip();
        CheckStatus();
    }
    public void ClipRectangle(Rect bounds)
    {
        CheckAccess(); Validate(bounds);
        _context.NewPath();
        _context.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _context.Clip();
        CheckStatus();
    }

    void IDrawingContext.FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule)
    {
        CheckAccess();
        FillPath(DrawingPath.FromPath(path), color, fillRule);
    }
    void IDrawingContext.StrokePath(IDrawingPath path, Color color, double width)
    {
        CheckAccess();
        StrokePath(DrawingPath.FromPath(path), color, width);
    }

    public void FillPath(DrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        AppendPath(path);
        _context.FillRule = fillRule == DrawingFillRule.EvenOdd ? Cairo.FillRule.EvenOdd : Cairo.FillRule.Winding;
        Fill(color);
    }
    public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        DrawingPathValidation.Fill(path, fillRule);
        Validate(brushBounds, nameof(brushBounds));
        if (brushBounds.IsEmpty) return;
        AppendPath(path);
        _context.FillRule = fillRule == DrawingFillRule.EvenOdd ? Cairo.FillRule.EvenOdd : Cairo.FillRule.Winding;
        Fill(brushBounds, brush);
    }
    public void StrokePath(DrawingPath path, Color color, double width = 1)
    {
        CheckAccess();
        StrokePath(path, color, width == 1 ? UnitStroke : new DrawingStrokeStyle(width));
    }
    public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style)
    {
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            FillPath(path.StrokeToFillPath(style), color);
            return;
        }
        AppendPath(path);
        _context.LineWidth = style.Width;
        _context.SetDash(style.DashPattern.Count == 0 ? Array.Empty<double>() : style.CopyDashPattern(), style.DashOffset);
        _context.LineCap = style.Cap == DrawingLineCap.Round ? Cairo.LineCap.Round : style.Cap == DrawingLineCap.Square ? Cairo.LineCap.Square : Cairo.LineCap.Butt;
        _context.LineJoin = style.Join == DrawingLineJoin.Bevel ? Cairo.LineJoin.Bevel : Cairo.LineJoin.Round;
        SetColor(color); _context.Stroke(); CheckStatus();
    }
    private void AppendPath(DrawingPath path)
    {
        using var timing = RenderPerformanceDiagnostics.Begin("Gtk4.Software.PathReplay", nameof(Gtk4DrawingSession));
        _context.NewPath();
        var commands = path.Commands;
        for (var index = 0; index < commands.Count; index++)
        {
            var c = commands[index];
            switch (c.Kind)
            {
                case DrawingPathCommandKind.MoveTo: _context.MoveTo(c.P1.X, c.P1.Y); break;
                case DrawingPathCommandKind.LineTo: _context.LineTo(c.P1.X, c.P1.Y); break;
                case DrawingPathCommandKind.CubicTo: _context.CurveTo(c.P1.X, c.P1.Y, c.P2.X, c.P2.Y, c.P3.X, c.P3.Y); break;
                case DrawingPathCommandKind.Close: _context.ClosePath(); break;
            }
        }
    }

    public void FillRectangle(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        _context.NewPath();
        _context.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        Fill(color);
    }
    public void FillRectangle(Rect bounds, Brush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        _context.NewPath();
        _context.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        Fill(bounds, brush);
    }

    public void FillEllipse(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        _context.NewPath();
        _context.Save();
        try
        {
            _context.Translate(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
            _context.Scale(bounds.Width / 2, bounds.Height / 2);
            _context.Arc(0, 0, 1, 0, Math.PI * 2);
            _context.ClosePath();
        }
        finally { _context.Restore(); }
        Fill(color);
    }

    public void DrawLine(Point start, Point end, Color color, double width = 1)
    {
        CheckAccess();
        Finite(start.X); Finite(start.Y); Finite(end.X); Finite(end.Y); Finite(width);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        _context.NewPath();
        _context.MoveTo(start.X, start.Y);
        _context.LineTo(end.X, end.Y);
        _context.LineWidth = width;
        _context.SetDash(Array.Empty<double>(), 0);
        _context.LineCap = Cairo.LineCap.Butt;
        SetColor(color);
        _context.Stroke();
        CheckStatus();
    }

    internal void DrawRasterFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        CheckAccess();
        GtkCairoRasterFrame.Paint(_context, info, pixels, rowBytes);
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        var filter = ImageFilter(sampling);
        image.ValidateSourceRectangle(source);
        Validate(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;
        var scaleX = ImageScale(destination.Width, source.Width);
        var scaleY = ImageScale(destination.Height, source.Height);
        ValidateImageOffset(destination.X, source.X, scaleX);
        ValidateImageOffset(destination.Y, source.Y, scaleY);

        var native = GetImage(image);
        _context.Save();
        try
        {
            _context.NewPath();
            _context.Rectangle(destination.X, destination.Y, destination.Width, destination.Height);
            _context.Clip();
            _context.Translate(destination.X, destination.Y);
            _context.Scale(scaleX, scaleY);
            _context.Translate(-source.X, -source.Y);
            using var pattern = new Cairo.SurfacePattern(native.Surface)
                { Filter = filter, Extend = Cairo.Extend.Pad };
            _context.SetSource(pattern);
            _context.Paint();
        }
        finally { _context.Restore(); }
        CheckStatus();
    }

    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds));

        _context.Save();
        try
        {
            ClipImageBrushBounds(bounds);
            DrawImageBrushTiles(brush, tiles);
        }
        finally { _context.Restore(); }
        CheckStatus();
    }

    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(brushBounds, nameof(brushBounds));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, brushBounds, nameof(brushBounds));

        _context.Save();
        try
        {
            AppendPath(path);
            _context.FillRule = fillRule == DrawingFillRule.EvenOdd ? Cairo.FillRule.EvenOdd : Cairo.FillRule.Winding;
            _context.Clip();
            ClipImageBrushBounds(brushBounds);
            DrawImageBrushTiles(brush, tiles);
        }
        finally { _context.Restore(); }
        CheckStatus();
    }

    private void ClipImageBrushBounds(Rect bounds)
    {
        _context.NewPath();
        _context.Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        _context.Clip();
    }

    private static IEnumerable<DrawingImageBrushTile> ValidateImageBrushTiles(
        DrawingImageBrush brush, Rect bounds, string boundsParameterName)
    {
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
        foreach (var tile in tiles)
        {
            Validate(tile.Destination, boundsParameterName);
            var scaleX = ImageScale(
                tile.Destination.Width, tile.Source.Width, boundsParameterName);
            var scaleY = ImageScale(
                tile.Destination.Height, tile.Source.Height, boundsParameterName);
            ValidateImageOffset(
                tile.Destination.X, tile.Source.X, scaleX, boundsParameterName);
            ValidateImageOffset(
                tile.Destination.Y, tile.Source.Y, scaleY, boundsParameterName);
        }
        return tiles;
    }

    private void DrawImageBrushTiles(
        DrawingImageBrush brush, IEnumerable<DrawingImageBrushTile> tiles)
    {
        var native = GetImage(brush.Image);
        foreach (var tile in tiles)
        {
            _context.Save();
            try
            {
                // Internal tile edges must partition coverage exactly; the outer shape/path clip
                // was established before this and retains its requested antialiasing.
                _context.Antialias = Cairo.Antialias.None;
                _context.NewPath();
                _context.Rectangle(tile.Destination.X, tile.Destination.Y,
                    tile.Destination.Width, tile.Destination.Height);
                _context.Clip();
                _context.Translate(
                    tile.Destination.X + (tile.FlipX ? tile.Destination.Width : 0),
                    tile.Destination.Y + (tile.FlipY ? tile.Destination.Height : 0));
                _context.Scale(
                    (tile.FlipX ? -1d : 1d) * tile.Destination.Width / tile.Source.Width,
                    (tile.FlipY ? -1d : 1d) * tile.Destination.Height / tile.Source.Height);
                _context.Translate(-tile.Source.X, -tile.Source.Y);
                using var pattern = new Cairo.SurfacePattern(native.Surface)
                    { Filter = ImageFilter(brush.Sampling), Extend = Cairo.Extend.Pad };
                _context.SetSource(pattern);
                _context.Paint();
            }
            finally { _context.Restore(); }
        }
    }

    private static Cairo.Filter ImageFilter(ImageSampling sampling)
        => sampling switch
        {
            ImageSampling.Linear => Cairo.Filter.Bilinear,
            ImageSampling.Nearest => Cairo.Filter.Nearest,
            ImageSampling.HighQuality => Cairo.Filter.Best,
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };
    private static double ImageScale(
        double destinationLength,
        double sourceLength,
        string parameterName = "destination")
    {
        var scale = destinationLength / sourceLength;
        if (!IsFinite(scale))
            throw new ArgumentOutOfRangeException(parameterName,
                "The source-to-destination image transform is outside the supported numeric range.");
        return scale;
    }
    private static void ValidateImageOffset(
        double destinationStart,
        double sourceStart,
        double scale,
        string parameterName = "destination")
    {
        if (!IsFinite(destinationStart - sourceStart * scale))
            throw new ArgumentOutOfRangeException(parameterName,
                "The source-to-destination image transform is outside the supported numeric range.");
    }

    public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        Finite(origin.X); Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();
        PangoCairo.Module.Initialize();
        using var layout = PangoCairo.Functions.CreateLayout(_context);
        using var font = Pango.FontDescription.New();
        font.SetFamily(GtkFonts.FamilyList(style) ?? "Sans");
        font.SetWeight((Pango.Weight)style.Weight.ToOpenTypeWeight());
        font.SetStyle(style.Style == FontStyle.Italic ? Pango.Style.Italic : Pango.Style.Normal);
        font.SetAbsoluteSize(style.FontSize * Pango.Constants.SCALE);
        layout.SetFontDescription(font);
        layout.SetText(text, -1);
        _context.Save();
        try
        {
            _context.MoveTo(origin.X, origin.Y);
            SetColor(color);
            PangoCairo.Functions.UpdateLayout(_context, layout);
            PangoCairo.Functions.ShowLayout(_context, layout);
        }
        finally { _context.Restore(); }
        CheckStatus();
    }

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        if (request is null) throw new ArgumentNullException(nameof(request));
        return Gtk4TextLayout.Create(_context, request, _layoutOwner, _generation);
    }

    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, textPosition);
        CheckAccess();
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }

    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_layoutOwner, _generation, point);
    }

    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_layoutOwner, _generation, point);
    }

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_layoutOwner, _generation, start, length);
    }

    public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess(); Finite(origin.X); Finite(origin.Y); DrawingTextStroke.Padding(style);
        if (layout is not Gtk4TextLayout native) throw new ArgumentException("The layout belongs to another text backend.", nameof(layout));
        native.Draw(_context, _layoutOwner, _generation, origin, color, style, _textOptions);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, Color color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        Finite(origin.X); Finite(origin.Y);
        if (layout is not Gtk4TextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        native.Draw(_context, _layoutOwner, _generation, origin, color, null, _textOptions);
        CheckStatus();
    }

    private CachedImage GetImage(DrawingImage image)
    {
        if (_images.TryGetValue(image, out var existing)) return existing.Value;
        var lease = _imageCache.Acquire(image, source => new CachedImage(source));
        try { _images.Add(image, lease); return lease.Value; }
        catch { lease.Dispose(); throw; }
    }

    internal sealed class CachedImage : IDisposable
    {
        public Cairo.ImageSurface Surface { get; }

        public CachedImage(DrawingImage image)
        {
            Surface = new Cairo.ImageSurface(Cairo.Format.Argb32, image.PixelWidth, image.PixelHeight);
            try
            {
                EnsureSurfaceSuccess(Surface);
                var rgba = image.PixelsForReadOnlyUse;
                var data = Surface.GetData();
                for (var i = 0; i < data.Length; i += 4)
                {
                    var alpha = rgba[i + 3];
                    data[i] = Premultiply(rgba[i + 2], alpha);
                    data[i + 1] = Premultiply(rgba[i + 1], alpha);
                    data[i + 2] = Premultiply(rgba[i], alpha);
                    data[i + 3] = alpha;
                }
                Surface.MarkDirty();
                EnsureSurfaceSuccess(Surface);
            }
            catch { Surface.Dispose(); throw; }
        }

        public void Dispose() => Surface.Dispose();

        private static byte Premultiply(byte component, byte alpha)
            => (byte)((component * alpha + 127) / 255);

        private static void EnsureSurfaceSuccess(Cairo.ImageSurface surface)
        {
            if (surface.Status != Cairo.Status.Success)
                throw new InvalidOperationException($"Cairo image creation failed: {surface.Status}.");
        }
    }

    private void SetColor(Color c) => _context.SetSourceRgba(c.R / 255d, c.G / 255d, c.B / 255d, c.A / 255d);
    private void Fill(Color color) { SetColor(color); _context.Fill(); CheckStatus(); }
    private void Fill(Rect bounds, Brush brush)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is SolidColorBrush solid)
        {
            Fill(solid.Color);
            return;
        }

        Cairo.Pattern pattern;
        IReadOnlyList<GradientStop> stops;
        if (brush is LinearGradientBrush linear)
        {
            var axis = LinearGradientAxis.Resolve(bounds, linear);
            var gradient = new Cairo.LinearGradient(axis.Start.X, axis.Start.Y, axis.End.X, axis.End.Y);
            foreach (var stop in linear.GradientStops)
            {
                var color = stop.Color;
                gradient.AddColorStopRgba(stop.Offset, color.R / 255d, color.G / 255d, color.B / 255d, color.A / 255d);
            }
            pattern = gradient;
            stops = linear.GradientStops;
        }
        else if (brush is RadialGradientBrush radial)
        {
            pattern = CreateRadialPattern(bounds, radial);
            stops = radial.GradientStops;
        }
        else throw new NotSupportedException($"GTK4 immediate drawing does not support {brush.GetType().Name}.");

        using (pattern)
        {
            if (brush is RadialGradientBrush)
                foreach (var stop in stops)
                {
                    var color = stop.Color;
                    ((Cairo.RadialGradient)pattern).AddColorStopRgba(stop.Offset, color.R / 255d, color.G / 255d, color.B / 255d, color.A / 255d);
                }
            _context.Save();
            try { _context.SetSource(pattern); _context.Fill(); }
            finally { _context.Restore(); }
        }
        CheckStatus();
    }
    private static Cairo.RadialGradient CreateRadialPattern(Rect bounds, RadialGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, bounds.Size);
        var projection = RadialGradientSampler.Validate(gradient, new Size(bounds.Width, bounds.Height));
        if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));
        var centerX = bounds.X + projection.CenterPx.X;
        var centerY = bounds.Y + projection.CenterPx.Y;
        var radius = Math.Max(projection.RadiusXPx, projection.RadiusYPx);
        var sx = radius / projection.RadiusXPx; var sy = radius / projection.RadiusYPx;
        var tx = -centerX * sx; var ty = -centerY * sy;
        var fx = (projection.OriginPx.X - projection.CenterPx.X) * sx;
        var fy = (projection.OriginPx.Y - projection.CenterPx.Y) * sy;
        if (!IsFinite(sx) || !IsFinite(sy) || !IsFinite(tx) || !IsFinite(ty) || !IsFinite(fx) || !IsFinite(fy))
            throw new ArgumentOutOfRangeException(nameof(gradient), "Radial gradient exceeds Cairo's coordinate range.");
        var pattern = new Cairo.RadialGradient(fx, fy, 0, 0, 0, radius) { Extend = Cairo.Extend.Pad };
        try
        {
            var matrix = new Cairo.Matrix();
            try { matrix.Init(sx, 0, 0, sy, tx, ty); pattern.SetMatrix(matrix); }
            finally { matrix.Handle.Dispose(); }
        }
        catch { pattern.Dispose(); throw; }
        return pattern;
    }
    private void CheckStatus()
    {
        if (_context.Status != Cairo.Status.Success)
            throw new InvalidOperationException($"Cairo drawing failed: {_context.Status}.");
    }
    private static void Validate(Rect bounds, string parameterName = "bounds")
    {
        if (!IsFinite(bounds.X) || !IsFinite(bounds.Y) ||
            !IsFinite(bounds.Width) || !IsFinite(bounds.Height) ||
            !IsFinite(bounds.Right) || !IsFinite(bounds.Bottom) ||
            bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(parameterName);
    }
    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static void Finite(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
    private void CheckAccess()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(Gtk4DrawingSession));
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Drawing must run on the GTK4 UI thread.");
    }
    private void Restore()
    {
        _context = _rootContext;
        _rootContext.Restore();
        _rootContext.NewPath();
        _rootContext.AppendPath(_path);
    }
    public void Dispose()
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        DrawingSessionCleanup.Run(
            () => _states.Close(),
            () => DrawingSessionCleanup.DisposeAll(_images.Values),
            () => _images.Clear(),
            () => { if (_ownsImageCache) _imageCache.Dispose(); },
            Restore,
            CheckStatus,
            () => _path.Handle.Dispose(),
            _onDisposed);
    }
}
