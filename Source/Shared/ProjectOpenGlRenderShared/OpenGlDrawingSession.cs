using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Typography;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

internal sealed unsafe partial class OpenGlDrawingSession : IDrawingSession, IAbortableDrawingSession,
    IPathClipDrawingContext, IStyledStrokeDrawingContext, IRoundedRectangleDrawingContext,
    IImageSamplingDrawingContext, IImageBrushDrawingContext, IBrushDrawingContext, ITextDrawingContext, ITextStrokeDrawingContext, ITextMaskDrawingContext,
    IFontCoverage, IMultilineTextGeometryContext, IBoundedOpacityLayerDrawingContext, IBoundedRasterEffectLayerDrawingContext, IAdvancedColorDrawingContext
{
    public GpuColorSpace WorkingColorSpace => _device.WorkingColorSpace;
    private readonly OpenGlDrawingBackend _device;
    private GlApi Gl => _device.Gl;
    private readonly RenderSurfaceInfo _info;
    private readonly DrawingGlyphStrokeRasterizer _text;
    private IFontCoverage? Coverage => _glyphSource as IFontCoverage ?? (_glyphSource as IFontCoverageSource)?.FontCoverage;
    FontLookupStatus IFontCoverage.GetGlyph(FontDescriptor face, int codePoint, out ushort index)
    {
        Check();
        index = 0;
        return Coverage?.GetGlyph(face, codePoint, out index) ?? FontLookupStatus.Unavailable;
    }

    FontLookupStatus IFontCoverage.MatchCharacter(FontDescriptor face, int codePoint, out FontMatch? match,
        System.Globalization.CultureInfo? culture)
    {
        Check();
        match = null;
        return Coverage?.MatchCharacter(face, codePoint, out match, culture) ?? FontLookupStatus.Unavailable;
    }

    private readonly object _layoutOwner;
    private readonly GlBorrowedState _borrowed;
    private readonly Action? _onDisposed;
    private readonly DrawingStateStack _states;
    private readonly List<OpenGlDrawingBackend.Target> _masks = new();
    private readonly List<OpenGlDrawingBackend.Target> _targetPool = new();
    private readonly HashSet<OpenGlDrawingBackend.Target> _layers = new();
    private OpenGlDrawingBackend.Target? _target;
    private readonly record struct State(DrawingTransform Matrix, Rect Clip, OpenGlDrawingBackend.Target? Mask, bool HostClipOnly = true);
    private readonly IDrawingGlyphRasterizer _glyphSource;
    private static readonly int[] QuadCorners = [0, 1, 2, 2, 1, 3];
    private State _state;
    private bool _disposed, _aborted;
    public IDrawingContext Context { get { Check(); return this; } }
    internal OpenGlDrawingSession(OpenGlDrawingBackend device, RenderSurfaceInfo info, IDrawingGlyphRasterizer text,
        object owner, GlBorrowedState borrowed, Action? onDisposed)
    {
        _device = device; _info = info; _text = DrawingGlyphStrokeRasterizer.Wrap(text); _layoutOwner = owner; _borrowed = borrowed; _onDisposed = onDisposed;
        _glyphSource = text;
        _states = new(Check); _target = device.Root;
        _state = new(DrawingTransform.Scaling(info.ScaleX, info.ScaleY), new(0, 0, info.PixelWidth, info.PixelHeight), null);
        Gl.Disable(0x0c11); Gl.Disable(0x0b90); Gl.Disable(0x0b71); Gl.Disable(0x0b44); Gl.Disable(0x8c89);
#if !MXUI_GLES
        Gl.Disable(0x8db9); Gl.Disable(0x0bf2); Gl.PolygonMode(0x0408, 0x1b02);
#endif
        Gl.BindSampler(0, 0); Gl.BindSampler(1, 0); Gl.PixelStorei(0x0cf5, 1);
        Gl.ColorMask(1, 1, 1, 1); Gl.StencilMaskSeparate(0x0408, 255);
        Gl.BlendEquationSeparate(0x8006, 0x8006); Gl.BlendFuncSeparate(1, 0x0303, 1, 0x0303); Gl.Enable(0x0be2);
        ClearTarget();
    }
    private void Check() { _device.Check(); if (_disposed) throw new ObjectDisposedException(nameof(OpenGlDrawingSession)); }
    private Rect Bind()
    {
        var rect = _target?.Bounds ?? new Rect(0, 0, _info.PixelWidth, _info.PixelHeight);
        Gl.BindFramebuffer(0x8d40, _target?.Framebuffer ?? _borrowed.Framebuffer);
        Gl.Viewport(0, 0, checked((int)rect.Width), checked((int)rect.Height)); return rect;
    }
    private void ClearTarget()
    {
        Bind(); Gl.ClearColor(0, 0, 0, 0); Gl.ClearStencil(0);
        Gl.StencilMaskSeparate(0x0408, 255); Gl.Clear(0x4000 | 0x0400);
    }
    internal void Flush()
    {
        Check(); var count = _device.VertexCount; if (count == 0) return;
        var rect = Bind(); var gradient = _device.BatchGradient;
        var u = gradient ? _device.GradientUniforms : _device.Uniforms; Gl.UseProgram(gradient ? _device.GradientProgram : _device.Program);
        Gl.Uniform1i(u["linearOutput"], _device.Hdr ? 1 : 0);
        Gl.BindVertexArray(_device.Vao); Gl.BindBuffer(0x8892, _device.Buffer);
        fixed (float* p = _device.Vertices) Gl.BufferData(0x8892, count * OpenGlDrawingBackend.Stride * sizeof(float), p, 0x88e0);
        Gl.Uniform2f(u["resolution"], F(rect.Width), F(rect.Height)); Gl.Uniform2f(u["origin"], F(rect.X), F(rect.Y));
        Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, (_device.BatchTexture ?? _device.White).Handle);
        if (!gradient) Gl.Uniform1i(u["image"], 0);
        var mask = _device.BatchMask; Gl.ActiveTexture(0x84c1); Gl.BindTexture(0x0de1, (mask?.Texture ?? _device.White).Handle);
        Gl.Uniform1i(u["mask"], 1); Gl.Uniform1i(u["hasMask"], mask is null ? 0 : 1);
        if (mask is not null) Gl.Uniform4f(u["maskBounds"], F(mask.Bounds.X), F(mask.Bounds.Y), F(mask.Bounds.Width), F(mask.Bounds.Height));
        Gl.DrawArrays(0x0004, 0, count); _device.DrawCalls++; _device.VertexCount = 0; Gl.ActiveTexture(0x84c0);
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
        OpenGlDrawingBackend.Texture? texture = null, Rect? uvRect = null, bool flipX = false, bool flipY = false,
        DrawingTransform? transform = null, double? alpha = null)
    {
        Check(); Bounds(rect); if (rect.IsEmpty || _state.Clip.IsEmpty) return;
        if (_device.BatchMask != _state.Mask || texture is not null && texture != _device.BatchTexture)
        { Flush(); _device.BatchMask = _state.Mask; if (texture is not null) _device.BatchTexture = texture; }
        if (_device.BatchGradient != (kind == 3)) { Flush(); _device.BatchGradient = kind == 3; }
        if (_device.VertexCount + 6 > OpenGlDrawingBackend.MaximumVertices) Flush();
        var uv = uvRect ?? new Rect(0, 0, 1, 1); var matrix = transform ?? _state.Matrix; var clip = _state.Clip;
        var padding = kind == 4 ? stroke / 2 + 1 / Math.Max(_info.ScaleX, _info.ScaleY) : 0;
        foreach (var corner in QuadCorners)
        {
            var right = (corner & 1) != 0; var bottom = (corner & 2) != 0;
            var x = right ? rect.Width + padding : -padding; var y = bottom ? rect.Height + padding : -padding;
            var world = matrix.TransformPoint(new(rect.X + x, rect.Y + y)); var i = _device.VertexCount++ * OpenGlDrawingBackend.Stride; var a = _device.Vertices;
            a[i++] = F(world.X); a[i++] = F(world.Y); a[i++] = F(kind == 3 ? rect.X + x : x); a[i++] = F(kind == 3 ? rect.Y + y : y);
            a[i++] = F(rect.Width); a[i++] = F(rect.Height); a[i++] = F(radius); a[i++] = F(stroke);
            a[i++] = color.R / 255f; a[i++] = color.G / 255f; a[i++] = color.B / 255f; a[i++] = alpha is { } opacity ? F(opacity) : color.A / 255f;
            a[i++] = F(right != flipX ? uv.Right : uv.X); a[i++] = F(bottom != flipY ? uv.Bottom : uv.Y);
            a[i++] = F(clip.X); a[i++] = F(clip.Y); a[i++] = F(clip.Right); a[i++] = F(clip.Bottom); a[i++] = kind;
        }
    }
    public IDrawingState Save() => _states.Save(this, static s => s._state, static (s, state) => s._state = state);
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
        void Add(Point p) { var world = m.TransformPoint(p); triangles[offset++] = F(world.X); triangles[offset++] = F(world.Y); }
        var rect = Bind();
        Gl.Disable(0x0be2); Gl.Enable(0x0b90); Gl.StencilMaskSeparate(0x0408, 255); Gl.ClearStencil(0); Gl.Clear(0x0400); Gl.ColorMask(0, 0, 0, 0);
        try
        {
            Gl.UseProgram(_device.StencilProgram); Gl.BindVertexArray(_device.StencilVao); Gl.BindBuffer(0x8892, _device.StencilBuffer);
            fixed (float* p = triangles) Gl.BufferData(0x8892, count * sizeof(float), p, 0x88e0);
            Gl.Uniform2f(_device.StencilResolutionLocation, F(rect.Width), F(rect.Height));
            Gl.Uniform2f(_device.StencilOriginLocation, F(rect.X), F(rect.Y));
            Gl.StencilFuncSeparate(0x0408, 0x0207, 0, 255);
            if (rule == DrawingFillRule.EvenOdd) Gl.StencilOpSeparate(0x0408, 0x1e00, 0x1e00, 0x150a);
            else
            {
                Gl.StencilOpSeparate(0x0404, 0x1e00, 0x1e00, 0x8507);
                Gl.StencilOpSeparate(0x0405, 0x1e00, 0x1e00, 0x8508);
            }
            Gl.DrawArrays(0x0004, 0, count / 2); _device.DrawCalls++;
            Gl.ColorMask(1, 1, 1, 1); Gl.Enable(0x0be2); Gl.StencilMaskSeparate(0x0408, 0);
            Gl.StencilFuncSeparate(0x0408, 0x0205, 0, rule == DrawingFillRule.EvenOdd ? 1u : 255u);
            Gl.StencilOpSeparate(0x0408, 0x1e00, 0x1e00, 0x1e00); paint(); Flush();
        }
        finally { Gl.ColorMask(1, 1, 1, 1); Gl.StencilMaskSeparate(0x0408, 255); Gl.Disable(0x0b90); Gl.Enable(0x0be2); }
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
            var target=_device.CreateTarget(PixelBounds(capture)); _masks.Add(target); _target=target;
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
        var target = _device.CreateTarget(PixelBounds(capture)); _masks.Add(target); _target = target;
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
        var texture = _device.Image(image); Flush(); Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, texture.Handle);
        Gl.TexParameteri(0x0de1, 0x2801, sampling != ImageSampling.Nearest ? 0x2601 : 0x2600); Gl.TexParameteri(0x0de1, 0x2800, sampling != ImageSampling.Nearest ? 0x2601 : 0x2600);
        Quad(destination, new Color(255, 255, 255, 255), 2, texture: texture, uvRect: new(source.X / image.PixelWidth, source.Y / image.PixelHeight, source.Width / image.PixelWidth, source.Height / image.PixelHeight), flipX: flipX, flipY: flipY);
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
        var stroke = _text.Stroke(layout, style);
        DrawTextLayoutCore(stroke, new Point(origin.X - pad, origin.Y - pad), color, null);
    }
    internal const int GlyphTileSize = 1024;

    public void DrawTextLayout(TextLayout layout, Point origin, Color color)
        => DrawTextLayoutCore(layout, origin, color, _glyphSource as IOpenGlColorTextRasterizer);

    private void DrawTextLayoutCore(TextLayout layout, Point origin, Color color, IOpenGlColorTextRasterizer? colorRasterizer)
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
        Color? foreground = colorRasterizer is null
            ? _text.GetRasterForeground(layout, color)
            : new Color(255, color.R, color.G, color.B);
        var firstX = Math.Floor(visible.X / width); var lastX = Math.Ceiling(visible.Right / width);
        var firstY = Math.Floor(visible.Y / height); var lastY = Math.Ceiling(visible.Bottom / height);
        if ((lastX - firstX) * (lastY - firstY) > 1024) throw new InvalidOperationException("Visible glyph tile budget exceeded.");
        for (var row = firstY; row < lastY; row++) for (var column = firstX; column < lastX; column++)
        {
            var x = column * width; var y = row * height;
            var region = new Rect(x, y, Math.Min(width, size.Width - x), Math.Min(height, size.Height - y));
            var tileWidth = Math.Ceiling(Math.Min(GlyphTileSize, region.Width * raster.X)) / raster.X;
            var tileHeight = Math.Ceiling(Math.Min(GlyphTileSize, region.Height * raster.Y)) / raster.Y;
            var destination = new Rect(origin.X + x, origin.Y + y, tileWidth, tileHeight);
            if (Intersection(Map(_state.Matrix, destination), _state.Clip).IsEmpty) continue;
            var texture = _device.Glyphs(layout, region, raster.X, raster.Y, _text, _layoutOwner, _info.Generation,
                colorRasterizer, foreground, out var hasColorInk);
            var tint = hasColorInk ? new Color(color.A, 255, 255, 255) : color;
            // Rasterizers ceil the physical extent; preserve the full rasterized tile at its
            // native 1:1 physical pitch so fractional-height bottom/right rows are not dropped.
            Quad(destination, tint, 2, texture: texture, uvRect: new Rect(0, 0,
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
    public void Abort() { if (_disposed) return; Check(); _aborted = true; _device.VertexCount = 0; Dispose(); }
    private OpenGlDrawingBackend.Target RentTarget(Rect bounds, bool withStencil = true)
    {
        int width = checked((int)bounds.Width), height = checked((int)bounds.Height);
        for (int i = _targetPool.Count - 1; i >= 0; i--)
        {
            var pooled = _targetPool[i];
            if (pooled.Texture.Width == width && pooled.Texture.Height == height && (pooled.Stencil != 0) == withStencil)
            {
                _targetPool.RemoveAt(i);
                return new OpenGlDrawingBackend.Target(pooled.Texture, pooled.Framebuffer, pooled.Stencil, bounds);
            }
        }
        return _device.CreateTarget(bounds, withStencil);
    }
    private void ReturnTarget(OpenGlDrawingBackend.Target? target)
    {
        if (target is null) return;
        if (_aborted || _disposed || _targetPool.Count >= 16)
        {
            _device.ReleaseTarget(target);
            return;
        }
        _targetPool.Add(target);
    }
    internal void TrimTargetPool()
    {
        foreach (var target in _targetPool) _device.ReleaseTarget(target);
        _targetPool.Clear();
    }
    internal void Abandon()
    {
        // The context is gone: do not close scopes, restore GL state or touch old handles.
        if (_disposed) return; _disposed = true; _aborted = true; _layers.Clear(); _masks.Clear(); _targetPool.Clear(); _onDisposed?.Invoke();
    }
    public void Dispose()
    {
        if (_disposed) return; Check();
        DrawingSessionCleanup.Run(() =>
        {
            try { _states.Close(); } catch { _aborted = true; throw; }
        }, () =>
        {
            Flush();
            if (_aborted) return;
            Gl.CheckError();
            _target = null; _state = new(DrawingTransform.Identity, new(0, 0, _info.PixelWidth, _info.PixelHeight), null);
            Bind(); Gl.Disable(0x0be2);
            Quad(_device.Root!.Bounds, new Color(255, 255, 255, 255), 6, texture: _device.Root.Texture, flipY: true);
            Flush(); Gl.Enable(0x0be2); Gl.CheckError(); _device.SubmittedFrames++;
        }, () =>
        {
            foreach (var target in _layers) _device.ReleaseTarget(target); _layers.Clear();
            foreach (var mask in _masks) _device.ReleaseTarget(mask); _masks.Clear();
            TrimTargetPool();
        }, _borrowed.Restore, () =>
        {
            _disposed = true; _device.Active = null; _device.VertexCount = 0; _device.BatchTexture = null; _device.BatchMask = null; _onDisposed?.Invoke();
        });
    }
}
