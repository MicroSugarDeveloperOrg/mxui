using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using System.Numerics;
using System.Diagnostics;
using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

using MicroSugar.Mxui.Rendering;
using DrawingBrush = MicroSugar.Mxui.Media.Brush;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Rendering.Direct2D;

/// <summary>Native Direct2D session for drawing and whole-subtree effects.</summary>
internal sealed unsafe partial class Direct2DDrawingSession : IDrawingSession, IDrawingContext, IFontCoverage,
    ITextDrawingContext, ITextStrokeDrawingContext, IMultilineTextGeometryContext, IOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext,
    IBrushDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext,
    IStyledStrokeDrawingContext, IPathClipDrawingContext, IGpuSurfaceDrawingContext,
    IRoundedRectangleDrawingContext, IExternalImageDrawingContext, IDrawingRasterScaleContext, ITextMaskDrawingContext, Composition.IAdvancedColorDrawingContext
{
    public Composition.GpuColorSpace WorkingColorSpace => _device.ExtendedColor ? Composition.GpuColorSpace.ExtendedLinearSrgb : Composition.GpuColorSpace.Srgb;
    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int codePoint, out ushort index)
    {
        CheckAccess();
        return FontCoverageSearch.GetGlyph(face, codePoint, out index, global::MicroSugar.Mxui.Rendering.Direct3D11.DirectWriteCoverage.Probe);
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor request, int codePoint, out FontMatch? match,
        System.Globalization.CultureInfo? culture)
    {
        CheckAccess();
        return FontCoverageSearch.Match(request, codePoint, out match, culture, global::MicroSugar.Mxui.Rendering.Direct3D11.DirectWriteCoverage.Probe);
    }

    public Point RasterScale { get { var m = _current.Drawing.Transform; return new(Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12), Math.Sqrt(m.M21 * m.M21 + m.M22 * m.M22)); } }
    private sealed class Frame(D2DDrawing drawing, int width, int height, D2DBitmap? target = null)
    {
        public D2DDrawing Drawing { get; } = drawing;
        /// <summary>The bitmap this frame draws into, when it is one (readable backdrop for blend layers); null for command lists.</summary>
        public D2DBitmap? Target { get; } = target;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public Stack<IDisposable> Clips { get; } = new();
        public bool Closed { get; set; }
    }

    private readonly D2DDevice _device;
    public bool DrawExternalImage(IExternalDrawingImage image, Rect source, Rect destination)
    {
        CheckAccess();Validate(source);Validate(destination);
        if(image is null)throw new ArgumentNullException(nameof(image));
        if(source.X<0||source.Y<0||source.Right>image.PixelWidth||source.Bottom>image.PixelHeight)throw new ArgumentOutOfRangeException(nameof(source));
        if(source.IsEmpty||destination.IsEmpty)return true;
        var producer = image.GetFeature<IExternalImageSurfaceSource<Direct2DImageSurface>>()
            ?? throw new NotSupportedException("The external image cannot populate a native Direct2D surface.");
        // External image adapters opt into native Direct2D explicitly; no WinRT dependency.
        var profile = image.GetFeature<Composition.IExternalImageColorSource>();
        var space = profile?.ColorSpace ?? Composition.GpuColorSpace.Srgb;
        var format = profile?.PixelFormat ?? Composition.GpuPixelFormat.Bgra8;
        if ((space == Composition.GpuColorSpace.Hdr10Pq || format is Composition.GpuPixelFormat.Rgb10A2 or Composition.GpuPixelFormat.Rgba16Float) && !_device.ExtendedColor)
            throw new NotSupportedException("High-precision media requires an explicitly selected high-precision target; no 8-bit conversion is implicit.");
        var native = producer.GetSurface(_device, () => new Direct2DImageSurface(_device.CreateBitmap(image.PixelWidth, image.PixelHeight, format: format, colorSpace: space)));
        if (native.PixelFormat != format || native.ColorSpace != space) throw new NotSupportedException("The external producer returned a surface from a different color/precision profile.");
        _current.Drawing.DrawImage(native.Bitmap, destination, source); return true;
    }
    private readonly D2DBitmap _target;
    private readonly bool _ownsTarget;
    private readonly Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceDescriptor, bool>? _canImport;
    private readonly Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceReadFrame, D2DBitmap>? _import;
    private readonly Frame _root;
    private Frame _current;
    private readonly object _layoutOwner;
    private readonly long _generation;
    private readonly TextLayoutScope _textScope;
    private readonly bool _ownsTextScope;
    private readonly int _pixelWidth, _pixelHeight;
    private readonly double _scaleX, _scaleY;
    private readonly RasterPipelineMetrics? _metrics;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private readonly DrawingStateStack _states;
    private readonly List<IDisposable> _resources = new();
    private readonly List<Frame> _frames = new();
    private readonly Dictionary<DrawingImage, DrawingNativeImageCache<D2DBitmap>.Lease> _images = new();
    private readonly DrawingNativeImageCache<D2DBitmap> _imageCache;
    private readonly bool _ownsImageCache;
    private readonly Direct2DPathCache? _paths;
    private readonly DirectWriteTextLayout.FormatPool _textFormats;
    private int _depth;
    private bool _closed, _disposed;

    public IDrawingContext Context { get { CheckAccess(); return this; } }

    public Direct2DDrawingSession(D2DDevice device, RenderSurfaceInfo info, object layoutOwner,
        RasterPipelineMetrics? metrics = null, DrawingNativeImageCache<D2DBitmap>? imageCache = null,
        D2DBitmap? target = null, Rect? damage = null,
        Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceDescriptor, bool>? canImport = null,
        Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceReadFrame, D2DBitmap>? import = null,
        Direct2DPathCache? paths = null, TextLayoutScope? textScope = null)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _textFormats = new(device);
        _layoutOwner = layoutOwner ?? throw new ArgumentNullException(nameof(layoutOwner));
        _canImport = canImport; _import = import;
        _paths = paths;
        _metrics = metrics;
        _ownsImageCache = imageCache is null;
        _imageCache = imageCache ?? new DrawingNativeImageCache<D2DBitmap>();
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0 ||
            info.ScaleX <= 0 || info.ScaleY <= 0 ||
            !double.IsFinite(info.ScaleX) || !double.IsFinite(info.ScaleY))
            throw new ArgumentOutOfRangeException(nameof(info));
        _generation = info.Generation;
        _ownsTextScope = textScope is null;
        _textScope = textScope ?? new TextLayoutScope(info);
        _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight;
        _scaleX = info.ScaleX; _scaleY = info.ScaleY;
        _ownsTarget = target is null;
        _target = target ?? device.CreateBitmap(_pixelWidth, _pixelHeight);
        D2DDrawing? drawing = null;
        try
        {
            drawing = _target.CreateDrawingSession();
            _root = _current = new Frame(drawing, _pixelWidth, _pixelHeight, _target);
            if (damage is null) drawing.Clear(new DrawingColor(0, 0, 0, 0));
            drawing.Transform = Matrix3x2.CreateScale(Float(_scaleX), Float(_scaleY));
            _root.Clips.Push(drawing.CreateLayer(1f,
                new Rect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height)));
            if (damage is { } dirty)
            {
                Validate(dirty);
                _root.Clips.Push(drawing.CreateLayer(1f, dirty));
                drawing.CopyBlend = true;
                drawing.FillRectangle(dirty, new DrawingColor(0, 0, 0, 0));
                drawing.CopyBlend = false;
            }
            _states = new DrawingStateStack(CheckAccess);
        }
        catch { drawing?.Dispose(); if (_ownsTarget) _target.Dispose(); throw; }
    }

    private IDrawingState PushState(Func<Action> save)
    {
        var state = _states.Save(() =>
        {
            var restore = save();
            return () => { try { restore(); } finally { _depth--; } };
        });
        _depth++;
        return state;
    }

    /// <summary>Standard EdgeMode; saved with the drawing state and carried into layers.</summary>
    public void SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode mode)
    {
        if (mode is < MicroSugar.Mxui.Media.EdgeMode.Unspecified or > MicroSugar.Mxui.Media.EdgeMode.Aliased) throw new ArgumentOutOfRangeException(nameof(mode));
        SetAliased(_current.Drawing, mode == MicroSugar.Mxui.Media.EdgeMode.Aliased);
    }
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions;
    /// <summary>Standard TextOptions: the rendering mode becomes the text antialias mode of later text draws (hinting and
    /// baseline alignment keep the DirectWrite defaults).</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options) { options.Validate(); _textOptions = options; }
    private D2D1_TEXT_ANTIALIAS_MODE? ApplyTextOptions(D2DDrawing drawing)
    {
        if (_textOptions.Rendering == MicroSugar.Mxui.Media.TextRenderingMode.Unspecified) return null;
        var previous = drawing.TextAntialias;
        drawing.TextAntialias = _textOptions.Rendering switch
        {
            MicroSugar.Mxui.Media.TextRenderingMode.Alias => D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_ALIASED,
            MicroSugar.Mxui.Media.TextRenderingMode.SubpixelAntialias => D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_CLEARTYPE,
            _ => D2D1_TEXT_ANTIALIAS_MODE.D2D1_TEXT_ANTIALIAS_MODE_GRAYSCALE
        };
        return previous;
    }
    private static void RestoreTextOptions(D2DDrawing drawing, D2D1_TEXT_ANTIALIAS_MODE? previous) { if (previous is { } mode) drawing.TextAntialias = mode; }
    private static bool Aliased(D2DDrawing drawing) => drawing.Aliased;
    private static void SetAliased(D2DDrawing drawing, bool aliased) => drawing.Aliased = aliased;
    public IDrawingState Save()
    {
        var state = _states.Save(this, static session =>
        {
            var frame = session._current;
            return (Frame: frame, Transform: frame.Drawing.Transform, ClipCount: frame.Clips.Count, Aliased: Aliased(frame.Drawing), Text: session._textOptions);
        }, static (session, saved) =>
        {
            try
            {
                while (saved.Frame.Clips.Count > saved.ClipCount) saved.Frame.Clips.Pop().Dispose();
                saved.Frame.Drawing.Transform = saved.Transform; SetAliased(saved.Frame.Drawing, saved.Aliased); session._textOptions = saved.Text;
            }
            finally { session._depth--; }
        });
        _depth++;
        return state;
    }

    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return PushState(() =>
        {
            var frame = _current;
            var clipCount = frame.Clips.Count;
            var layer = frame.Drawing.CreateLayer(Float(opacity));
            return () =>
            {
                // Clips opened inside this opacity scope sit above its native
                // layer, even when they do not introduce a managed Save scope.
                try { while (frame.Clips.Count > clipCount) frame.Clips.Pop().Dispose(); }
                finally { layer.Dispose(); }
            };
        });
    }

    public IDrawingState PushBlur(double sigma, long budgetBytes)
        => PushBlurCore(sigma, budgetBytes, null);

    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds)
        => PushBlurCore(sigma, budgetBytes, sourceBounds);

    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();Validate(bounds);Validate(origin);_=GetCaretBounds(layout,0);
        var parent=_current;var m=parent.Drawing.Transform;
        var area=DrawingEffectLayerBounds.Map(bounds,m.M11,m.M12,m.M21,m.M22,m.M31,m.M32,parent.Width,parent.Height);
        if((long)area.Width*area.Height>4*1024*1024)throw new InvalidOperationException("Text paint mask exceeds its 4-megapixel budget.");
        if(area.Width<=0||area.Height<=0){var empty=Save();ClipRectangle(new Rect(0,0,0,0));return new(this,empty);}
        var alpha=_device.CreateBitmap(area.Width,area.Height);
        try
        {
            {
                var drawing=alpha.CreateDrawingSession();
                drawing.Clear(new DrawingColor(0,0,0,0));drawing.Transform=m*Matrix3x2.CreateTranslation(-area.X,-area.Y);
                var frame=new Frame(drawing,area.Width,area.Height);_current=frame;
                try{DrawingTextCoverage.Draw(this,layout,origin);}
                finally{_current=parent;CloseFrame(frame);}
            }
            var scope=PushEffect(64L*1024*1024,source=>Mask(source, alpha),sourceBounds:bounds);
            _resources.Add(alpha);return new(this,scope);
        }
        catch{alpha.Dispose();throw;}
    }

    private IDrawingState PushBlurCore(double sigma, long budgetBytes, Rect? sourceBounds)
    {
        _ = new DrawingBlurEffect(sigma);
        // Effect parameters are in element space and follow the current transform.
        var (sigmaX, sigmaY) = EffectSigma(sigma);
        return PushEffect(budgetBytes, source => sigma == 0 ? source : Blur(source, sigmaX, sigmaY),
            sourceBounds: sourceBounds, paddingSigmaPixels: Math.Max(sigmaX, sigmaY));
    }

    private (double X, double Y) EffectSigma(double sigma)
    {
        var m = _current.Drawing.Transform;
        return DrawingRasterEffectSpace.Sigma(sigma, m.M11, m.M12, m.M21, m.M22);
    }

    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, null);

    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect sourceBounds)
        => PushDropShadowCore(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);

    private IDrawingState PushDropShadowCore(double sigma, double offsetX, double offsetY,
        DrawingColor color, long budgetBytes, Rect? sourceBounds)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        var (sigmaX, sigmaY) = EffectSigma(sigma);
        var m = _current.Drawing.Transform;
        var (x, y) = DrawingRasterEffectSpace.Offset(offsetX, offsetY, m.M11, m.M12, m.M21, m.M22);
        return PushEffect(budgetBytes, source => Shadow(source, sigmaX, sigmaY, color), Float(x), Float(y),
            includeSource: true, sourceBounds: sourceBounds, paddingSigmaPixels: Math.Max(sigmaX, sigmaY));
    }
    private D2DImage Blur(D2DImage source, double sigmaX, double sigmaY)
    {
        if (sigmaX == sigmaY) return Gaussian(source, Float(sigmaX));
        // The built-in Gaussian blur is isotropic; an axis-aligned anisotropic blur is two
        // directional passes (0° and 90°), each with its own deviation.
        var horizontal = Directional(source, Float(sigmaX), 0f);
        _resources.Add(horizontal);
        return Directional(horizontal, Float(sigmaY), 90f);
    }
    private D2DImage Gaussian(D2DImage source, float sigma)
    {
        var effect = _device.Effect(new("1feb6d69-2fe6-4ac9-8c58-1d7f93e7a6a5"), source);
        try { effect.Set(0, sigma); return effect; }
        catch { effect.Dispose();throw; }
    }
    private D2DImage Directional(D2DImage source, float sigma, float angleDegrees)
    {
        var effect = _device.Effect(new("174319a6-58e9-49b2-bb63-caf2c811a3db"), source);
        try { effect.Set(0, sigma); effect.Set(1, angleDegrees); return effect; }
        catch { effect.Dispose();throw; }
    }
    private D2DImage Shadow(D2DImage source, double sigmaX, double sigmaY, DrawingColor color)
    {
        if (sigmaX == sigmaY) return Shadow(source, Float(sigmaX), color);
        // Colorize the alpha with no blur, then blur each axis separately.
        var hard = Shadow(source, 0f, color);
        _resources.Add(hard);
        return Blur(hard, sigmaX, sigmaY);
    }
    private D2DImage Shadow(D2DImage source, float sigma, DrawingColor color)
    {
        var effect = _device.Effect(new("c67ea361-1863-4e69-89db-695d3e9a5b6b"), source);
        try { effect.Set(0, sigma); effect.Set(1, _device.RenderColor(color)); return effect; }
        catch { effect.Dispose();throw; }
    }
    private D2DImage Mask(D2DImage source, D2DImage mask)
    {
        var effect = _device.Effect(new("c80ecff0-3fd5-4f05-8328-c5d1724b4f0a"), source);
        try { effect.Input(1, mask); return effect; }
        catch { effect.Dispose();throw; }
    }

    private IDrawingState PushEffect(long budgetBytes, Func<D2DImage, D2DImage> effect,
        float offsetX = 0, float offsetY = 0, bool includeSource = false,
        Rect? sourceBounds = null, double paddingSigmaPixels = 0, D2D1_COMPOSITE_MODE composite = D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER, bool bitmap = false)
    {
        var setupStart = Stopwatch.GetTimestamp();
        CheckAccess();
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        DrawingEffectLayerBounds? capture = null;
        var parentFrame = _current;
        var pixelBytes = _device.ExtendedColor ? 8 : 4;
        long required = checked((long)parentFrame.Width * parentFrame.Height * pixelBytes * 2);
        if (sourceBounds is { } ink)
        {
            var m = parentFrame.Drawing.Transform;
            capture = DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32,
                parentFrame.Width, parentFrame.Height);
            var b = capture.Value;
            var padding = checked((long)Math.Ceiling(3 * paddingSigmaPixels));
            var outputWidth = checked(b.Width + 2 * padding + (long)Math.Ceiling(Math.Abs(offsetX)));
            var outputHeight = checked(b.Height + 2 * padding + (long)Math.Ceiling(Math.Abs(offsetY)));
            required = checked((long)b.Width * b.Height * pixelBytes + outputWidth * outputHeight * pixelBytes * 2);
        }
        else if (bitmap || parentFrame.Target is null && composite is D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_IN
            or D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_DESTINATION_OUT)
        {
            // Materialize the source before recording the composite into another command list.
            // Replaying nested vector command lists with these mask modes can lose the device.
            capture = new DrawingEffectLayerBounds(0, 0, parentFrame.Width, parentFrame.Height);
        }
        if (required > budgetBytes)
            throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        var state = PushState(() =>
        {
            var parent = _current;
            D2DImage commands;
            IDisposable owned;
            var originX = capture?.X ?? 0; var originY = capture?.Y ?? 0;
            D2DBitmap? boundedTarget = null;
            D2DCommandList? commandList = null;
            if (capture is { } b)
            {
                boundedTarget = _device.CreateBitmap(Math.Max(1,b.Width), Math.Max(1,b.Height));
                commands = boundedTarget; owned = boundedTarget;
            }
            else { commandList = new D2DCommandList(_device); commands = commandList; owned = commandList; }
            D2DDrawing? drawing = null;
            try
            {
                drawing = boundedTarget?.CreateDrawingSession() ?? commandList!.CreateDrawingSession();
                if (boundedTarget is not null) drawing.Clear(new DrawingColor(0, 0, 0, 0));
                drawing.Transform = parent.Drawing.Transform * Matrix3x2.CreateTranslation(-originX, -originY);
                _current = new Frame(drawing, capture?.Width ?? parent.Width, capture?.Height ?? parent.Height, boundedTarget); SetAliased(drawing, Aliased(parent.Drawing));
                _frames.Add(_current);
                _resources.Add(owned);
            }
            catch { drawing?.Dispose(); owned.Dispose(); throw; }
            return () =>
            {
                var restoreStart = Stopwatch.GetTimestamp();
                try
                {
                    var child = _current;
                    _current = parent;
                    CloseFrame(child);
                    var image = effect(commands);
                    if (!ReferenceEquals(image, commands) && image is IDisposable disposable)
                        _resources.Add(disposable);
                    var oldTransform = parent.Drawing.Transform;
                    try
                    {
                        parent.Drawing.Transform = Matrix3x2.Identity;
                        parent.Drawing.DrawImage(image, originX + offsetX, originY + offsetY, composite);
                        if (includeSource) parent.Drawing.DrawImage(commands, originX, originY);
                    }
                    finally { parent.Drawing.Transform = oldTransform; }
                }
                finally { _metrics?.RecordEffectSetup(Stopwatch.GetTimestamp() - restoreStart); }
            };
        });
        _metrics?.RecordEffectLayer(Stopwatch.GetTimestamp() - setupStart);
        return state;
    }

    public void ConcatTransform(DrawingTransform transform) => _states.Concat(transform, this, static (session, value) =>
    {
        session._current.Drawing.Transform = ToMatrix(value) * session._current.Drawing.Transform;
    });

    public void ClipRectangle(Rect bounds)
    {
        CheckAccess(); Validate(bounds);
        _current.Clips.Push(_current.Drawing.CreateLayer(1f,
            new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height)));
    }

    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        var geometry = Geometry(path, fillRule);
        _current.Clips.Push(_current.Drawing.CreateLayer(1f, geometry: geometry));
    }

    void IDrawingContext.FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule)
    {
        CheckAccess();
        var geometry = Geometry(path, fillRule);
        _current.Drawing.FillGeometry(geometry, color);
    }

    void IDrawingContext.StrokePath(IDrawingPath path, DrawingColor color, double width)
    {
        StrokePath(DrawingPath.FromPath(path), color, new DrawingStrokeStyle(width));
    }

    public void StrokePath(DrawingPath path, DrawingColor color, DrawingStrokeStyle style)
    {
        CheckAccess(); DrawingPathValidation.Stroke(path, style);
        // Use the common run/connection geometry for extended strokes. Fill once
        // with NonZero so overlapping caps do not multiply translucent opacity.
        if (style.Join == DrawingLineJoin.Miter || (style.DashPattern.Count > 0 && style.Cap != DrawingLineCap.Flat))
        {
            ((IDrawingContext)this).FillPath(path.StrokeToFillPath(style), color, DrawingFillRule.NonZero);
            return;
        }
        var geometry = Geometry(path, DrawingFillRule.NonZero);
        _current.Drawing.DrawGeometry(geometry, color, Float(style.Width), style);
    }

    public void FillRectangle(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _current.Drawing.FillRectangle(bounds, color);
    }

    public void FillRectangle(Rect bounds, DrawingBrush brush)
    {
        CheckAccess(); Validate(bounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (bounds.IsEmpty) return;
        using var native = CreateBrush(brush, bounds);
        _current.Drawing.FillRectangle(bounds, native);
    }

    public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, DrawingBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (brush is not (MicroSugar.Mxui.Media.SolidColorBrush or
            MicroSugar.Mxui.Media.LinearGradientBrush or MicroSugar.Mxui.Media.RadialGradientBrush)) return false;
        if (bounds.IsEmpty) return true;
        var nativeRadius = Float(radius);
        D2DBrush native;
        // Resolve unsupported gradients before drawing so the normal path fallback
        // never paints over a partially submitted rounded rectangle.
        try { native = CreateBrush(brush, bounds); }
        catch (NotSupportedException) { return false; }
        using (native)
            _current.Drawing.FillRoundedRectangle(bounds, nativeRadius, nativeRadius, native);
        return true;
    }

    public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, DrawingColor color, double width)
    {
        CheckAccess(); ValidateWidth(width); Validate(bounds);
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (bounds.IsEmpty) return true;
        var nativeRadius = Float(radius);
        _current.Drawing.DrawRoundedRectangle(bounds, nativeRadius, nativeRadius, color, Float(width));
        return true;
    }

    public void FillPath(DrawingPath path, Rect brushBounds, DrawingBrush brush,
        DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule); Validate(brushBounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (brushBounds.IsEmpty || path.Commands.Count == 0) return;
        var geometry = Geometry(path, fillRule);
        using var native = CreateBrush(brush, brushBounds);
        _current.Drawing.FillGeometry(geometry, native);
    }

    private D2DBrush CreateBrush(DrawingBrush brush, Rect bounds) => _current.Drawing.Brush(brush, bounds);

    public void FillEllipse(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _current.Drawing.FillEllipse(Float(bounds.X + bounds.Width / 2),
            Float(bounds.Y + bounds.Height / 2), Float(bounds.Width / 2), Float(bounds.Height / 2), color);
    }

    public void DrawLine(Point start, Point end, DrawingColor color, double width = 1)
    {
        CheckAccess(); Validate(start); Validate(end); ValidateWidth(width);
        _current.Drawing.DrawLine(Float(start.X), Float(start.Y), Float(end.X), Float(end.Y), color, Float(width));
    }

    public void DrawText(string text, Point origin, DrawingColor color, FontDescriptor? style = null)
    {
        CheckAccess(); Validate(origin);
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (text.Length == 0) return;
        using var layout = CreateTextLayout(new TextLayoutRequest(text, style));
        DrawTextLayout(layout, origin, color);
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);

    public bool DrawGpuSurface(MicroSugar.Mxui.Rendering.Composition.IGpuSurfaceLease surface, Rect destination)
    {
        CheckAccess(); Validate(destination);
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        var descriptor = surface.Descriptor;
        if (_import is not null)
        {
            if (!surface.IsValid || _canImport?.Invoke(descriptor) != true)
                throw new NotSupportedException("GPU texture device/queue/generation mismatch.");
            if (destination.IsEmpty || !surface.TryAcquireRead(out var importedFrame)) return false;
            D2DBitmap? bitmap = null;
            try
            {
                bitmap = _import(importedFrame!);
                _current.Drawing.DrawImage(bitmap, destination, new Rect(0, 0, descriptor.PixelWidth, descriptor.PixelHeight));
                // Native import and read lease live through EndDraw, not just DrawImage.
                _resources.Add(importedFrame!); _resources.Add(bitmap);
                importedFrame = null; bitmap = null;
            }
            finally { bitmap?.Dispose(); importedFrame?.Dispose(); }
            return true;
        }
        throw new NotSupportedException("No native GPU import provider was supplied.");
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        image.ValidateSourceRectangle(source); Validate(destination);
        if (source.IsEmpty || destination.IsEmpty) return;
        _current.Drawing.DrawImage(GetImage(image), destination, source, 1f,
            Interpolation(sampling));
    }

    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess(); Validate(bounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (bounds.IsEmpty) return;
        FillImageBrush(brush, bounds, null, DrawingFillRule.NonZero);
    }

    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush,
        DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule); Validate(brushBounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        FillImageBrush(brush, brushBounds, path, fillRule);
    }

    private void FillImageBrush(DrawingImageBrush brush, Rect bounds, DrawingPath? path,
        DrawingFillRule fillRule)
    {
        var tiles = DrawingImageBrushProjection.EnumerateTiles(brush, bounds);
        var interpolation = Interpolation(brush.Sampling);
        var image = GetImage(brush.Image);
        using var state = Save();
        ClipRectangle(bounds);
        if (path is not null) ClipPath(path, fillRule);
        foreach (var tile in tiles)
        {
            var oldTransform = _current.Drawing.Transform;
            try
            {
                if (tile.FlipX || tile.FlipY)
                {
                    var center = new Vector2(Float(tile.Destination.X + tile.Destination.Width / 2),
                        Float(tile.Destination.Y + tile.Destination.Height / 2));
                    _current.Drawing.Transform = Matrix3x2.CreateScale(
                        tile.FlipX ? -1 : 1, tile.FlipY ? -1 : 1, center) * oldTransform;
                }
                _current.Drawing.DrawImage(image, tile.Destination, tile.Source,
                    1f, interpolation);
            }
            finally { _current.Drawing.Transform = oldTransform; }
        }
    }

    private D2DBitmap GetImage(DrawingImage image)
    {
        if (_images.TryGetValue(image, out var existing)) return existing.Value;
        var lease = _imageCache.Acquire(image, CreateImage);
        try { _images.Add(image, lease); return lease.Value; }
        catch { lease.Dispose(); throw; }
    }
    private D2DBitmap CreateImage(DrawingImage image)
    {
        var rgba = image.PixelsForReadOnlyUse;
        var bgra = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var alpha = rgba[i + 3];
            bgra[i] = Premultiply(rgba[i + 2], alpha);
            bgra[i + 1] = Premultiply(rgba[i + 1], alpha);
            bgra[i + 2] = Premultiply(rgba[i], alpha);
            bgra[i + 3] = alpha;
        }
        return _device.CreateBitmap(image.PixelWidth, image.PixelHeight, bgra);
    }

    private static byte Premultiply(byte component, byte alpha)
        => (byte)((component * alpha + 127) / 255);

    private static ImageSampling Interpolation(ImageSampling sampling) => sampling is ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality ? sampling : throw new ArgumentOutOfRangeException(nameof(sampling));

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        return DirectWriteTextLayout.Create(_device, request, _layoutOwner, _generation, _textFormats).BindGeometry(_textScope);
    }

    public void StrokeTextLayout(TextLayout layout, Point origin, DrawingColor color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess();Validate(origin);DrawingTextStroke.Padding(style);
        if(layout is not DirectWriteTextLayout native)throw new ArgumentException("The layout belongs to another text backend.",nameof(layout));
        native.DrawTo(_current.Drawing,_device,_layoutOwner,_generation,origin,color,style);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, DrawingColor color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess(); Validate(origin);
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        var previousText = ApplyTextOptions(_current.Drawing);
        try { native.DrawTo(_current.Drawing, _device, _layoutOwner, _generation, origin, color); }
        finally { RestoreTextOptions(_current.Drawing, previousText); }
    }

    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, textPosition);
    }

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, position);
        CheckAccess();
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, position);
    }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_device, _layoutOwner, _generation, point);
    }
    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_device, _layoutOwner, _generation, point);
    }

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not DirectWriteTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_device, _layoutOwner, _generation, start, length);
    }

    /// <summary>Flush drawing states and return a borrowed GPU target. Caller must present before Dispose.</summary>
    internal D2DBitmap CompleteNativeDrawing()
    {
        CheckAccess();
        if (_depth != 0) throw new InvalidOperationException("Drawing states must be closed before presentation.");
        if (_closed) throw new InvalidOperationException("The raster frame was already closed.");
        CloseFrame(_root); _closed = true; return _target;
    }

    private static void CloseFrame(Frame frame)
    {
        if (frame.Closed) return;
        frame.Closed = true;
        List<Exception>? errors = null;
        while (frame.Clips.Count != 0)
        {
            try { frame.Clips.Pop().Dispose(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        try { frame.Drawing.Dispose(); }
        catch (Exception error) { (errors ??= new()).Add(error); }
        if (errors is not null) throw new AggregateException("Failed to close a Direct2D drawing frame.", errors);
    }

    private D2DGeometry Geometry(IDrawingPath path, DrawingFillRule fillRule)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (fillRule is not (DrawingFillRule.NonZero or DrawingFillRule.EvenOdd))
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        var lease = _paths is null
            ? Direct2DPathCache.Lease.Create(BuildGeometry(path, fillRule))
            : _paths.Acquire(path, fillRule, BuildGeometry);
        // Layers and command lists may retain geometry until EndDraw. Keep the lease
        // for the session so eviction cannot release a geometry still being used.
        try { _resources.Add(lease); }
        catch { lease.Dispose(); throw; }
        return lease.Geometry;
    }

    private D2DGeometry BuildGeometry(IDrawingPath path, DrawingFillRule fillRule)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (fillRule is not (DrawingFillRule.NonZero or DrawingFillRule.EvenOdd))
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        ID2D1PathGeometry* geometry = null; ID2D1GeometrySink* sink = null;
        HR(_device.Factory->CreatePathGeometry(&geometry));
        try
        {
            HR(geometry->Open(&sink));
            sink->SetFillMode(fillRule == DrawingFillRule.EvenOdd ? D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE : D2D1_FILL_MODE.D2D1_FILL_MODE_WINDING);
            var active = false;
            foreach(var command in path.Commands)
            {
                switch(command.Kind)
                {
                    case DrawingPathCommandKind.MoveTo:
                        if(active) sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
                        Validate(command.P1); sink->BeginFigure(D2DDrawing.Point(command.P1), D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED); active=true; break;
                    case DrawingPathCommandKind.LineTo when active: Validate(command.P1); sink->AddLine(D2DDrawing.Point(command.P1)); break;
                    case DrawingPathCommandKind.CubicTo when active:
                        Validate(command.P1); Validate(command.P2); Validate(command.P3);
                        var curve=new D2D1_BEZIER_SEGMENT {point1=D2DDrawing.Point(command.P1),point2=D2DDrawing.Point(command.P2),point3=D2DDrawing.Point(command.P3)}; sink->AddBezier(&curve); break;
                    case DrawingPathCommandKind.Close when active: sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED); active=false; break;
                    default: throw new ArgumentException("Invalid path sequence.",nameof(path));
                }
            }
            if(active) sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
            HR(sink->Close()); return new(_device,(ID2D1Geometry*)geometry);
        }
        catch {geometry->Release();throw;}
        finally {if(sink!=null)sink->Release();}
    }

    private static Matrix3x2 ToMatrix(DrawingTransform t) => new(Float(t.M11), Float(t.M12),
        Float(t.M21), Float(t.M22), Float(t.OffsetX), Float(t.OffsetY));
    private static Rect ToRect(Rect r) => r;
    private static float Float(double value)
    {
        var result = (float)value;
        if (!float.IsFinite(result)) throw new ArgumentOutOfRangeException(nameof(value));
        return result;
    }
    private static void Validate(Rect r)
    {
        _ = Float(r.X); _ = Float(r.Y); _ = Float(r.Width); _ = Float(r.Height);
        _ = Float(r.Right); _ = Float(r.Bottom);
        if (r.Width < 0 || r.Height < 0) throw new ArgumentOutOfRangeException(nameof(r));
    }
    private static void Validate(Point p) { _ = Float(p.X); _ = Float(p.Y); }
    private static void ValidateWidth(double width)
    { if (Float(width) <= 0) throw new ArgumentOutOfRangeException(nameof(width)); }
    private void CheckAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Direct2D drawing is confined to its creating thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(Direct2DDrawingSession));
    }
    public void Dispose()
    {
        if (_disposed) return;
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Direct2D drawing is confined to its creating thread.");
        DrawingSessionCleanup.Run(
            _states.Close,
            () => { for (var i = _frames.Count - 1; i >= 0; i--) CloseFrame(_frames[i]); },
            () => CloseFrame(_root),
            () => DrawingSessionCleanup.DisposeAll(_resources.AsEnumerable().Reverse()),
            () => DrawingSessionCleanup.DisposeAll(_images.Values),
            _textFormats.Dispose,
            _images.Clear,
            () => { if (_ownsImageCache) _imageCache.Dispose(); },
            () => { if (_ownsTextScope) _textScope.Retire(); },
            () => { if (_ownsTarget) _target.Dispose(); },
            () => _disposed = true);
    }
}
