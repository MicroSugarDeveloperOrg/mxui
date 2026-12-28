using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using System.Numerics;
using System.Diagnostics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using MicroSugar.Mxui.Rendering;
using DrawingBrush = MicroSugar.Mxui.Media.Brush;
using DrawingColor = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Rendering.Win2D;

/// <summary>Opt-in Win2D command-list session for drawing and whole-subtree effects.</summary>
internal sealed partial class Win2DRasterDrawingSession : IDrawingSession, IDrawingContext, IFontCoverage,
    ITextDrawingContext, ITextStrokeDrawingContext, IMultilineTextGeometryContext, IOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext,
    IBrushDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext,
    IStyledStrokeDrawingContext, IPathClipDrawingContext, IGpuSurfaceDrawingContext,
    IRoundedRectangleDrawingContext, IExternalImageDrawingContext, IDrawingRasterScaleContext, ITextMaskDrawingContext
{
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
    private sealed class Frame(CanvasDrawingSession drawing, int width, int height, CanvasRenderTarget? target = null)
    {
        public CanvasDrawingSession Drawing { get; } = drawing;
        /// <summary>The render target this frame draws into, when it is one (readable backdrop for blend layers).</summary>
        public CanvasRenderTarget? Target { get; } = target;
        public int Width { get; } = width;
        public int Height { get; } = height;
        public Stack<CanvasActiveLayer> Clips { get; } = new();
        public bool Closed { get; set; }
    }

    private readonly CanvasDevice _device;
    public bool DrawExternalImage(IExternalDrawingImage image, Rect source, Rect destination)
    {
        var producer = image.GetFeature<IExternalImageSurfaceSource<Windows.Graphics.DirectX.Direct3D11.IDirect3DSurface>>()
            ?? throw new NotSupportedException("The external image cannot populate a Win2D video surface.");
        var native = producer.GetSurface(_device, () => new CanvasRenderTarget(_device, image.PixelWidth, image.PixelHeight, 96,
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied));
        _current.Drawing.DrawImage((CanvasBitmap)native, ToRect(destination), ToRect(source));
        return true;
    }
    private readonly CanvasRenderTarget _target;
    private readonly bool _ownsTarget;
    private readonly Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceDescriptor, bool>? _canImport;
    private readonly Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceReadFrame, CanvasBitmap>? _import;
    private readonly Frame _root;
    private Frame _current;
    private readonly object _layoutOwner;
    private readonly Guid _gpuDeviceId;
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
    private readonly Dictionary<DrawingImage, DrawingNativeImageCache<CanvasBitmap>.Lease> _images = new();
    private readonly DrawingNativeImageCache<CanvasBitmap> _imageCache;
    private readonly bool _ownsImageCache;
    private readonly Win2DPathCache? _paths;
    private readonly WinUITextLayout.FormatPool _textFormats = new();
    private int _depth;
    private bool _closed, _disposed;
    internal long ReadbackTicks { get; private set; }
    internal long PixelConversionTicks { get; private set; }

    public IDrawingContext Context { get { CheckAccess(); return this; } }

    public Win2DRasterDrawingSession(CanvasDevice device, RenderSurfaceInfo info, object layoutOwner,
        RasterPipelineMetrics? metrics = null, DrawingNativeImageCache<CanvasBitmap>? imageCache = null, Guid gpuDeviceId = default,
        CanvasRenderTarget? target = null, Rect? damage = null,
        Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceDescriptor, bool>? canImport = null,
        Func<MicroSugar.Mxui.Rendering.Composition.GpuSurfaceReadFrame, CanvasBitmap>? import = null,
        Win2DPathCache? paths = null, TextLayoutScope? textScope = null)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _layoutOwner = layoutOwner ?? throw new ArgumentNullException(nameof(layoutOwner));
        _gpuDeviceId = gpuDeviceId;
        _canImport = canImport; _import = import;
        _paths = paths;
        _metrics = metrics;
        _ownsImageCache = imageCache is null;
        _imageCache = imageCache ?? new DrawingNativeImageCache<CanvasBitmap>();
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
        _target = target ?? new CanvasRenderTarget(device, _pixelWidth, _pixelHeight, 96,
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
            CanvasAlphaMode.Premultiplied);
        CanvasDrawingSession? drawing = null;
        try
        {
            drawing = _target.CreateDrawingSession();
            _root = _current = new Frame(drawing, _pixelWidth, _pixelHeight, _target);
            if (damage is null) drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            drawing.Transform = Matrix3x2.CreateScale(Float(_scaleX), Float(_scaleY));
            _root.Clips.Push(drawing.CreateLayer(1f,
                new Windows.Foundation.Rect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height)));
            if (damage is { } dirty)
            {
                Validate(dirty);
                _root.Clips.Push(drawing.CreateLayer(1f, ToRect(dirty)));
                drawing.Blend = CanvasBlend.Copy;
                drawing.FillRectangle(ToRect(dirty), Windows.UI.Color.FromArgb(0, 0, 0, 0));
                drawing.Blend = CanvasBlend.SourceOver;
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
    /// <summary>Standard TextOptions: the rendering mode becomes the text antialiasing of later text draws (hinting and
    /// baseline alignment keep the DirectWrite defaults).</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options) { options.Validate(); _textOptions = options; }
    private Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing? ApplyTextOptions(CanvasDrawingSession drawing)
    {
        if (_textOptions.Rendering == MicroSugar.Mxui.Media.TextRenderingMode.Unspecified) return null;
        var previous = drawing.TextAntialiasing;
        drawing.TextAntialiasing = _textOptions.Rendering switch
        {
            MicroSugar.Mxui.Media.TextRenderingMode.Alias => Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing.Aliased,
            MicroSugar.Mxui.Media.TextRenderingMode.SubpixelAntialias => Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing.ClearType,
            _ => Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing.Grayscale
        };
        return previous;
    }
    private static void RestoreTextOptions(CanvasDrawingSession drawing, Microsoft.Graphics.Canvas.Text.CanvasTextAntialiasing? previous) { if (previous is { } mode) drawing.TextAntialiasing = mode; }
    private static bool Aliased(CanvasDrawingSession drawing) => drawing.Antialiasing == CanvasAntialiasing.Aliased;
    private static void SetAliased(CanvasDrawingSession drawing, bool aliased) => drawing.Antialiasing = aliased ? CanvasAntialiasing.Aliased : CanvasAntialiasing.Antialiased;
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
        var alpha=new CanvasRenderTarget(_device,area.Width,area.Height,96,Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,CanvasAlphaMode.Premultiplied);
        try
        {
            {
                var drawing=alpha.CreateDrawingSession();
                drawing.Clear(Windows.UI.Color.FromArgb(0,0,0,0));drawing.Transform=m*Matrix3x2.CreateTranslation(-area.X,-area.Y);
                var frame=new Frame(drawing,area.Width,area.Height);_current=frame;
                try{DrawingTextCoverage.Draw(this,layout,origin);}
                finally{_current=parent;CloseFrame(frame);}
            }
            var scope=PushEffect(64L*1024*1024,source=>new AlphaMaskEffect {Source=source,AlphaMask=alpha},sourceBounds:bounds);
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

    private static ICanvasImage Blur(ICanvasImage source, double sigmaX, double sigmaY)
    {
        if (sigmaX == sigmaY)
            return new GaussianBlurEffect { Source = source, BlurAmount = Float(sigmaX), BorderMode = EffectBorderMode.Soft };
        // GaussianBlurEffect is isotropic; an axis-aligned anisotropic blur is two directional
        // passes (0 and 90 degrees; Win2D takes radians), each with its own deviation.
        var horizontal = new DirectionalBlurEffect
        { Source = source, BlurAmount = Float(sigmaX), Angle = 0f, BorderMode = EffectBorderMode.Soft };
        return new DirectionalBlurEffect
        { Source = horizontal, BlurAmount = Float(sigmaY), Angle = MathF.PI / 2, BorderMode = EffectBorderMode.Soft };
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
        return PushEffect(budgetBytes, source => sigmaX == sigmaY
            ? new ShadowEffect { Source = source, BlurAmount = Float(sigmaX), ShadowColor = Native(color) }
            // Colorize the alpha without blur, then blur each axis separately.
            : Blur(new ShadowEffect { Source = source, BlurAmount = 0f, ShadowColor = Native(color) }, sigmaX, sigmaY),
            Float(x), Float(y), includeSource: true,
            sourceBounds: sourceBounds, paddingSigmaPixels: Math.Max(sigmaX, sigmaY));
    }

    private IDrawingState PushEffect(long budgetBytes, Func<ICanvasImage, ICanvasImage> effect,
        float offsetX = 0, float offsetY = 0, bool includeSource = false,
        Rect? sourceBounds = null, double paddingSigmaPixels = 0, CanvasComposite composite = CanvasComposite.SourceOver, bool bitmap = false)
    {
        var setupStart = Stopwatch.GetTimestamp();
        CheckAccess();
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        DrawingEffectLayerBounds? capture = null;
        var parentFrame = _current;
        long required = checked((long)parentFrame.Width * parentFrame.Height * 8);
        if (sourceBounds is { } ink)
        {
            var m = parentFrame.Drawing.Transform;
            capture = DrawingEffectLayerBounds.Map(ink, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32,
                parentFrame.Width, parentFrame.Height);
            var b = capture.Value;
            var padding = checked((long)Math.Ceiling(3 * paddingSigmaPixels));
            var outputWidth = checked(b.Width + 2 * padding + (long)Math.Ceiling(Math.Abs(offsetX)));
            var outputHeight = checked(b.Height + 2 * padding + (long)Math.Ceiling(Math.Abs(offsetY)));
            required = checked((long)b.Width * b.Height * 4 + outputWidth * outputHeight * 8);
        }
        else if (bitmap) capture = new DrawingEffectLayerBounds(0, 0, parentFrame.Width, parentFrame.Height);
        if (required > budgetBytes)
            throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        var state = PushState(() =>
        {
            var parent = _current;
            ICanvasImage commands;
            IDisposable owned;
            var originX = capture?.X ?? 0; var originY = capture?.Y ?? 0;
            CanvasRenderTarget? boundedTarget = null;
            CanvasCommandList? commandList = null;
            if (capture is { } b)
            {
                boundedTarget = new CanvasRenderTarget(_device, b.Width, b.Height, 96,
                    Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);
                commands = boundedTarget; owned = boundedTarget;
            }
            else { commandList = new CanvasCommandList(_device); commands = commandList; owned = commandList; }
            CanvasDrawingSession? drawing = null;
            try
            {
                drawing = boundedTarget?.CreateDrawingSession() ?? commandList!.CreateDrawingSession();
                if (boundedTarget is not null) drawing.Clear(Windows.UI.Color.FromArgb(0, 0, 0, 0));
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
                        if (composite == CanvasComposite.SourceOver) parent.Drawing.DrawImage(image, originX + offsetX, originY + offsetY);
                        else
                        {
                            // A command list can start away from (0,0). DrawImage places
                            // the top-left of its source rectangle at the destination point.
                            var bounds = image.GetBounds(parent.Drawing);
                            var destination = new Vector2((float)bounds.X + originX + offsetX,
                                (float)bounds.Y + originY + offsetY);
                            parent.Drawing.DrawImage(image, destination, bounds, 1f, CanvasImageInterpolation.Linear, composite);
                        }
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
            new Windows.Foundation.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height)));
    }

    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        var geometry = Geometry(path, fillRule);
        _current.Clips.Push(_current.Drawing.CreateLayer(1f, geometry));
    }

    void IDrawingContext.FillPath(IDrawingPath path, DrawingColor color, DrawingFillRule fillRule)
    {
        CheckAccess();
        var geometry = Geometry(path, fillRule);
        _current.Drawing.FillGeometry(geometry, Native(color));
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
        using var nativeStyle = new CanvasStrokeStyle
        {
            StartCap = Cap(style.Cap), EndCap = Cap(style.Cap),
            DashCap = CanvasCapStyle.Flat,
            LineJoin = style.Join == DrawingLineJoin.Bevel ? CanvasLineJoin.Bevel : CanvasLineJoin.Round,
            DashOffset = Float(style.DashOffset / style.Width)
        };
        if (style.DashPattern.Count != 0)
            nativeStyle.CustomDashStyle = style.DashPattern.Select(value => Float(value / style.Width)).ToArray();
        _current.Drawing.DrawGeometry(geometry, Native(color), Float(style.Width), nativeStyle);
    }

    private static CanvasCapStyle Cap(DrawingLineCap cap) => cap switch
    {
        DrawingLineCap.Flat => CanvasCapStyle.Flat,
        DrawingLineCap.Round => CanvasCapStyle.Round,
        DrawingLineCap.Square => CanvasCapStyle.Square,
        _ => throw new ArgumentOutOfRangeException(nameof(cap))
    };

    public void FillRectangle(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _current.Drawing.FillRectangle(ToRect(bounds), Native(color));
    }

    public void FillRectangle(Rect bounds, DrawingBrush brush)
    {
        CheckAccess(); Validate(bounds);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        if (bounds.IsEmpty) return;
        using var native = CreateBrush(brush, bounds);
        _current.Drawing.FillRectangle(ToRect(bounds), native);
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
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid)
        {
            _current.Drawing.FillRoundedRectangle(ToRect(bounds), nativeRadius, nativeRadius, Native(solid.Color));
            return true;
        }
        ICanvasBrush native;
        // Resolve unsupported gradients before drawing so the normal path fallback
        // never paints over a partially submitted rounded rectangle.
        try { native = CreateBrush(brush, bounds); }
        catch (NotSupportedException) { return false; }
        using (native)
            _current.Drawing.FillRoundedRectangle(ToRect(bounds), nativeRadius, nativeRadius, native);
        return true;
    }

    public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, DrawingColor color, double width)
    {
        CheckAccess(); ValidateWidth(width); Validate(bounds);
        if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (bounds.IsEmpty) return true;
        var nativeRadius = Float(radius);
        if (radius == 0)
        {
            // A zero-radius round rectangle is a closed rectangle. Preserve the
            // ordinary path stroke's round joins instead of Win2D's default miters.
            using var style = new CanvasStrokeStyle { LineJoin = CanvasLineJoin.Round };
            _current.Drawing.DrawRoundedRectangle(ToRect(bounds), nativeRadius, nativeRadius,
                Native(color), Float(width), style);
        }
        else
            _current.Drawing.DrawRoundedRectangle(ToRect(bounds), nativeRadius, nativeRadius, Native(color), Float(width));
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

    private ICanvasBrush CreateBrush(DrawingBrush brush, Rect bounds)
    {
        brush = MicroSugar.Mxui.Media.GradientSpread.Normalize(brush, bounds.Size); // standard SpreadMethod
        if (brush is MicroSugar.Mxui.Media.SolidColorBrush solid)
            return new CanvasSolidColorBrush(_device, Native(solid.Color));
        if (brush is MicroSugar.Mxui.Media.LinearGradientBrush linear)
        {
            var axis = LinearGradientAxis.Resolve(bounds, linear);
            return new CanvasLinearGradientBrush(_device, Stops(linear.GradientStops),
                CanvasEdgeBehavior.Clamp, CanvasAlphaMode.Premultiplied)
            {
                StartPoint = new Vector2(Float(axis.Start.X), Float(axis.Start.Y)),
                EndPoint = new Vector2(Float(axis.End.X), Float(axis.End.Y))
            };
        }
        if (brush is MicroSugar.Mxui.Media.RadialGradientBrush radial)
        {
            var cx = bounds.X + bounds.Width * radial.Center.X;
            var cy = bounds.Y + bounds.Height * radial.Center.Y;
            var ox = bounds.X + bounds.Width * radial.Origin.X;
            var oy = bounds.Y + bounds.Height * radial.Origin.Y;
            var rx = Float(bounds.Width * radial.RadiusX);
            var ry = Float(bounds.Height * radial.RadiusY);
            if (rx <= 0 || ry <= 0) throw new ArgumentOutOfRangeException(nameof(bounds));
            var focalDistance = (ox - cx) * (ox - cx) / (rx * rx) +
                                (oy - cy) * (oy - cy) / (ry * ry);
            if (focalDistance >= 1d)
                throw new NotSupportedException("Win2D radial gradients require the origin inside the ellipse.");
            return new CanvasRadialGradientBrush(_device, Stops(radial.GradientStops),
                CanvasEdgeBehavior.Clamp, CanvasAlphaMode.Premultiplied)
            {
                Center = new Vector2(Float(cx), Float(cy)),
                OriginOffset = new Vector2(Float(ox - cx), Float(oy - cy)),
                RadiusX = rx, RadiusY = ry
            };
        }
        throw new NotSupportedException($"Win2D drawing does not support {brush.GetType().Name}.");
    }

    private static CanvasGradientStop[] Stops(IReadOnlyList<MicroSugar.Mxui.Media.GradientStop> stops)
        => stops.Select(stop => new CanvasGradientStop
        { Position = Float(stop.Offset), Color = Native(stop.Color) }).ToArray();

    public void FillEllipse(Rect bounds, DrawingColor color)
    {
        CheckAccess(); Validate(bounds);
        if (!bounds.IsEmpty) _current.Drawing.FillEllipse(Float(bounds.X + bounds.Width / 2),
            Float(bounds.Y + bounds.Height / 2), Float(bounds.Width / 2), Float(bounds.Height / 2), Native(color));
    }

    public void DrawLine(Point start, Point end, DrawingColor color, double width = 1)
    {
        CheckAccess(); Validate(start); Validate(end); ValidateWidth(width);
        _current.Drawing.DrawLine(Float(start.X), Float(start.Y), Float(end.X), Float(end.Y), Native(color), Float(width));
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
            CanvasBitmap? bitmap = null;
            try
            {
                bitmap = _import(importedFrame!);
                _current.Drawing.DrawImage(bitmap, ToRect(destination), new Windows.Foundation.Rect(0, 0, descriptor.PixelWidth, descriptor.PixelHeight));
                // Native import and read lease live through EndDraw, not just DrawImage.
                _resources.Add(importedFrame!); _resources.Add(bitmap);
                importedFrame = null; bitmap = null;
            }
            finally { bitmap?.Dispose(); importedFrame?.Dispose(); }
            return true;
        }
        if (!surface.IsValid || descriptor.DeviceId != _gpuDeviceId || descriptor.QueueId != _gpuDeviceId || descriptor.Generation != _generation ||
            descriptor.Backend != MicroSugar.Mxui.Rendering.Composition.GpuBackend.Direct3D ||
            descriptor.Format != MicroSugar.Mxui.Rendering.Composition.GpuPixelFormat.Bgra8 ||
            descriptor.AlphaMode != MicroSugar.Mxui.Rendering.Composition.GpuAlphaMode.Premultiplied ||
            descriptor.Origin != MicroSugar.Mxui.Rendering.Composition.GpuSurfaceOrigin.TopLeft ||
            descriptor.ColorSpace != MicroSugar.Mxui.Rendering.Composition.GpuColorSpace.Srgb)
            throw new NotSupportedException("GPU import requires a live compatible texture on this Win2D device/generation.");
        if (destination.IsEmpty || !surface.TryAcquireRead(out var frame)) return false;
        try
        {
            var target = frame!.GetResource<CanvasRenderTarget>();
            // Keep the read lease until this session's drawing commands are submitted.
            // All producers use this device's same ordered UI-thread queue.
            _current.Drawing.DrawImage(target, ToRect(destination), new Windows.Foundation.Rect(0, 0, descriptor.PixelWidth, descriptor.PixelHeight));
            _resources.Add(frame);
        }
        catch { frame!.Dispose(); throw; }
        return true;
    }

    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        image.ValidateSourceRectangle(source); Validate(destination);
        if (source.IsEmpty || destination.IsEmpty) return;
        _current.Drawing.DrawImage(GetImage(image), ToRect(destination), ToRect(source), 1f,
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
                _current.Drawing.DrawImage(image, ToRect(tile.Destination), ToRect(tile.Source),
                    1f, interpolation);
            }
            finally { _current.Drawing.Transform = oldTransform; }
        }
    }

    private CanvasBitmap GetImage(DrawingImage image)
    {
        if (_images.TryGetValue(image, out var existing)) return existing.Value;
        var lease = _imageCache.Acquire(image, CreateImage);
        try { _images.Add(image, lease); return lease.Value; }
        catch { lease.Dispose(); throw; }
    }
    private CanvasBitmap CreateImage(DrawingImage image)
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
        // CanvasBitmap.CreateFromBytes is unavailable in the current WinUI 3 Win2D runtime.
        // A render target is a bitmap too, and supports the same pixel upload path.
        var bitmap = new CanvasRenderTarget(_device, image.PixelWidth, image.PixelHeight, 96,
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
            CanvasAlphaMode.Premultiplied);
        try { bitmap.SetPixelBytes(bgra); }
        catch { bitmap.Dispose(); throw; }
        return bitmap;
    }

    private static byte Premultiply(byte component, byte alpha)
        => (byte)((component * alpha + 127) / 255);

    private static CanvasImageInterpolation Interpolation(ImageSampling sampling) => sampling switch
    {
        ImageSampling.Linear => CanvasImageInterpolation.Linear,
        ImageSampling.Nearest => CanvasImageInterpolation.NearestNeighbor,
        ImageSampling.HighQuality => CanvasImageInterpolation.HighQualityCubic,
        _ => throw new ArgumentOutOfRangeException(nameof(sampling))
    };

    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        return WinUITextLayout.Create(_device, request, _layoutOwner, _generation, _textFormats).BindGeometry(_textScope);
    }

    public void StrokeTextLayout(TextLayout layout, Point origin, DrawingColor color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess();Validate(origin);DrawingTextStroke.Padding(style);
        if(layout is not WinUITextLayout native)throw new ArgumentException("The layout belongs to another text backend.",nameof(layout));
        native.DrawTo(_current.Drawing,_device,_layoutOwner,_generation,origin,color,style);
    }
    public void DrawTextLayout(TextLayout layout, Point origin, DrawingColor color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess(); Validate(origin);
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        var previousText = ApplyTextOptions(_current.Drawing);
        try { native.DrawTo(_current.Drawing, _device, _layoutOwner, _generation, origin, color); }
        finally { RestoreTextOptions(_current.Drawing, previousText); }
    }

    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, textPosition);
    }

    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, position);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_device, _layoutOwner, _generation, position);
    }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_device, _layoutOwner, _generation, point);
    }
    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_device, _layoutOwner, _generation, point);
    }

    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not WinUITextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_device, _layoutOwner, _generation, start, length);
    }

    public DrawingImage Snapshot()
    {
        CompleteCanvas();
        var readbackStart = Stopwatch.GetTimestamp();
        var bgra = _target.GetPixelBytes();
        ReadbackTicks += Stopwatch.GetTimestamp() - readbackStart;
        var rgba = new byte[checked(_pixelWidth * _pixelHeight * 4)];
        if (bgra.Length != rgba.Length) throw new InvalidOperationException("Win2D returned an unexpected pixel count.");
        var conversionStart = Stopwatch.GetTimestamp();
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var a = bgra[i + 3];
            rgba[i + 3] = a;
            if (a == 0) continue;
            rgba[i] = (byte)Math.Min(255, (bgra[i + 2] * 255 + a / 2) / a);
            rgba[i + 1] = (byte)Math.Min(255, (bgra[i + 1] * 255 + a / 2) / a);
            rgba[i + 2] = (byte)Math.Min(255, (bgra[i] * 255 + a / 2) / a);
        }
        PixelConversionTicks += Stopwatch.GetTimestamp() - conversionStart;
        return DrawingImage.FromOwnedRgba32(_pixelWidth, _pixelHeight, rgba, isTransient: true);
    }

    /// <summary>Flush drawing states and return a borrowed GPU target. Caller must present before Dispose.</summary>
    internal CanvasRenderTarget CompleteCanvas()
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
        if (errors is not null) throw new AggregateException("Failed to close a Win2D drawing frame.", errors);
    }

    private CanvasGeometry Geometry(IDrawingPath path, DrawingFillRule fillRule)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (fillRule is not (DrawingFillRule.NonZero or DrawingFillRule.EvenOdd))
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        var lease = _paths is null
            ? Win2DPathCache.Lease.Create(BuildGeometry(path, fillRule))
            : _paths.Acquire(path, fillRule, BuildGeometry);
        // Layers and command lists may retain geometry until EndDraw. Keep the lease
        // for the session so eviction cannot release a geometry still being used.
        try { _resources.Add(lease); }
        catch { lease.Dispose(); throw; }
        return lease.Geometry;
    }

    private CanvasGeometry BuildGeometry(IDrawingPath path, DrawingFillRule fillRule)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        if (fillRule is not (DrawingFillRule.NonZero or DrawingFillRule.EvenOdd))
            throw new ArgumentOutOfRangeException(nameof(fillRule));
        using var builder = new CanvasPathBuilder(_device);
        builder.SetFilledRegionDetermination(fillRule == DrawingFillRule.EvenOdd
            ? CanvasFilledRegionDetermination.Alternate : CanvasFilledRegionDetermination.Winding);
        var active = false;
        foreach (var command in path.Commands)
        {
            switch (command.Kind)
            {
                case DrawingPathCommandKind.MoveTo:
                    if (active) builder.EndFigure(CanvasFigureLoop.Open);
                    Validate(command.P1); builder.BeginFigure(Float(command.P1.X), Float(command.P1.Y));
                    active = true; break;
                case DrawingPathCommandKind.LineTo when active:
                    Validate(command.P1); builder.AddLine(Float(command.P1.X), Float(command.P1.Y)); break;
                case DrawingPathCommandKind.CubicTo when active:
                    Validate(command.P1); Validate(command.P2); Validate(command.P3);
                    builder.AddCubicBezier(new Vector2(Float(command.P1.X), Float(command.P1.Y)),
                        new Vector2(Float(command.P2.X), Float(command.P2.Y)),
                        new Vector2(Float(command.P3.X), Float(command.P3.Y))); break;
                case DrawingPathCommandKind.Close when active:
                    builder.EndFigure(CanvasFigureLoop.Closed); active = false; break;
                default: throw new ArgumentException("Invalid drawing path command sequence.", nameof(path));
            }
        }
        if (active) builder.EndFigure(CanvasFigureLoop.Open);
        return CanvasGeometry.CreatePath(builder);
    }

    private static Matrix3x2 ToMatrix(DrawingTransform t) => new(Float(t.M11), Float(t.M12),
        Float(t.M21), Float(t.M22), Float(t.OffsetX), Float(t.OffsetY));
    private static Windows.UI.Color Native(DrawingColor c) => Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);
    private static Windows.Foundation.Rect ToRect(Rect r) => new(r.X, r.Y, r.Width, r.Height);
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
            throw new InvalidOperationException("Win2D drawing is confined to its creating thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(Win2DRasterDrawingSession));
    }
    public void Dispose()
    {
        if (_disposed) return;
        if (Environment.CurrentManagedThreadId != _threadId)
            throw new InvalidOperationException("Win2D drawing is confined to its creating thread.");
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
