#if MXUI_METAL_IOS
using AppleTextLayout = MicroSugar.Mxui.iOS.Rendering.AppleTextLayout;
#else
using AppleTextLayout = MicroSugar.Mxui.macOS.Rendering.AppleTextLayout;
#endif
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;

using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

internal sealed unsafe partial class MetalDrawingSession : IDrawingSession, IAbortableDrawingSession,
    IPathClipDrawingContext, IStyledStrokeDrawingContext, IRoundedRectangleDrawingContext,
    IImageSamplingDrawingContext, IImageBrushDrawingContext, IBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, ITextMaskDrawingContext,
    IMultilineTextGeometryContext, IFontCoverage, IBoundedOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext, IExternalImageDrawingContext, Composition.IAdvancedColorDrawingContext
{
    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int scalar, out ushort glyph)
    {
        Check();
        return AppleTextLayout.GetGlyph(face, scalar, out glyph);
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor face, int scalar, out FontMatch? match,
        System.Globalization.CultureInfo? culture)
    {
        Check();
        return AppleTextLayout.Match(face, scalar, out match, culture);
    }

    public Composition.GpuColorSpace WorkingColorSpace => _device.ExtendedColor ? Composition.GpuColorSpace.ExtendedLinearSrgb : Composition.GpuColorSpace.Srgb;
    public bool DrawExternalImage(IExternalDrawingImage source, Rect crop, Rect destination)
    {
        Check(); var feature = source.GetFeature<IExternalMetalImageSource>() ?? throw new NotSupportedException("A Metal video texture is required.");
        if (crop != new Rect(0, 0, source.PixelWidth, source.PixelHeight)) throw new NotSupportedException("Metal video subregions must be clipped through the drawing context.");
        var color = source.GetFeature<Composition.IExternalImageColorSource>();
        var linear = color?.ColorSpace == Composition.GpuColorSpace.ExtendedLinearSrgb;
        if (color is not null && color.ColorSpace != Composition.GpuColorSpace.Srgb && (!linear || !_device.ExtendedColor)) throw new NotSupportedException("The Metal media color profile requires an explicitly selected FP16 EDR consumer; no SDR conversion is implicit.");
        var lease = feature.Acquire(_device.Device.Handle);
        IMTLTexture texture;
        try
        {
            (lease as IExternalMetalImageSynchronization)?.PrepareForQueue(_device.Queue.Handle);
            texture = ObjCRuntime.Runtime.GetINativeObject<IMTLTexture>(lease.NativeTexture, false) ?? throw new NotSupportedException("The video Metal texture is unavailable.");
            if (linear && (color!.PixelFormat != Composition.GpuPixelFormat.Rgba16Float || texture.PixelFormat != MTLPixelFormat.RGBA16Float)) throw new NotSupportedException("The producer did not provide the declared FP16 media texture.");
            if (!linear && texture.PixelFormat == MTLPixelFormat.RGBA16Float) throw new NotSupportedException("A high-precision external image must declare its actual color profile.");
        }
        catch { lease.Dispose(); throw; }
        // Decoder buffers must outlive GPU sampling, including an aborted frame.
        Frame.ObserveSubmission(submitted => { if (submitted) { try { lease.RetireAfterQueue(_device.Queue.Handle); } finally { lease.Dispose(); } } else lease.Dispose(); });
        ImportTriangle(new MetalDrawingBackend.Texture(texture, source.PixelWidth, source.PixelHeight, linear: linear), destination); return true;
    }
    private readonly MetalDrawingBackend _device;
    private readonly RenderSurfaceInfo _info;
    private readonly DrawingGlyphStrokeRasterizer _text;
    private readonly object _layoutOwner;
    private readonly DrawingStateStack _states;
    private readonly List<MetalDrawingBackend.Target> _masks = new();
    private readonly HashSet<MetalDrawingBackend.Target> _layers = new();
    private MetalDrawingBackend.Target? _target;
    private readonly record struct State(DrawingTransform Matrix, Rect Clip, MetalDrawingBackend.Target? Mask, bool HostClipOnly = true);
    private static readonly int[] QuadCorners = [0, 1, 2, 2, 1, 3];
    private State _state;
    private bool _disposed, _aborted;
    public IDrawingContext Context { get { Check(); return this; } }
    private IMTLDepthStencilState? _stencilTest;
    private readonly MetalDrawingFrame _frame;
    private MetalDrawingFrame Frame => _frame;
    internal MetalDrawingSession(MetalDrawingBackend device, RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object owner)
    {
        _device = device; _info = info; _text = DrawingGlyphStrokeRasterizer.Wrap(text); _layoutOwner = owner; _frame = device.Frame!;
        _states = new(Check); _target = device.Root;
        _state = new(DrawingTransform.Scaling(info.ScaleX, info.ScaleY), new(0, 0, info.PixelWidth, info.PixelHeight), null);
        if (!Frame.Replay) ClearTarget();
    }
    private void Check() { _device.Check(); ObjectDisposedException.ThrowIf(_disposed, this); }
    private Rect Bind() => _target?.Bounds ?? new Rect(0, 0, _info.PixelWidth, _info.PixelHeight);
    private void ClearTarget()
    {
        using var encoder = Frame.Encoder(_target, clear: true); encoder.EndEncoding();
    }
    internal void Flush()
    {
        Check(); var count = _device.VertexCount; if (count == 0) return;
        var rect = Bind(); var u = _device.Uniforms;
        u[0] = F(rect.Width); u[1] = F(rect.Height); u[2] = F(rect.X); u[3] = F(rect.Y);
        var mask = _device.BatchMask; u[4] = mask is null ? 0 : 1;
        if (mask is not null) { u[5] = F(mask.Bounds.X); u[6] = F(mask.Bounds.Y); u[7] = F(mask.Bounds.Width); u[8] = F(mask.Bounds.Height); }
        var texture = _device.BatchTexture ?? _device.White; var maskTexture = mask?.Texture ?? _device.White;
        u[340] = _device.ExtendedColor ? 1 : 0; u[341] = texture.LinearColor ? 1 : 0;
        var buffer = Frame.Upload(_device.Vertices, count * MetalDrawingBackend.Stride);
        var encoder = Frame.BatchEncoder(_target);
        var pipeline = _target?.Texture.IsCoverage == true ? _device.CoverageDrawing
            : _compositePipeline ?? (_target is null ? _device.Presentation : _device.Drawing);
        encoder.SetRenderPipelineState(pipeline);
        if (_target is not null) encoder.SetDepthStencilState(_stencilTest ?? _device.Keep);
        encoder.SetStencilReferenceValue(0); encoder.SetCullMode(MTLCullMode.None);
        encoder.SetVertexBuffer(buffer, 0, 0); Frame.Uniforms(encoder, u);
        Frame.Use(texture); Frame.Use(maskTexture);
        encoder.SetFragmentTexture(texture.Native, 0); encoder.SetFragmentTexture(maskTexture.Native, 1);
        encoder.SetFragmentSamplerState(_device.Nearest ? _device.Point : _device.Linear, 0);
        encoder.SetFragmentSamplerState(_device.Linear, 1);
        encoder.DrawPrimitives(MTLPrimitiveType.Triangle, 0, (nuint)count); _device.DrawCalls++;
        _device.VertexCount = 0;
    }
    private static float F(double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > float.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        return (float)value;
    }
    private static void Bounds(Rect bounds)
    {
        if (bounds.Width < 0 || bounds.Height < 0) throw new ArgumentOutOfRangeException(nameof(bounds));
        F(bounds.X); F(bounds.Y); F(bounds.Width); F(bounds.Height); F(bounds.Right); F(bounds.Bottom);
    }
    private static Rect Intersection(Rect a, Rect b)
        => new(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(0, Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X)), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y)));
    private static Rect Map(DrawingTransform m, Rect r)
    {
        var a = m.TransformPoint(new(r.X, r.Y)); var b = m.TransformPoint(new(r.Right, r.Y));
        var c = m.TransformPoint(new(r.X, r.Bottom)); var d = m.TransformPoint(new(r.Right, r.Bottom));
        var left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        return new(left, top, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top);
    }
    private void Quad(Rect rect, Color color, int kind = 0, double radius = 0, double stroke = 0,
        MetalDrawingBackend.Texture? texture = null, Rect? uvRect = null, bool flipX = false, bool flipY = false,
        DrawingTransform? transform = null)
    {
        Check(); Bounds(rect); if (rect.IsEmpty || _state.Clip.IsEmpty) return;
        if (_device.BatchMask != _state.Mask || texture is not null && texture != _device.BatchTexture)
        { Flush(); _device.BatchMask = _state.Mask; if (texture is not null) _device.BatchTexture = texture; }
        if (_device.VertexCount + 6 > MetalDrawingBackend.MaximumVertices) Flush();
        var uv = uvRect ?? new Rect(0, 0, 1, 1); var matrix = transform ?? _state.Matrix; var clip = _state.Clip;
        var padding = kind == 4 ? stroke / 2 + 1 / Math.Max(_info.ScaleX, _info.ScaleY) : 0;
        foreach (var corner in QuadCorners)
        {
            var right = (corner & 1) != 0; var bottom = (corner & 2) != 0;
            var x = right ? rect.Width + padding : -padding; var y = bottom ? rect.Height + padding : -padding;
            var world = matrix.TransformPoint(new(rect.X + x, rect.Y + y)); var i = _device.VertexCount++ * MetalDrawingBackend.Stride; var a = _device.Vertices;
            a[i++] = F(world.X); a[i++] = F(world.Y); a[i++] = F(kind == 3 ? rect.X + x : x); a[i++] = F(kind == 3 ? rect.Y + y : y);
            a[i++] = F(rect.Width); a[i++] = F(rect.Height); a[i++] = F(radius); a[i++] = F(stroke);
            a[i++] = color.R / 255f; a[i++] = color.G / 255f; a[i++] = color.B / 255f; a[i++] = color.A / 255f;
            a[i++] = F(right != flipX ? uv.Right : uv.X); a[i++] = F(bottom != flipY ? uv.Bottom : uv.Y);
            a[i++] = F(clip.X); a[i++] = F(clip.Y); a[i++] = F(clip.Right); a[i++] = F(clip.Bottom); a[i++] = kind;
        }
    }
    public IDrawingState Save() => _states.Save(this,
        static session => (State: session._state, MaskCount: session._masks.Count),
        static (session, saved) => session.Restore(saved.State, saved.MaskCount));

    private void Restore(State state, int maskCount)
    {
        if (_masks.Count == maskCount)
        {
            _state = state;
            return;
        }

        try
        {
            // Encode the final samples before returning a mask to the ordered
            // target pool. Masks owned by enclosing states stay live.
            if (!_aborted) Flush();
        }
        finally
        {
            _state = state;
            _device.BatchMask = null;
            for (var i = _masks.Count - 1; i >= maskCount; i--)
                _device.ReleaseTarget(_masks[i]);
            _masks.RemoveRange(maskCount, _masks.Count - maskCount);
        }
    }
    public void ConcatTransform(DrawingTransform transform)
        => _states.Concat(transform, this, static (s, value) => s._state = s._state with { Matrix = s._state.Matrix.Concat(value) });
    public void ClipRectangle(Rect rect)
    {
        Check(); Bounds(rect);
        if (_state.Matrix.M12 == 0 && _state.Matrix.M21 == 0)
        {
            var clip = Intersection(_state.Clip, Map(_state.Matrix, rect));
            // DrawingScene repeats the surface clip at its root. An idempotent
            // clip must not start cutting off the source of an offscreen shadow.
            _state = _state with { Clip = clip, HostClipOnly = _state.HostClipOnly && clip == _state.Clip };
        }
        else if (rect.IsEmpty) _state = _state with { Clip = new(0, 0, 0, 0), HostClipOnly = false };
        else ClipPath(new DrawingPathBuilder().AddRectangle(rect).Build());
    }
    public void FillRectangle(Rect bounds, Color color) => Quad(bounds, color);
    public void FillEllipse(Rect bounds, Color color) => Quad(bounds, color, 1);
    public void DrawLine(Point start, Point end, Color color, double width = 1)
    {
        Check(); if (!double.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        F(start.X); F(start.Y); F(end.X); F(end.Y);
        var dx = end.X - start.X; var dy = end.Y - start.Y; var length = Math.Sqrt(dx * dx + dy * dy); F(length);
        if (length == 0) return;
        Quad(new(0, -width / 2, length, width), color, transform: _state.Matrix.Concat(new(dx / length, dy / length, -dy / length, dx / length, start.X, start.Y)));
    }
    public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        => FillPath(DrawingPath.FromPath(path), color, fillRule);
    public void FillPath(DrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        Check(); DrawingPathValidation.Fill(path, fillRule);
        if (path.Bounds is Rect rect && !rect.IsEmpty) Stencil(path, fillRule, () => Quad(rect, color, 5));
    }
    public void StrokePath(IDrawingPath path, Color color, double width = 1)
        => StrokePath(DrawingPath.FromPath(path), color, new DrawingStrokeStyle(width));
    public void StrokePath(DrawingPath path, Color color, DrawingStrokeStyle style)
    {
        Check(); DrawingPathValidation.Stroke(path, style);
        var scale = Math.Max(Math.Sqrt(_state.Matrix.M11 * _state.Matrix.M11 + _state.Matrix.M12 * _state.Matrix.M12),
            Math.Sqrt(_state.Matrix.M21 * _state.Matrix.M21 + _state.Matrix.M22 * _state.Matrix.M22));
        FillPath(path.StrokeToFillPath(style, .125 / Math.Max(scale, .001)), color);
    }
    private void Stencil(DrawingPath path, DrawingFillRule rule, Action paint)
    {
        Flush();
        var m = _state.Matrix; var scale = Math.Max(Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12), Math.Sqrt(m.M21 * m.M21 + m.M22 * m.M22));
        var (figures, count) = _device.StencilShapes.Get(path, .125 / Math.Max(scale, .001));
        if (count == 0) return;
        // Flush has finished using the CPU vertex scratch. Upload the stencil
        // fan before emitting any more quads into the same scratch.
        var triangles = count <= _device.Vertices.Length ? _device.Vertices : new float[count];
        var offset = 0;
        foreach (var figure in figures) for (var i = 1; i + 1 < figure.Points.Count; i++)
        {
            Add(figure.Points[0]); Add(figure.Points[i]); Add(figure.Points[i + 1]);
        }
        void Add(Point p)
        {
            var world = m.TransformPoint(p);
            triangles[offset++] = F(world.X);
            triangles[offset++] = F(world.Y);
        }
        var rect = Bind();
        var buffer = Frame.Upload(triangles, count);
        // The color batches following the stencil write can use the same pass.
        var encoder = Frame.BatchEncoder(_target, clearStencil: true);
        encoder.SetRenderPipelineState(_target?.Texture.IsCoverage == true ? _device.CoverageStencil : _device.Stencil);
        encoder.SetDepthStencilState(rule == DrawingFillRule.EvenOdd ? _device.EvenOdd : _device.NonZero);
        encoder.SetStencilReferenceValue(0); encoder.SetCullMode(MTLCullMode.None);
        encoder.SetVertexBuffer(buffer, 0, 0);
        Frame.Uniforms(encoder, [F(rect.Width), F(rect.Height), F(rect.X), F(rect.Y)], fragment: false);
        encoder.DrawPrimitives(MTLPrimitiveType.Triangle, 0, (nuint)(count / 2)); _device.DrawCalls++;
        _stencilTest = rule == DrawingFillRule.EvenOdd ? _device.TestParity : _device.TestWinding;
        try { paint(); Flush(); } finally { _stencilTest = null; }
    }

    public DrawingPaintMask PushTextMask(TextLayout layout,Point origin,Rect bounds)
    {
        Check(); Bounds(bounds); _=GetCaretBounds(layout,0);
        var restore=Save();
        try
        {
            Flush(); var oldTarget=_target; var state=_state;
            var capture=Intersection(Intersection(state.Clip,_target!.Bounds),Map(state.Matrix,bounds));
            if(capture.IsEmpty){_state=state with {Clip=capture,HostClipOnly=false};return new(this,restore);}
            if(capture.Width*capture.Height>4*1024*1024)throw new InvalidOperationException("Text paint mask exceeds its 4-megapixel budget.");
            var target=_device.CreateTarget(PixelBounds(capture), coverage: true); _masks.Add(target); _target=target;
            try {ClearTarget();DrawingTextCoverage.Draw(this,layout,origin);Flush();}
            finally {_target=oldTarget;_state=state;Bind();}
            _state=state with {Mask=target,HostClipOnly=false};_device.BatchMask=null;
            return new(this,restore);
        }
        catch {restore.Dispose();throw;}
    }
    public void ClipPath(DrawingPath path, DrawingFillRule fillRule = DrawingFillRule.NonZero)
    {
        Check(); DrawingPathValidation.Fill(path, fillRule); Flush();
        if (_state.Clip.IsEmpty || path.Bounds is null) { _state = _state with { Clip = new(0, 0, 0, 0) }; return; }
        var oldTarget = _target; var state = _state;
        var capture = Intersection(Intersection(_state.Clip, _target!.Bounds), Map(_state.Matrix, path.Bounds.Value));
        if (capture.IsEmpty) { _state = state with { Clip = capture, HostClipOnly = false }; return; }
        var target = _device.CreateTarget(PixelBounds(capture), coverage: true); _masks.Add(target); _target = target;
        try { ClearTarget(); FillPath(path, new Color(255, 255, 255, 255), fillRule); Flush(); }
        finally { _target = oldTarget; _state = state; Bind(); }
        _state = state with { Mask = target, HostClipOnly = false }; _device.BatchMask = null;
    }
    private static Rect PixelBounds(Rect bounds)
    {
        var x = Math.Floor(bounds.X); var y = Math.Floor(bounds.Y);
        return new(x, y, Math.Max(1, Math.Ceiling(bounds.Right) - x), Math.Max(1, Math.Ceiling(bounds.Bottom) - y));
    }
    public bool TryFillRoundedRectangle(Rect bounds, CornerRadius corners, Brush brush)
    {
        Check(); if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius) || brush is not SolidColorBrush solid) return false;
        Quad(bounds, solid.Color, radius: radius); return true;
    }
    public bool TryStrokeRoundedRectangle(Rect bounds, CornerRadius corners, Color color, double width)
    {
        Check(); if (!DrawingRoundedRectangle.TryResolveUniform(bounds, corners, out var radius)) return false;
        if (!double.IsFinite(width) || width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        Quad(bounds, color, 4, radius, width); return true;
    }
    public void DrawImage(DrawingImage image, Rect source, Rect destination) => DrawImage(image, source, destination, ImageSampling.Linear);
    public void DrawImage(DrawingImage image, Rect source, Rect destination, ImageSampling sampling)
        => Image(image, source, destination, sampling, false, false);
    private void Image(DrawingImage image, Rect source, Rect destination, ImageSampling sampling, bool flipX, bool flipY)
    {
        Check(); ArgumentNullException.ThrowIfNull(image); image.ValidateSourceRectangle(source); Bounds(destination);
        if (sampling is not (ImageSampling.Linear or ImageSampling.Nearest or ImageSampling.HighQuality)) throw new ArgumentOutOfRangeException(nameof(sampling));
        if (source.IsEmpty || destination.IsEmpty) return;
        var texture = _device.Image(image); Flush(); _device.Nearest = sampling == ImageSampling.Nearest;
        Quad(destination, new Color(255, 255, 255, 255), 2, texture: texture, uvRect: new(source.X / image.PixelWidth, source.Y / image.PixelHeight, source.Width / image.PixelWidth, source.Height / image.PixelHeight), flipX: flipX, flipY: flipY); Flush(); _device.Nearest = false;
    }
    public void FillRectangle(Rect bounds, DrawingImageBrush brush) => FillImageBrush(null, bounds, brush, DrawingFillRule.NonZero);
    public void FillPath(DrawingPath path, Rect brushBounds, DrawingImageBrush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        => FillImageBrush(path, brushBounds, brush, fillRule);
    private void FillImageBrush(DrawingPath? path, Rect bounds, DrawingImageBrush brush, DrawingFillRule rule)
    {
        Check(); ArgumentNullException.ThrowIfNull(brush); Bounds(bounds);
        if (path is not null) DrawingPathValidation.Fill(path, rule);
        using var state = Save(); ClipRectangle(bounds); if (path is not null) ClipPath(path, rule);
        foreach (var tile in DrawingImageBrushProjection.EnumerateTiles(brush, bounds))
            Image(brush.Image, tile.Source, tile.Destination, brush.Sampling, tile.FlipX, tile.FlipY);
    }
    public TextLayout CreateTextLayout(TextLayoutRequest request) {
        if (AdvancedTextLayout.RequiresComposition(request)) return AdvancedTextLayout.Create(this, request); Check(); return _text.Create(request, _layoutOwner, _info.Generation); }
    public void DrawText(string text, Point origin, Color color, FontDescriptor? style = null)
    { using var layout = CreateTextLayout(new(text, style)); DrawTextLayout(layout, origin, color); }
    public void StrokeTextLayout(TextLayout layout, Point origin, Color color, DrawingStrokeStyle style)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Stroke(this, origin, color, style); return; }
        var pad = DrawingTextStroke.Padding(style);
        var stroke = ((DrawingGlyphStrokeRasterizer)_text).Stroke(layout, style);
        DrawTextLayout(stroke, new Point(origin.X - pad, origin.Y - pad), color);
    }
    internal const int GlyphTileSize = 1024;

    public void DrawTextLayout(TextLayout layout, Point origin, Color color)
    {
        if (layout is AdvancedTextLayout advanced) { advanced.Draw(this, origin, color); return; }
        Check(); ArgumentNullException.ThrowIfNull(layout);
        F(origin.X); F(origin.Y);
        // Validate backend, owner/generation and disposal even when its bitmap is cached.
        if (layout.IsDisposed) throw new ObjectDisposedException(nameof(layout));
        DrawingGlyphLayoutValidation.Validate(_text, layout, _layoutOwner, _info.Generation);
        var size = layout.Metrics.Size; if (size.Width <= 0 || size.Height <= 0) return;
        origin = DrawingGlyphBitmapPlacement.Fit(origin, _state.Matrix, _info.ScaleX, _info.ScaleY);
        var raster = DrawingGlyphBitmapPlacement.RasterScale(_state.Matrix, _info.ScaleX, _info.ScaleY);
        var width = GlyphTileSize / raster.X; var height = GlyphTileSize / raster.Y;
        // Select visible tiles before iterating, including rotated or mirrored text.
        var localClip = Map(_state.Matrix.Inverse(), _state.Clip);
        var visible = Intersection(new(0, 0, size.Width, size.Height), new(localClip.X - origin.X, localClip.Y - origin.Y, localClip.Width, localClip.Height));
        if (visible.IsEmpty) return;
        var firstX = Math.Floor(visible.X / width); var lastX = Math.Ceiling(visible.Right / width);
        var firstY = Math.Floor(visible.Y / height); var lastY = Math.Ceiling(visible.Bottom / height);
        if ((lastX - firstX) * (lastY - firstY) > 1024) throw new InvalidOperationException("Visible glyph tile budget exceeded.");
        var foreground = _text.GetRasterForeground(layout, color);
        var tint = foreground is null ? color : new Color(color.A, 255, 255, 255);
        for (var row = firstY; row < lastY; row++) for (var column = firstX; column < lastX; column++)
        {
            var x = column * width; var y = row * height;
            var region = new Rect(x, y, Math.Min(width, size.Width - x), Math.Min(height, size.Height - y));
            var tileWidth = Math.Ceiling(Math.Min(GlyphTileSize, region.Width * raster.X)) / raster.X;
            var tileHeight = Math.Ceiling(Math.Min(GlyphTileSize, region.Height * raster.Y)) / raster.Y;
            var destination = new Rect(origin.X + x, origin.Y + y, tileWidth, tileHeight);
            if (Intersection(Map(_state.Matrix, destination), _state.Clip).IsEmpty) continue;
            var texture = _device.Glyphs(layout, region, raster.X, raster.Y, _text, foreground, _layoutOwner, _info.Generation);
            // Rasterizers ceil the physical extent; preserve the full rasterized tile at its
            // native 1:1 physical pitch so fractional-height bottom/right rows are not dropped.
            Quad(destination, tint, foreground is null ? 7 : 2, texture: texture, uvRect: new Rect(0, 0,
                Math.Min(1d, tileWidth * raster.X / texture.Width),
                Math.Min(1d, tileHeight * raster.Y / texture.Height)));
        }
    }
    public Rect GetCaretBounds(TextLayout layout, int position) {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, new TextCaretPosition(position)); Check(); return _text.GetCaretBounds(layout, position, _layoutOwner, _info.Generation); }
    public Rect GetCaretBounds(TextLayout layout, TextCaretPosition position) {
        if (layout is AdvancedTextLayout advanced) return advanced.GetCaretBounds(this, position); Check(); return ((_text as IMultilineDrawingGlyphRasterizer) ?? throw new NotSupportedException("The glyph provider has no multiline geometry.")).GetCaretBounds(layout, position, _layoutOwner, _info.Generation); }
    public int HitTestTextPosition(TextLayout layout, Point point) {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point).Position.TextPosition; Check(); return _text.HitTestTextPosition(layout, point, _layoutOwner, _info.Generation); }
    public TextHitTestResult HitTestText(TextLayout layout, Point point) {
        if (layout is AdvancedTextLayout advanced) return advanced.HitTestText(this, point); Check(); return ((_text as IMultilineDrawingGlyphRasterizer) ?? throw new NotSupportedException("The glyph provider has no multiline geometry.")).HitTestText(layout, point, _layoutOwner, _info.Generation); }
    public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length) {
        if (layout is AdvancedTextLayout advanced) return advanced.GetTextRangeBounds(this, start, length); Check(); return _text.GetTextRangeBounds(layout, start, length, _layoutOwner, _info.Generation); }
    public void Abort()
    {
        Frame.Publication.Abort(); if (_disposed) return; Check(); _aborted = true; _device.VertexCount = 0; Dispose();
    }
    public void Dispose()
    {
        if (_disposed) return; Check();
        DrawingSessionCleanup.Run(() =>
        {
            try { _states.Close(); } catch { _aborted = true; Frame.Publication.Abort(); throw; }
        }, () =>
        {
            if (_aborted) { _device.VertexCount = 0; return; }
            Flush(); _target = null;
            _state = new(DrawingTransform.Identity, new(0, 0, _info.PixelWidth, _info.PixelHeight), null);
            _device.BatchMask = null;
            Quad(_device.Root!.Bounds, new Color(255, 255, 255, 255), 6, texture: _device.Root.Texture);
            Flush(); Frame.Publication.Seal();
        }, () =>
        {
            foreach (var target in _layers) _device.ReleaseTarget(target); _layers.Clear();
            foreach (var mask in _masks) _device.ReleaseTarget(mask); _masks.Clear();
        }, () =>
        {
            _disposed = true; _device.Active = null; _device.VertexCount = 0; _device.BatchTexture = null; _device.BatchMask = null;
        });
    }
}
