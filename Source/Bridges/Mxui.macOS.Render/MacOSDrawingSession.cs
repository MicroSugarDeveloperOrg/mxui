using MicroSugar.Mxui.Typography;
using CoreGraphics;
using CoreText;
using Foundation;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.macOS.Rendering;

/// <summary>Paints a transparent premultiplied RGBA bitmap and submits an immutable frame to the host.</summary>
internal sealed partial class MacOSDrawingSession : IAbortableDrawingSession, IDrawingSessionDamage, IPathClipDrawingContext, IStyledStrokeDrawingContext, IImageSamplingDrawingContext, IEdgeModeDrawingContext, ITextOptionsDrawingContext, IImageBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, ITextMaskDrawingContext, IMultilineTextGeometryContext, IRetainedLineTarget, IFontCoverage, IBrushDrawingContext, IOpacityLayerDrawingContext, IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext, IRasterEffectLayerDrawingContext
{
    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int scalar, out ushort glyph)
    {
        CheckAccess();
        return AppleTextLayout.GetGlyph(face, scalar, out glyph);
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor face, int scalar, out FontMatch? match,
        System.Globalization.CultureInfo? culture)
    {
        CheckAccess();
        return AppleTextLayout.Match(face, scalar, out match, culture);
    }

    private static readonly DrawingStrokeStyle UnitStroke = new();
    private CGBitmapContext _context;
    private readonly CGBitmapContext _rootContext;
    private readonly CGDataProvider? _frameProvider;
    private readonly Action<CGImage> _publish;
    private readonly Action _onDisposed;
    private readonly object _layoutOwner;
    private readonly long _generation;
    private readonly int _pixelWidth, _pixelHeight;
    private readonly double _scaleX, _scaleY;
    private readonly DrawingRasterEffectCache _effectCache;
    private bool _disposed;
    private readonly DrawingStateStack _states;
    private readonly Dictionary<DrawingImage, DrawingNativeImageCache<CachedImage>.Lease> _images = new();
    private readonly DrawingNativeImageCache<CachedImage> _imageCache;
    private readonly bool _ownsImageCache;
    public IDrawingContext Context { get { CheckAccess(); return this; } }
    public Rect? RepaintBounds { get; }
    internal IReadOnlyList<Rect>? RepaintRegions { get; }
    internal IntPtr FramePixels { get; }

    public MacOSDrawingSession(RenderSurfaceInfo info, object layoutOwner, Action<CGImage> publish, Action onDisposed)
        : this(info, layoutOwner, publish, onDisposed, new DrawingRasterEffectCache()) { }

    internal MacOSDrawingSession(RenderSurfaceInfo info, object layoutOwner, Action<CGImage> publish,
        Action onDisposed, DrawingRasterEffectCache effectCache, DrawingNativeImageCache<CachedImage>? imageCache = null,
        AppleFrameBufferPool? frameBuffers = null, IntPtr previousPixels = default, Rect? damage = null,
        Rect[]? damageRegions = null)
    {
        _effectCache = effectCache;
        _ownsImageCache = imageCache is null;
        _imageCache = imageCache ?? new DrawingNativeImageCache<CachedImage>();
        _publish = publish;
        _onDisposed = onDisposed;
        _layoutOwner = layoutOwner;
        _generation = info.Generation;
        _pixelWidth = info.PixelWidth; _pixelHeight = info.PixelHeight;
        _scaleX = info.ScaleX; _scaleY = info.ScaleY;
        _states = new DrawingStateStack(CheckAccess);
        if (info.PixelWidth <= 0 || info.PixelHeight <= 0) throw new InvalidOperationException("Cannot draw an empty bitmap.");
        var stride = checked(info.PixelWidth * 4);
        var length = checked(stride * info.PixelHeight);
        using var colorSpace = CGColorSpace.CreateSrgb();
        var pixels = IntPtr.Zero;
        _frameProvider = frameBuffers?.Rent(length, out pixels);
        FramePixels = pixels;
        try
        {
            _context = new CGBitmapContext(pixels, info.PixelWidth, info.PixelHeight, 8, stride,
                colorSpace, CGImageAlphaInfo.PremultipliedLast);
            _rootContext = _context;
            // Explicitly start transparent. Bitmap contexts use bottom-left drawing coordinates;
            // flip once so commands address the top-left logical origin of the displayed image.
            bool partialRegions;
            using (RenderPerformanceDiagnostics.Begin("macOS.Software.BitmapInitialize", nameof(MacOSDrawingSession)))
            {
                partialRegions = damageRegions is not null &&
                    MacOSBitmapDamage.InitializeRegionPixels(pixels, previousPixels, info, damageRegions);
                RepaintBounds = partialRegions ? damage : MacOSBitmapDamage.InitializePixels(pixels, previousPixels, info, damage);
                RepaintRegions = partialRegions ? damageRegions : null;
                if (RepaintBounds is null)
                    _context.ClearRect(new CGRect(0, 0, info.PixelWidth, info.PixelHeight));
            }
            _context.TranslateCTM(0, info.PixelHeight);
            _context.ScaleCTM((nfloat)info.ScaleX, (nfloat)(-info.ScaleY));
            _context.ClipToRect(new CGRect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height));
            if (partialRegions)
            {
                _context.BeginPath();
                foreach (var region in damageRegions!)
                    _context.AddRect(new CGRect(region.X, region.Y, region.Width, region.Height));
                _context.Clip();
            }
            else if (RepaintBounds is { } repaint)
                _context.ClipToRect(new CGRect(repaint.X, repaint.Y, repaint.Width, repaint.Height));
            _context.SetBlendMode(CGBlendMode.Normal);
            _context.SetLineCap(CGLineCap.Butt);
        }
        catch (Exception error)
        {
            DrawingSessionCleanup.Rollback(error, () => _context?.Dispose(), () => _frameProvider?.Dispose());
            throw;
        }
    }

    /// <summary>Standard EdgeMode; the native graphics state saves and restores it.</summary>
    public void SetEdgeMode(MicroSugar.Mxui.Media.EdgeMode mode)
    {
        if (mode is < MicroSugar.Mxui.Media.EdgeMode.Unspecified or > MicroSugar.Mxui.Media.EdgeMode.Aliased) throw new ArgumentOutOfRangeException(nameof(mode));
        _context.SetShouldAntialias(mode != MicroSugar.Mxui.Media.EdgeMode.Aliased);
    }
    public IDrawingState Save() => _states.Save(this, static session =>
    {
        session._context.SaveState();
        return session._textOptions;
    }, static (session, saved) => { session._context.RestoreState(); session._textOptions = saved; });
    private MicroSugar.Mxui.Media.DrawingTextOptions _textOptions;
    /// <summary>Standard TextOptions for later text draws as CoreGraphics font flags (CoreText has no hinting control,
    /// so TextHintingMode keeps the platform default); saved with the state.</summary>
    public void SetTextOptions(MicroSugar.Mxui.Media.DrawingTextOptions options) { options.Validate(); _textOptions = options; }
    private bool BeginTextOptions()
    {
        if (_textOptions.IsDefault) return false;
        _context.SaveState();
        switch (_textOptions.Rendering)
        {
            case MicroSugar.Mxui.Media.TextRenderingMode.Alias: _context.SetShouldAntialias(false); break;
            case MicroSugar.Mxui.Media.TextRenderingMode.Antialias: _context.SetShouldSmoothFonts(false); break;
            case MicroSugar.Mxui.Media.TextRenderingMode.SubpixelAntialias: _context.SetAllowsFontSmoothing(true); _context.SetShouldSmoothFonts(true); break;
        }
        if (_textOptions.Baseline == MicroSugar.Mxui.Media.BaselinePixelAlignment.Aligned)
        { _context.SetShouldSubpixelPositionFonts(false); _context.ShouldSubpixelQuantizeFonts(true); }
        else if (_textOptions.Baseline == MicroSugar.Mxui.Media.BaselinePixelAlignment.Unaligned)
        { _context.SetAllowsSubpixelPositioning(true); _context.SetAllowsFontSubpixelQuantization(true); _context.SetShouldSubpixelPositionFonts(true); _context.ShouldSubpixelQuantizeFonts(false); }
        return true;
    }
    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        CheckAccess();_=GetCaretBounds(layout,0);Finite(bounds.X);Finite(bounds.Y);Finite(bounds.Width);Finite(bounds.Height);
        var scope=_states.Save(()=>
        {
            _context.SaveState();_context.ClipToRect(new CGRect(bounds.X,bounds.Y,bounds.Width,bounds.Height));_context.BeginTransparencyLayer();
            return ()=>
            {
                try
                {
                    _context.SaveState();
                    try
                    {
                        _context.SetBlendMode(CGBlendMode.DestinationIn);_context.BeginTransparencyLayer();
                        try{DrawingTextCoverage.Draw(this,layout,origin);}
                        finally{_context.EndTransparencyLayer();}
                    }
                    finally{_context.RestoreState();}
                }
                finally{try{_context.EndTransparencyLayer();}finally{_context.RestoreState();}}
            };
        });
        return new(this,scope);
    }
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return _states.Save(() =>
        {
            _context.SaveState();
            try
            {
                _context.SetAlpha((nfloat)opacity);
                _context.BeginTransparencyLayer();
            }
            catch { _context.RestoreState(); throw; }
            return () => { try { _context.EndTransparencyLayer(); } finally { _context.RestoreState(); } };
        });
    }
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var m = _context.GetCTM();
        var scale = DrawingPixelEffects.ScaleOf(m.A, m.B, m.C, m.D);
        // A pixel effect may move ink into previously transparent pixels.
        return PushRasterEffect(image => new(DrawingPixelEffects.Apply(image, effect, scale), 0, 0),
            budgetBytes, layerBounds, includeTransparent: true);
    }

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new(DrawingColorFilterKernels.Apply(image, matrix, interpolation), 0, 0),
            budgetBytes, sourceBounds, DrawingColorFilterKernels.AffectsTransparent(matrix));
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        return PushRasterEffect(image => new(DrawingColorFilterKernels.Apply(image, transfer, interpolation), 0, 0),
            budgetBytes, sourceBounds, DrawingColorFilterKernels.AffectsTransparent(transfer));
    }

    public IDrawingState PushBlur(double sigma, long budgetBytes)
    {
        _ = new DrawingBlurEffect(sigma);
        // CoreGraphics device Y points up, whereas bitmap rows run downward.
        var m = _context.GetCTM();
        var (sx, sy) = DrawingRasterEffectSpace.Sigma(sigma, m.A, -m.B, m.C, -m.D);
        return PushRasterEffect(image => _effectCache.Blur(image, sx, sy, budgetBytes),
            budgetBytes);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY,
        Color color, long budgetBytes)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        // CoreGraphics device Y points up, whereas bitmap rows run downward.
        var m = _context.GetCTM();
        var (sx, sy) = DrawingRasterEffectSpace.Sigma(sigma, m.A, -m.B, m.C, -m.D);
        var (dx, dy) = DrawingRasterEffectSpace.PixelOffset(offsetX, offsetY, m.A, -m.B, m.C, -m.D);
        return PushRasterEffect(image => _effectCache.DropShadow(image, sx, sy, dx, dy, color, budgetBytes),
            budgetBytes);
    }
    private IDrawingState PushRasterEffect(Func<DrawingImage, DrawingRasterEffectResult> filter,
        long budgetBytes, Rect? sourceBounds = null, bool includeTransparent = false)
    {
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        var m = _context.GetCTM();
        var bounds = sourceBounds is Rect rect
            ? DrawingEffectLayerBounds.Map(rect, m.A, m.B, m.C, m.D, m.Tx, m.Ty, _pixelWidth, _pixelHeight)
            : new DrawingEffectLayerBounds(0, 0, _pixelWidth, _pixelHeight);
        var bytes = checked((long)bounds.Width * bounds.Height * 4);
        if (bytes * 2 > budgetBytes) throw new InvalidOperationException("Drawing effect layer budget exceeded.");
        return _states.Save(() =>
        {
            var parent = _context;
            using var colorSpace = CGColorSpace.CreateSrgb();
            var layer = new CGBitmapContext(IntPtr.Zero, bounds.Width, bounds.Height, 8,
                checked(bounds.Width * 4), colorSpace, CGImageAlphaInfo.PremultipliedLast);
            try
            {
                if (layer.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics effect layer has no pixel storage.");
                layer.TranslateCTM(-bounds.X, -bounds.Y);
                layer.ConcatCTM(m);
                _context = layer;
            }
            catch { _context = parent; layer.Dispose(); throw; }
            return () =>
            {
                _context = parent;
                try
                {
                    var captureStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    var snapshot = SnapshotEffectLayer(layer, includeTransparent);
                    _effectCache.RecordCapture(checked(bounds.Width * bounds.Height),
                        checked(snapshot.Image.PixelWidth * snapshot.Image.PixelHeight),
                        System.Diagnostics.Stopwatch.GetTimestamp() - captureStart);
                    var result = filter(snapshot.Image);
                    var compositeStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    var image = GetImage(result.Image).Image;
                    parent.SaveState();
                    try
                    {
                        // Do not expose the two-pixel capture padding when the filter adds alpha.
                        if (includeTransparent && sourceBounds is Rect clip)
                            parent.ClipToRect(new CGRect(clip.X, clip.Y, clip.Width, clip.Height));
                        parent.ConcatCTM(parent.GetCTM().Invert());
                        // Draw the top-row-first bitmap in CGContext's y-up coordinates.
                        // A second CTM flip mirrors the effect subtree and its glyphs.
                        parent.DrawImage(new CGRect(bounds.X + result.OffsetX + snapshot.OffsetX,
                            bounds.Y + bounds.Height - ((double)result.OffsetY + snapshot.OffsetY) - result.Image.PixelHeight,
                            result.Image.PixelWidth, result.Image.PixelHeight), image);
                    }
                    finally { parent.RestoreState(); }
                    _effectCache.RecordComposite(System.Diagnostics.Stopwatch.GetTimestamp() - compositeStart);
                }
                finally { layer.Dispose(); }
            };
        });
    }
    private static unsafe (DrawingImage Image, int OffsetX, int OffsetY) SnapshotEffectLayer(CGBitmapContext layer, bool includeTransparent)
    {
        var width = (int)layer.Width;
        var height = (int)layer.Height;
        var stride = (int)layer.BytesPerRow;
        if (layer.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics effect layer has no pixel storage.");
        var pixels = new ReadOnlySpan<byte>((void*)layer.Data, checked(stride * height));
        // An alpha bias may create visible pixels even on an entirely empty layer.
        int left = 0, top = 0, right = width, bottom = height;
        if (!includeTransparent)
        {
            left = width; top = height; right = bottom = 0;
            for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (pixels[y * stride + x * 4 + 3] == 0) continue;
                left = Math.Min(left, x); top = Math.Min(top, y);
                right = Math.Max(right, x + 1); bottom = Math.Max(bottom, y + 1);
            }
            if (right == 0) return (DrawingImage.FromRgba32(1, 1, new byte[4]), 0, 0);
        }
        var cropWidth = right - left; var cropHeight = bottom - top;
        var rgba = new byte[checked(cropWidth * cropHeight * 4)];
        for (var y = 0; y < cropHeight; y++)
        for (var x = 0; x < cropWidth; x++)
        {
            var source = (y + top) * stride + (x + left) * 4;
            var target = (y * cropWidth + x) * 4;
            var alpha = pixels[source + 3];
            rgba[target + 3] = alpha;
            if (alpha == 0) continue;
            rgba[target] = (byte)Math.Min(255, (pixels[source] * 255 + alpha / 2) / alpha);
            rgba[target + 1] = (byte)Math.Min(255, (pixels[source + 1] * 255 + alpha / 2) / alpha);
            rgba[target + 2] = (byte)Math.Min(255, (pixels[source + 2] * 255 + alpha / 2) / alpha);
        }
        return (DrawingImage.FromOwnedRgba32(cropWidth, cropHeight, rgba), left, top);
    }
    public void ConcatTransform(DrawingTransform t) => _states.Concat(t, this, static (session, value) =>
        session._context.ConcatCTM(new CGAffineTransform((nfloat)value.M11, (nfloat)value.M12, (nfloat)value.M21, (nfloat)value.M22, (nfloat)value.OffsetX, (nfloat)value.OffsetY)));
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess(); DrawingPathValidation.Fill(path, fillRule);
        AppendPath(path);
        if (fillRule == DrawingFillRule.EvenOdd) _context.EOClip(); else _context.Clip();
    }
    public void ClipRectangle(Rect bounds)
    {
        CheckAccess(); Validate(bounds);
        _context.ClipToRect(ToRect(bounds));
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
        using var nativeColor = NativeColor(color);
        _context.SetFillColor(nativeColor);
        if (fillRule == DrawingFillRule.EvenOdd) _context.EOFillPath(); else _context.FillPath();
    }
    public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        DrawingPathValidation.Fill(path, fillRule);
        Validate(brushBounds, nameof(brushBounds));
        if (brushBounds.IsEmpty) return;
        if (brush is SolidColorBrush solid) { FillPath(path, solid.Color, fillRule); return; }
        _context.SaveState();
        try
        {
            AppendPath(path);
            if (fillRule == DrawingFillRule.EvenOdd) _context.EOClip(); else _context.Clip();
            DrawGradient(brushBounds, brush);
        }
        finally { _context.RestoreState(); }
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
        using var nativeColor = NativeColor(color);
        _context.SetStrokeColor(nativeColor);
        _context.SetLineWidth((nfloat)style.Width);
        var dashes = style.DashPattern.Count == 0 ? Array.Empty<nfloat>() : new nfloat[style.DashPattern.Count];
        for (var i = 0; i < dashes.Length; i++) dashes[i] = (nfloat)style.DashPattern[i];
        _context.SetLineDash((nfloat)style.DashOffset, dashes);
        _context.SetLineJoin(style.Join == DrawingLineJoin.Bevel ? CGLineJoin.Bevel : CGLineJoin.Round);
        _context.SetLineCap(style.Cap == DrawingLineCap.Round ? CGLineCap.Round : style.Cap == DrawingLineCap.Square ? CGLineCap.Square : CGLineCap.Butt);
        _context.StrokePath();
    }
    private void AppendPath(DrawingPath path)
    {
        _context.BeginPath();
        var commands = path.Commands;
        for (var index = 0; index < commands.Count; index++)
        {
            var c = commands[index];
            switch (c.Kind)
            {
                case DrawingPathCommandKind.MoveTo: _context.MoveTo((nfloat)c.P1.X, (nfloat)c.P1.Y); break;
                case DrawingPathCommandKind.LineTo: _context.AddLineToPoint((nfloat)c.P1.X, (nfloat)c.P1.Y); break;
                case DrawingPathCommandKind.CubicTo: _context.AddCurveToPoint((nfloat)c.P1.X, (nfloat)c.P1.Y, (nfloat)c.P2.X, (nfloat)c.P2.Y, (nfloat)c.P3.X, (nfloat)c.P3.Y); break;
                case DrawingPathCommandKind.Close: _context.ClosePath(); break;
            }
        }
    }

    public void FillRectangle(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        using var nativeColor = NativeColor(color);
        _context.SetFillColor(nativeColor);
        _context.FillRect(ToRect(bounds));
    }
    public void FillRectangle(Rect bounds, Brush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        if (brush is SolidColorBrush solid) { FillRectangle(bounds, solid.Color); return; }
        _context.SaveState();
        try { _context.ClipToRect(ToRect(bounds)); DrawGradient(bounds, brush); }
        finally { _context.RestoreState(); }
    }
    public void FillEllipse(Rect bounds, Color color)
    {
        CheckAccess(); Validate(bounds);
        if (bounds.IsEmpty) return;
        using var nativeColor = NativeColor(color);
        _context.SetFillColor(nativeColor);
        _context.FillEllipseInRect(ToRect(bounds));
    }
    public void DrawLine(Point start, Point end, Color color, double width = 1)
    {
        CheckAccess();
        Finite(start.X); Finite(start.Y); Finite(end.X); Finite(end.Y); Finite(width);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        using var nativeColor = NativeColor(color);
        _context.SetStrokeColor(nativeColor);
        _context.SetLineWidth((nfloat)width);
        _context.SetLineDash(0, Array.Empty<nfloat>());
        _context.SetLineCap(CGLineCap.Butt);
        _context.BeginPath();
        _context.MoveTo((nfloat)start.X, (nfloat)start.Y);
        _context.AddLineToPoint((nfloat)end.X, (nfloat)end.Y);
        _context.StrokePath();
    }
    public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null)
    {
        CheckAccess();
        if (text is null) throw new ArgumentNullException(nameof(text));
        Finite(origin.X); Finite(origin.Y);
        if (text.Length == 0) return;
        style ??= new FontDescriptor();

        using var font = CreateFont(style);
        var attributes = new CTStringAttributes
        {
            Font = font,
            ForegroundColorFromContext = true
        };
        if (style.LetterSpacing != 0) attributes.KerningAdjustment = (float)style.LetterSpacing;
        using var attributedText = new NSAttributedString(text, attributes);
        using var line = new CTLine(attributedText);
        line.GetTypographicBounds(out var ascent, out _, out _);
        using var nativeColor = NativeColor(color);

        _context.SaveState();
        try
        {
            _context.SetFillColor(nativeColor);
            // The frame context uses top-left coordinates. CoreText expects a y-up text
            // space, so restore that convention only around this line's baseline.
            _context.TranslateCTM((nfloat)origin.X, (nfloat)(origin.Y + (double)ascent));
            _context.ScaleCTM(1, -1);
            _context.TextPosition = CGPoint.Empty;
            line.Draw(_context);
        }
        finally { _context.RestoreState(); }
    }
    public TextLayout CreateTextLayout(TextLayoutRequest request)
    {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request);
        CheckAccess();
        if (request is null) throw new ArgumentNullException(nameof(request));
        return AppleTextLayout.Create(request, _layoutOwner, _generation);
    }
    public Rect GetCaretBounds(TextLayout layout, int textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(textPosition));
        CheckAccess();
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition textPosition)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, textPosition);
        CheckAccess();
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetCaretBounds(_layoutOwner, _generation, textPosition);
    }
    public int HitTestTextPosition(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition;
        CheckAccess();
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestTextPosition(_layoutOwner, _generation, point);
    }
    public TextHitTestResult HitTestText(TextLayout layout, Point point)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point);
        CheckAccess();
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.HitTestText(_layoutOwner, _generation, point);
    }
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length)
    {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length);
        CheckAccess();
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        return native.GetTextRangeBounds(_layoutOwner, _generation, start, length);
    }
    public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        CheckAccess(); Finite(origin.X); Finite(origin.Y); DrawingTextStroke.Padding(style);
        if (layout is not AppleTextLayout native) throw new ArgumentException("The layout belongs to another text backend.", nameof(layout));
        var customText = BeginTextOptions();
        try { native.Draw(_context, _layoutOwner, _generation, origin, color, style); } finally { if (customText) _context.RestoreState(); }
    }
    bool IRetainedLineTarget.TryDrawLine(TextLayout layout, int index, Point paragraphOrigin, Color color)
    {
        if (layout is not AppleTextLayout native) return false;
        CheckAccess();
        Finite(paragraphOrigin.X);
        Finite(paragraphOrigin.Y);
        var customText = BeginTextOptions();
        try { native.DrawLine(_context, index, paragraphOrigin, color); }
        finally { if (customText) _context.RestoreState(); }
        return true;
    }

    public void DrawTextLayout(TextLayout layout, Point origin, Color color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        CheckAccess();
        if (layout is null) throw new ArgumentNullException(nameof(layout));
        Finite(origin.X); Finite(origin.Y);
        if (layout is not AppleTextLayout native)
            throw new ArgumentException("The text layout was created by a different rendering backend.", nameof(layout));
        var customText = BeginTextOptions();
        try { native.Draw(_context, _layoutOwner, _generation, origin, color); } finally { if (customText) _context.RestoreState(); }
    }
    private static CTFont CreateFont(FontDescriptor style) => AppleTextLayout.CreateFont(style);
    public void DrawImage(DrawingImage image, Rect source, Rect destination)
        => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
    {
        CheckAccess();
        if (image is null) throw new ArgumentNullException(nameof(image));
        var interpolation = ImageInterpolation(sampling);
        image.ValidateSourceRectangle(source);
        Validate(destination, nameof(destination));
        if (source.IsEmpty || destination.IsEmpty) return;
        var scaleX = ImageScale(destination.Width, source.Width);
        var scaleY = ImageScale(destination.Height, source.Height);
        ValidateImageOffset(destination.X, source.X, scaleX);
        ValidateImageOffset(destination.Y, source.Y, scaleY);
        DrawNativeImage(GetImage(image).Image, source, destination, scaleX, scaleY, interpolation);
    }

    internal void DrawRasterFrame(CGImage image)
    {
        CheckAccess();
        var source = new Rect(0, 0, image.Width, image.Height);
        var destination = new Rect(0, 0, image.Width / _scaleX, image.Height / _scaleY);
        DrawNativeImage(image, source, destination, destination.Width / source.Width, destination.Height / source.Height,
            ImageInterpolation(ImageSampling.Linear));
    }

    private void DrawNativeImage(CGImage image, Rect source, Rect destination,
        double scaleX, double scaleY, CGInterpolationQuality interpolation)
    {
        _context.SaveState();
        try
        {
            _context.InterpolationQuality = interpolation;
            _context.ClipToRect(ToRect(destination));
            _context.TranslateCTM((nfloat)destination.X, (nfloat)destination.Y);
            _context.ScaleCTM((nfloat)scaleX, (nfloat)scaleY);
            _context.TranslateCTM((nfloat)(-source.X), (nfloat)(-source.Y));
            // CGImage rows need their own flip inside our top-left drawing coordinates.
            _context.TranslateCTM(0, image.Height);
            _context.ScaleCTM(1, -1);
            _context.DrawImage(new CGRect(0, 0, image.Width, image.Height), image);
        }
        finally { _context.RestoreState(); }
    }
    public void FillRectangle(Rect bounds, DrawingImageBrush brush)
    {
        CheckAccess();
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(bounds);
        if (bounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, bounds, nameof(bounds));

        _context.SaveState();
        try
        {
            _context.ClipToRect(ToRect(bounds));
            DrawImageBrushTiles(brush, tiles);
        }
        finally { _context.RestoreState(); }
    }
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        CheckAccess();
        DrawingPathValidation.Fill(path, fillRule);
        if (brush is null) throw new ArgumentNullException(nameof(brush));
        Validate(brushBounds, nameof(brushBounds));
        if (path.Commands.Count == 0 || brushBounds.IsEmpty) return;
        var tiles = ValidateImageBrushTiles(brush, brushBounds, nameof(brushBounds));

        _context.SaveState();
        try
        {
            AppendPath(path);
            if (fillRule == DrawingFillRule.EvenOdd) _context.EOClip(); else _context.Clip();
            _context.ClipToRect(ToRect(brushBounds));
            DrawImageBrushTiles(brush, tiles);
        }
        finally { _context.RestoreState(); }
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
            _context.SaveState();
            try
            {
                _context.InterpolationQuality = ImageInterpolation(brush.Sampling);
                _context.ClipToRect(ToRect(tile.Destination));
                _context.TranslateCTM(
                    (nfloat)(tile.Destination.X + (tile.FlipX ? tile.Destination.Width : 0)),
                    (nfloat)(tile.Destination.Y + (tile.FlipY ? tile.Destination.Height : 0)));
                _context.ScaleCTM(
                    (nfloat)((tile.FlipX ? -1d : 1d) * tile.Destination.Width / tile.Source.Width),
                    (nfloat)((tile.FlipY ? -1d : 1d) * tile.Destination.Height / tile.Source.Height));
                _context.TranslateCTM((nfloat)(-tile.Source.X), (nfloat)(-tile.Source.Y));
                // CGImage rows need their own flip inside our top-left drawing coordinates.
                _context.TranslateCTM(0, brush.Image.PixelHeight);
                _context.ScaleCTM(1, -1);
                _context.DrawImage(new CGRect(0, 0, brush.Image.PixelWidth, brush.Image.PixelHeight), native.Image);
            }
            finally { _context.RestoreState(); }
        }
    }
    private static CGInterpolationQuality ImageInterpolation(ImageSampling sampling)
        => sampling switch
        {
            ImageSampling.Linear => CGInterpolationQuality.Medium,
            ImageSampling.Nearest => CGInterpolationQuality.None,
            ImageSampling.HighQuality => CGInterpolationQuality.High,
            _ => throw new ArgumentOutOfRangeException(nameof(sampling))
        };
    private static double ImageScale(
        double destinationLength,
        double sourceLength,
        string parameterName = "destination")
    {
        var scale = destinationLength / sourceLength;
        if (!double.IsFinite(scale))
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
        if (!double.IsFinite(destinationStart - sourceStart * scale))
            throw new ArgumentOutOfRangeException(parameterName,
                "The source-to-destination image transform is outside the supported numeric range.");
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
        private readonly CGBitmapContext _context;
        public CGImage Image { get; }
        public unsafe CachedImage(DrawingImage image)
        {
            var stride = checked(image.PixelWidth * 4);
            var rgba = image.PixelsForReadOnlyUse;
            using var colorSpace = CGColorSpace.CreateSrgb();
            _context = new CGBitmapContext(IntPtr.Zero, image.PixelWidth, image.PixelHeight, 8, stride, colorSpace, CGImageAlphaInfo.PremultipliedLast);
            try
            {
                if (_context.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics did not allocate image storage.");
                var pixels = new Span<byte>((void*)_context.Data, rgba.Length);
                for (var i = 0; i < pixels.Length; i += 4)
                {
                    var alpha = rgba[i + 3];
                    pixels[i] = Premultiply(rgba[i], alpha);
                    pixels[i + 1] = Premultiply(rgba[i + 1], alpha);
                    pixels[i + 2] = Premultiply(rgba[i + 2], alpha);
                    pixels[i + 3] = alpha;
                }
                Image = _context.ToImage() ?? throw new InvalidOperationException("CoreGraphics failed to create an image.");
            }
            catch { _context.Dispose(); throw; }
        }
        public void Dispose()
        {
            DrawingSessionCleanup.Run(Image.Dispose, _context.Dispose);
        }
        private static byte Premultiply(byte component, byte alpha) => (byte)((component * alpha + 127) / 255);
    }
    private static CGColor NativeColor(Color c)
        => CGColor.CreateSrgb((nfloat)(c.R / 255d), (nfloat)(c.G / 255d), (nfloat)(c.B / 255d), (nfloat)(c.A / 255d))
            ?? throw new InvalidOperationException("CoreGraphics could not create an sRGB color.");
    private unsafe void DrawLinearGradient(Rect bounds, LinearGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, bounds.Size); // standard SpreadMethod
        using var colorSpace = CGColorSpace.CreateSrgb();
        using var function = new CGFunction(new nfloat[] { 0, 1 }, new nfloat[] { 0, 1, 0, 1, 0, 1, 0, 1 },
            (input, output) => EvaluateGradient(input, output, gradient.GradientStops));
        var axis = LinearGradientAxis.Resolve(bounds, gradient);
        var start = new CGPoint(axis.Start.X, axis.Start.Y);
        var end = new CGPoint(axis.End.X, axis.End.Y);
        using var shading = CGShading.CreateAxial(colorSpace, start, end, function, true, true)
            ?? throw new InvalidOperationException("CoreGraphics could not create an axial shading.");
        _context.DrawShading(shading);
    }
    private void DrawGradient(Rect bounds, Brush brush)
    {
        switch (brush)
        {
            case LinearGradientBrush linear:
                DrawLinearGradient(bounds, linear);
                break;
            case RadialGradientBrush radial:
                DrawRadialGradient(bounds, radial);
                break;
            default:
                throw new NotSupportedException($"macOS immediate drawing does not support {brush.GetType().Name}.");
        }
    }
    private unsafe void DrawRadialGradient(Rect bounds, RadialGradientBrush gradient)
    {
        gradient = MicroSugar.Mxui.Media.GradientSpread.Normalize(gradient, bounds.Size);
        var projection = RadialGradientProjection.Project(gradient, new Size(bounds.Width, bounds.Height));
        if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0)
            throw new ArgumentOutOfRangeException(nameof(bounds));

        var normalizedOriginX = (projection.OriginPx.X - projection.CenterPx.X) / projection.RadiusXPx;
        var normalizedOriginY = (projection.OriginPx.Y - projection.CenterPx.Y) / projection.RadiusYPx;
        if (normalizedOriginX * normalizedOriginX + normalizedOriginY * normalizedOriginY >= 1d)
            throw new NotSupportedException("macOS immediate drawing requires a radial gradient Origin strictly inside its ellipse.");

        using var colorSpace = CGColorSpace.CreateSrgb();
        using var function = new CGFunction(new nfloat[] { 0, 1 }, new nfloat[] { 0, 1, 0, 1, 0, 1, 0, 1 },
            (input, output) => EvaluateGradient(input, output, projection.GradientStops));
        using var shading = CGShading.CreateRadial(
            colorSpace,
            new CGPoint(normalizedOriginX, normalizedOriginY), (nfloat)0,
            new CGPoint(0, 0), (nfloat)1,
            function, true, true)
            ?? throw new InvalidOperationException("CoreGraphics could not create a radial shading.");

        _context.TranslateCTM(
            (nfloat)(bounds.X + projection.CenterPx.X),
            (nfloat)(bounds.Y + projection.CenterPx.Y));
        _context.ScaleCTM((nfloat)projection.RadiusXPx, (nfloat)projection.RadiusYPx);
        _context.DrawShading(shading);
    }
    private static unsafe void EvaluateGradient(nfloat* input, nfloat* output, IReadOnlyList<GradientStop> stops)
    {
        var color = LinearGradientSampler.Sample(stops, input[0]);
        output[0] = (nfloat)(color.R / 255d);
        output[1] = (nfloat)(color.G / 255d);
        output[2] = (nfloat)(color.B / 255d);
        output[3] = (nfloat)(color.A / 255d);
    }
    private static CGRect ToRect(Rect r) => new(r.X, r.Y, r.Width, r.Height);
    private static void Validate(Rect bounds, string parameterName = "bounds")
    {
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height) ||
            !double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Bottom) ||
            bounds.Width < 0 || bounds.Height < 0)
            throw new ArgumentOutOfRangeException(parameterName);
    }
    private static void Finite(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
    }
    private static void CheckThread()
    {
        if (!NSThread.IsMain) throw new InvalidOperationException("Drawing must run on the AppKit main thread.");
    }
    private void CheckAccess()
    {
        CheckThread();
        if (_disposed) throw new ObjectDisposedException(nameof(MacOSDrawingSession));
    }
    internal byte[] CopySnapshotPixels()
    {
        CheckAccess();
        var pixels = new byte[checked(_pixelWidth * _pixelHeight * 4)];
        if (_rootContext.Data == IntPtr.Zero) throw new InvalidOperationException("CoreGraphics has no pixel storage.");
        System.Runtime.InteropServices.Marshal.Copy(_rootContext.Data, pixels, 0, pixels.Length);
        return pixels;
    }
    public void Abort() => Finish(publish: false);
    public void Dispose() => Finish(publish: true);

    private void Finish(bool publish)
    {
        CheckThread();
        if (_disposed) return;
        _disposed = true;
        CGImage? frame = null;
        DrawingSessionCleanup.Run(
            () =>
            {
                _states.Close();
                if (!publish) return;
                using (RenderPerformanceDiagnostics.Begin("macOS.Software.BitmapSnapshot", nameof(MacOSDrawingSession)))
                    frame = SnapshotFrame();
                _publish(frame);
            },
            () => frame?.Dispose(),
            () => DrawingSessionCleanup.DisposeAll(_images.Values),
            () => _images.Clear(),
            () => { if (_ownsImageCache) _imageCache.Dispose(); },
            _rootContext.Dispose,
            () => _frameProvider?.Dispose(),
            _onDisposed);
    }

    private CGImage SnapshotFrame()
    {
        if (_frameProvider is null)
            return _rootContext.ToImage() ?? throw new InvalidOperationException("CoreGraphics failed to create the frame image.");
        _rootContext.Flush();
        using var colorSpace = CGColorSpace.CreateSrgb();
        return new CGImage(_pixelWidth, _pixelHeight, 8, 32, checked(_pixelWidth * 4), colorSpace,
            CGImageAlphaInfo.PremultipliedLast, _frameProvider, null, true, CGColorRenderingIntent.Default);
    }
}
