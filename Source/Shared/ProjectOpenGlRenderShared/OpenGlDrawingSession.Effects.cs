using MicroSugar.Mxui.Media;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

internal sealed unsafe partial class OpenGlDrawingSession : IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext
{
    private static readonly Color White = new(255, 255, 255, 255);
    private float Linear(byte value) { var c = value / 255f; return !_device.Hdr ? c : c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f); }
    private void Composite(OpenGlDrawingBackend.Target target, Color tint, double? opacity = null)
    {
        Quad(target.Bounds, tint, 6, texture: target.Texture, flipY: true, transform: DrawingTransform.Identity, alpha: opacity); Flush();
    }
    public IDrawingState PushOpacity(double opacity)
    {
        DrawingOpacity.Validate(opacity);
        return PushLayer(0, 0, 0, null, opacity, _device.TextureLimitBytes, null, true);
    }
    public IDrawingState PushOpacity(double opacity, Rect sourceBounds)
    {
        DrawingOpacity.Validate(opacity);
        return PushLayer(0, 0, 0, null, opacity, _device.TextureLimitBytes, sourceBounds, true);
    }
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? bounds, long budget)
    {
        if (effect is null) throw new ArgumentNullException(nameof(effect));
        return ClippedLayer.Push(this, bounds, () => PushLayer(0, 0, 0, null, 1, budget, bounds, pixels: effect));
    }

    private void ProcessPixels(OpenGlDrawingBackend.Target target, DrawingPixelEffect effect, DrawingTransform matrix)
    {
        var width = target.Texture.Width;
        var height = target.Texture.Height;
        var stride = checked(width * 4);
        var data = new byte[checked(stride * height)];
        var linear = _device.Hdr ? new float[data.Length] : null;
        Gl.BindFramebuffer(0x8d40, target.Framebuffer);
        // An embedding application may have left a pack buffer or non-tight row layout bound.
        var buffer = Gl.Integer(0x88ed);
        var alignment = Gl.Integer(0x0d05);
        var length = Gl.Integer(0x0d02);
        var rows = Gl.Integer(0x0d03);
        var skip = Gl.Integer(0x0d04);
        try
        {
            Gl.BindBuffer(0x88eb, 0);
            Gl.PixelStorei(0x0d05, 1); Gl.PixelStorei(0x0d02, 0);
            Gl.PixelStorei(0x0d03, 0); Gl.PixelStorei(0x0d04, 0);
            if (linear is null)
            {
                fixed (byte* p = data) Gl.ReadPixels(0, 0, width, height, 0x1908, 0x1401, p);
            }
            else
            {
                fixed (float* p = linear) Gl.ReadPixels(0, 0, width, height, 0x1908, 0x1406, p);
                for (int i = 0; i < data.Length; i += 4)
                {
                    var a = Math.Max(0, Math.Min(1, linear[i + 3]));
                    if (a == 0) continue;
                    data[i + 3] = (byte)Math.Round(a * 255);
                    for (int j = i; j < i + 3; j++)
                    {
                        var c = Math.Max(0, Math.Min(1, linear[j] / a));
                        data[j] = (byte)Math.Round(a * 255 * (c <= .0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - .055));
                    }
                }
            }
        }
        finally
        {
            Gl.BindBuffer(0x88eb, (uint)buffer);
            Gl.PixelStorei(0x0d05, alignment); Gl.PixelStorei(0x0d02, length);
            Gl.PixelStorei(0x0d03, rows); Gl.PixelStorei(0x0d04, skip);
        }

        // GL framebuffers use a bottom-left origin. Effects always see top-down rows.
        Flip(data);
        var scale = DrawingPixelEffects.ScaleOf(matrix.M11, matrix.M12, matrix.M21, matrix.M22);
        var result = DrawingPixelEffects.Run(effect, data, width, height, scale);
        Flip(result);
        Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, target.Texture.Handle);
        if (linear is null)
        {
            fixed (byte* p = result) Gl.TexSubImage2D(0x0de1, 0, 0, 0, width, height, 0x1908, 0x1401, p);
        }
        else
        {
            for (int i = 0; i < result.Length; i += 4)
            {
                var a = linear[i + 3] = result[i + 3] / 255f;
                for (int j = i; j < i + 3; j++)
                    linear[j] = a == 0 ? 0 : a * Linear((byte)Math.Round(result[j] / (double)a));
            }
            fixed (float* p = linear) Gl.TexSubImage2D(0x0de1, 0, 0, 0, width, height, 0x1908, 0x1406, p);
        }

        void Flip(byte[] pixels)
        {
            for (int y = 0; y < height / 2; y++)
            {
                int a = y * stride, b = (height - 1 - y) * stride;
                for (int x = 0; x < stride; x++, a++, b++)
                    (pixels[a], pixels[b]) = (pixels[b], pixels[a]);
            }
        }
    }

    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
        => ColorLayer(DrawingColorFilterKernels.MatrixUniforms(matrix), interpolation, sourceBounds, budgetBytes);

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
        => ColorLayer(DrawingColorFilterKernels.TransferUniforms(transfer, interpolation), interpolation, sourceBounds, budgetBytes);

    private IDrawingState ColorLayer(float[] values, DrawingColorInterpolation interpolation, Rect? bounds, long budget)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        // Transfer tables already include the sRGB conversions.
        int conversion = values.Length == 20 && interpolation == DrawingColorInterpolation.LinearRgb ? 1 : 0;
        return PushLayer(0, 0, 0, null, 1, budget, bounds, values: values, conversion: conversion - (_device.Hdr ? 1 : 0));
    }

    public IDrawingState PushBlur(double sigma, long budgetBytes) => Blur(sigma, budgetBytes, null);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds) => Blur(sigma, budgetBytes, sourceBounds);
    private IDrawingState Blur(double sigma, long budgetBytes, Rect? bounds)
    {
        _ = new DrawingBlurEffect(sigma);
        return PushLayer(sigma * Math.Max(_info.ScaleX, _info.ScaleY), 0, 0, null, 1, budgetBytes, bounds);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes)
        => Shadow(sigma, offsetX, offsetY, color, budgetBytes, null);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes, Rect sourceBounds)
        => Shadow(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
    private IDrawingState Shadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes, Rect? bounds)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        return PushLayer(sigma * Math.Max(_info.ScaleX, _info.ScaleY), offsetX * _info.ScaleX, offsetY * _info.ScaleY, color, 1, budgetBytes, bounds);
    }
    private IDrawingState PushLayer(double sigma, double dx, double dy, Color? shadow, double opacity, long budget, Rect? sourceBounds, bool isOpacity = false, float[]? values = null, int conversion = 0, DrawingPixelEffect? pixels = null, OpenGlDrawingBackend.ShaderProgram? shader = null, DrawingShaderEffect? effect = null, Rect element = default)
    {
        Check(); if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        if (sigma > 512) throw new NotSupportedException("OpenGL blur sigma exceeds 512 physical pixels.");
        if (_layers.Count >= 16) throw new InvalidOperationException("OpenGL effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = isOpacity ? Intersection(_state.Clip, _target!.Bounds) :
            sourceBounds is Rect bounds ? Map(_state.Matrix, bounds) : _target!.Bounds;
        if (isOpacity && sourceBounds is Rect ink) capture = Intersection(capture, Map(_state.Matrix, ink));
        var padding = Math.Ceiling(sigma * 3);
        if (!isOpacity) capture = new(capture.X - padding + Math.Min(0, dx), capture.Y - padding + Math.Min(0, dy),
            capture.Width + 2 * padding + Math.Abs(dx), capture.Height + 2 * padding + Math.Abs(dy));
        capture = PixelBounds(capture);
        var bytes = checked((long)capture.Width * (long)capture.Height * (isOpacity ? 4 : 16) * (_device.Hdr ? 2 : 1));
        if (bytes > budget) throw new InvalidOperationException("OpenGL effect layer budget exceeded.");
        // Test the padded output in device space. An offscreen source can still cast
        // a visible shadow. Avoid switching FBOs for fully clipped filters, which can
        // also suppress subsequent sibling draws on the HarmonyOS GLES emulator.
        if (!isOpacity && Intersection(Intersection(capture, _target!.Bounds), _state.Clip).IsEmpty)
        {
            var saved = Save();
            _state = _state with { Clip = Rect.Zero, HostClipOnly = false };
            return saved;
        }
        // Chosen once: padding can move a small area over the limit for a larger reduction.
        var scale = isOpacity ? 1 : FilterScale(sigma, capture);
        if (!isOpacity)
        {
            // Whole reduced pixels keep every reducing sample exactly between four source pixels.
            capture = new(capture.X, capture.Y, Math.Ceiling(capture.Width / scale) * scale, Math.Ceiling(capture.Height / scale) * scale);
        }
        return _states.Save(() =>
        {
            Flush(); var parent = _target; var state = _state;
            var target = RentTarget(capture, withStencil: true); _layers.Add(target); _target = target;
            // The surface edge clips the final composite, not effect sources outside
            // the viewport. Preserve an explicit user clip during capture.
            if (!isOpacity && state.HostClipOnly) _state = state with { Clip = capture };
            ClearTarget(); _device.BatchMask = null;
            return () =>
            {
                Flush();
                try
                {
                    if (_aborted) return;
                    if (isOpacity)
                    {
                        _target = parent; _state = state; _device.BatchMask = null; Bind();
                        Composite(target, White, opacity);
                    }
                    else if (pixels is not null)
                    {
                        ProcessPixels(target, pixels, state.Matrix);
                        _target = parent; _state = state; _device.BatchMask = null; Bind();
                        Composite(target, White);
                    }
                    else if (values is not null || shader is not null)
                    {
                        var output = RentTarget(target.Bounds, withStencil: false);
                        try
                        {
                            if (shader is not null) Shade(target, output, shader, effect!, element, state.Matrix);
                            else FilterPass(target, output, 0, false, 0, 0, null, values, conversion);
                            _target = parent; _state = state; _device.BatchMask = null; Bind();
                            Composite(output, White);
                        }
                        finally { ReturnTarget(output); }
                    }
                    else FilterLayer(target, parent!, state, sigma, scale, dx, dy, shadow);
                }
                finally
                {
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    _layers.Remove(target); ReturnTarget(target); _device.BatchTexture = null;
                }
            };
        });
    }
    /// <summary>Wide blurs run on a smaller copy.</summary>
    private static int FilterScale(double sigma, Rect bounds)
        => sigma >= 16 && bounds.Width >= 16 && bounds.Height >= 16 ? 4 : sigma >= 8 && bounds.Width >= 8 && bounds.Height >= 8 ? 2 : 1;
    private void FilterLayer(OpenGlDrawingBackend.Target source, OpenGlDrawingBackend.Target parent, State state,
        double sigma, int scale, double dx, double dy, Color? shadow)
    {
        OpenGlDrawingBackend.Target? first = null, second = null, half = null;
        try
        {
            if (sigma <= 0)
            {
                second = RentTarget(source.Bounds, withStencil: false);
                FilterPass(source, second, 0, false, dx, dy, shadow);
                _target = parent; _state = state; _device.BatchMask = null; Bind(); Composite(second, White);
                if (shadow is not null) Composite(source, White);
                return;
            }
            // Halve step by step: each linear sample lies between four pixels and averages all of them. A direct
            // quarter-size sample reads four of sixteen and repeats or drops thin lines.
            var input = source;
            for (var size = 2; size <= scale; size *= 2)
            {
                var reduced = RentTarget(new Rect(source.Bounds.X, source.Bounds.Y, input.Bounds.Width / 2, input.Bounds.Height / 2),
                    withStencil: false);
                FilterPass(input, reduced, 0, false, 0, 0, null);
                ReturnTarget(half);
                input = half = reduced;
            }
            var passBounds = input.Bounds;
            double scaledSigma = sigma / scale;
            first = RentTarget(passBounds, withStencil: false);
            second = RentTarget(passBounds, withStencil: false);
            var passes = Math.Max(1, (int)Math.Ceiling(scaledSigma * scaledSigma / 1024));
            var passSigma = scaledSigma / Math.Sqrt(passes);
            // The shadow offset is measured in full-size pixels, the filter in pixels of its input.
            dx /= scale;
            dy /= scale;
            for (var i = 0; i < passes; i++)
            {
                FilterPass(input, first, passSigma, true, 0, 0, null);
                FilterPass(first, second, passSigma, false, i == passes - 1 ? dx : 0, i == passes - 1 ? dy : 0, i == passes - 1 ? shadow : null);
                input = second;
            }
            _target = parent; _state = state; _device.BatchMask = null; Bind();
            Quad(source.Bounds, White, 6, texture: second.Texture, flipY: true, transform: DrawingTransform.Identity); Flush();
            if (shadow is not null) Composite(source, White);
        }
        finally { ReturnTarget(first); ReturnTarget(second); ReturnTarget(half); _device.BatchTexture = null; }
    }
    private void FilterPass(OpenGlDrawingBackend.Target source, OpenGlDrawingBackend.Target destination, double sigma,
        bool horizontal, double dx, double dy, Color? shadow, float[]? values = null, int conversion = 0)
    {
        var (program, u) = _device.Filter(values?.Length ?? 0);
        Gl.BindFramebuffer(0x8d40, destination.Framebuffer); Gl.Viewport(0, 0, destination.Texture.Width, destination.Texture.Height);
        Gl.Disable(0x0be2); Gl.UseProgram(program); Gl.BindVertexArray(_device.FilterVao);
        Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, source.Texture.Handle); Gl.Uniform1i(u["image"], 0);
        if (values is not null)
        {
            Gl.Uniform1i(u["conversion"], conversion);
            fixed (float* data = values)
                Gl.Uniform4fv(u[values.Length == 20 ? "rows[0]" : "lut[0]"], values.Length / 4, data);
        }
        else
        {
            Gl.Uniform1f(u["sigma"], F(sigma)); Gl.Uniform2f(u["stepSize"], horizontal ? 1f / destination.Texture.Width : 0, horizontal ? 0 : 1f / destination.Texture.Height);
            Gl.Uniform2f(u["offset"], F(dx / source.Bounds.Width), F(-dy / source.Bounds.Height)); Gl.Uniform1i(u["shadow"], shadow is null ? 0 : 1);
            var color = shadow ?? White; Gl.Uniform4f(u["tint"], Linear(color.R), Linear(color.G), Linear(color.B), color.A / 255f);
        }
        Gl.DrawArrays(0x0004, 0, 6); _device.DrawCalls++; Gl.Enable(0x0be2);
    }
    public void FillRectangle(Rect bounds, Brush brush) => FillBrush(null, bounds, brush, DrawingFillRule.NonZero);
    public void FillPath(DrawingPath path, Rect brushBounds, Brush brush, DrawingFillRule fillRule = DrawingFillRule.NonZero)
        => FillBrush(path, brushBounds, brush, fillRule);
    private void FillBrush(DrawingPath? path, Rect bounds, Brush brush, DrawingFillRule rule)
    {
        Check(); Bounds(bounds); ArgumentNullException.ThrowIfNull(brush);
        if (path is not null) DrawingPathValidation.Fill(path, rule);
        if (bounds.IsEmpty) return;
        if (brush is SolidColorBrush solid) { if (path is null) FillRectangle(bounds, solid.Color); else FillPath(path, solid.Color, rule); return; }
        if (brush is DrawingImageBrush image) { FillImageBrush(path, bounds, image, rule); return; }
        float[] axis, radial; IReadOnlyList<GradientStop> stops; int kind;
        if (brush is LinearGradientBrush linear)
        {
            var projection = LinearGradientAxis.Resolve(bounds, linear); kind = 1;
            axis = [F(projection.Start.X), F(projection.Start.Y), F(projection.End.X), F(projection.End.Y)]; radial = [0, 0, (float)linear.SpreadMethod, 0]; stops = linear.GradientStops;
        }
        else if (brush is RadialGradientBrush radialBrush)
        {
            var projection = RadialGradientProjection.Project(radialBrush, new Size(bounds.Width, bounds.Height));
            var ox = (projection.OriginPx.X - projection.CenterPx.X) / projection.RadiusXPx;
            var oy = (projection.OriginPx.Y - projection.CenterPx.Y) / projection.RadiusYPx;
            if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0 || ox * ox + oy * oy >= 1)
                throw new NotSupportedException("OpenGL radial gradients require positive radii and a focal point inside the ellipse.");
            kind = 2; stops = projection.GradientStops;
            axis = [F(bounds.X + projection.CenterPx.X), F(bounds.Y + projection.CenterPx.Y), F(bounds.X + projection.OriginPx.X), F(bounds.Y + projection.OriginPx.Y)];
            radial = [F(projection.RadiusXPx), F(projection.RadiusYPx), (float)radialBrush.SpreadMethod, 0]; // z: standard SpreadMethod (shader spreadT)
        }
        else throw new NotSupportedException("This brush has no OpenGL drawing representation.");
        if (stops.Count < 2 || stops.Count > 64) throw new NotSupportedException("OpenGL gradients support 2..64 stops.");
        var offsets = new float[stops.Count]; var colors = new float[stops.Count * 4];
        for (var i = 0; i < stops.Count; i++)
        {
            offsets[i] = F(stops[i].Offset); var c = stops[i].Color; var a = c.A / 255f;
            colors[i * 4] = c.R / 255f * a; colors[i * 4 + 1] = c.G / 255f * a; colors[i * 4 + 2] = c.B / 255f * a; colors[i * 4 + 3] = a;
        }
        Flush(); var u = _device.GradientUniforms; Gl.UseProgram(_device.GradientProgram); Gl.Uniform1i(u["gradientKind"], kind); Gl.Uniform1i(u["stopCount"], stops.Count);
        fixed (float* p = axis) Gl.Uniform4fv(u["axis"], 1, p);
        fixed (float* p = radial) Gl.Uniform4fv(u["radial"], 1, p);
        fixed (float* p = offsets) Gl.Uniform1fv(u["offsets[0]"], stops.Count, p);
        fixed (float* p = colors) Gl.Uniform4fv(u["stops[0]"], stops.Count, p);
        if (path is null) { Quad(bounds, White, 3); Flush(); }
        else Stencil(path, rule, () => Quad(bounds, White, 3));
    }
}
