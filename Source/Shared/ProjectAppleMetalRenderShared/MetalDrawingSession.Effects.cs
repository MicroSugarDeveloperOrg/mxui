using MicroSugar.Mxui.Media;

using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

internal sealed unsafe partial class MetalDrawingSession : IColorFilterLayerDrawingContext, IPixelEffectLayerDrawingContext
{
    private static readonly Color White = new(255, 255, 255, 255);
    private void Composite(MetalDrawingBackend.Target target, Color tint)
    {
        Quad(target.Bounds, tint, 6, texture: target.Texture, transform: DrawingTransform.Identity); Flush();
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
    public IDrawingState PushColorMatrix(DrawingColorMatrix matrix, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        var values = ColorParameters(interpolation, 20);
        for (int i = 0; i < 20; i++) values[4 + i] = F(matrix[i / 5, i % 5]);
        return PushLayer(0, 0, 0, null, 1, budgetBytes, sourceBounds, colorFilter: values);
    }

    public IDrawingState PushComponentTransfer(DrawingComponentTransfer transfer, DrawingColorInterpolation interpolation,
        Rect? sourceBounds, long budgetBytes)
    {
        if (transfer is null) throw new ArgumentNullException(nameof(transfer));
        var values = ColorParameters(interpolation, 256);
        values[3] = 1;
        // Four byte tables fit in setFragmentBytes without a separate texture or a GPU readback.
        var tables = System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan(4));
        bool linear = interpolation == DrawingColorInterpolation.LinearRgb;
        DrawingColorFilterKernels.Table(transfer.Red, linear).AsSpan().CopyTo(tables);
        DrawingColorFilterKernels.Table(transfer.Green, linear).AsSpan().CopyTo(tables.Slice(256));
        DrawingColorFilterKernels.Table(transfer.Blue, linear).AsSpan().CopyTo(tables.Slice(512));
        DrawingColorFilterKernels.Table(transfer.Alpha, false).AsSpan().CopyTo(tables.Slice(768));
        return PushLayer(0, 0, 0, null, 1, budgetBytes, sourceBounds, colorFilter: values);
    }

    private float[] ColorParameters(DrawingColorInterpolation interpolation, int size)
    {
        if (interpolation is not (DrawingColorInterpolation.Srgb or DrawingColorInterpolation.LinearRgb))
            throw new ArgumentOutOfRangeException(nameof(interpolation));
        var values = new float[4 + size];
        values[0] = -1; // Negative sigma selects a single color pass in filterFragment.
        values[1] = _device.ExtendedColor ? 1 : 0;
        values[2] = interpolation == DrawingColorInterpolation.LinearRgb ? 1 : 0;
        return values;
    }

    public IDrawingState PushBlur(double sigma, long budgetBytes) => Blur(sigma, budgetBytes, null);
    public IDrawingState PushBlur(double sigma, long budgetBytes, Rect sourceBounds) => Blur(sigma, budgetBytes, sourceBounds);
    private IDrawingState Blur(double sigma, long budgetBytes, Rect? bounds)
    {
        _ = new DrawingBlurEffect(sigma);
        return PushLayer(sigma, 0, 0, null, 1, budgetBytes, bounds);
    }
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes)
        => Shadow(sigma, offsetX, offsetY, color, budgetBytes, null);
    public IDrawingState PushDropShadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes, Rect sourceBounds)
        => Shadow(sigma, offsetX, offsetY, color, budgetBytes, sourceBounds);
    private IDrawingState Shadow(double sigma, double offsetX, double offsetY, Color color, long budgetBytes, Rect? bounds)
    {
        _ = new DrawingDropShadowEffect(sigma, offsetX, offsetY, color);
        return PushLayer(sigma, offsetX, offsetY, color, 1, budgetBytes, bounds);
    }
    public IDrawingState PushPixelEffect(DrawingPixelEffect effect, Rect? layerBounds, long budgetBytes)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return PushLayer(0, 0, 0, null, 1, budgetBytes, layerBounds, pixelEffect: effect);
    }

    private MetalDrawingBackend.Texture ProcessPixels(MetalDrawingBackend.Texture texture, DrawingPixelEffect effect, double scale)
    {
        var width = texture.Width;
        var height = texture.Height;
        var stride = checked(width * (texture.LinearColor ? 8 : 4));
        var length = checked(stride * height);
        using var buffer = _device.Device.CreateBuffer((nuint)length, MTLResourceOptions.StorageModeShared)
            ?? throw new InvalidOperationException("Metal pixel effect buffer unavailable.");
        using (var blit = Frame.PrepareExternalEncoding().BlitCommandEncoder
            ?? throw new InvalidOperationException("Metal pixel effect blit unavailable."))
        {
            blit.CopyFromTexture(texture.Native, 0, 0, new MTLOrigin(0, 0, 0), new MTLSize(width, height, 1),
                buffer, 0, (nuint)stride, (nuint)length);
            blit.EndEncoding();
        }
        Frame.FinishReadback();

        var rgba = new byte[checked(width * height * 4)];
        if (texture.LinearColor)
        {
            // The effect contract uses premultiplied sRGB, even on an extended linear surface.
            var source = (Half*)buffer.Contents;
            for (var i = 0; i < rgba.Length; i += 4)
            {
                var alpha = Math.Clamp((double)source[i + 3], 0, 1);
                if (!(alpha > 0)) continue;
                rgba[i + 3] = (byte)Math.Round(alpha * 255);
                for (int c = 0; c < 3; c++)
                {
                    var value = Math.Clamp((double)source[i + c] / alpha, 0, 1);
                    var encoded = value <= 0.0031308 ? value * 12.92 : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
                    rgba[i + c] = (byte)Math.Round(encoded * alpha * 255);
                }
            }
        }
        else
        {
            System.Runtime.InteropServices.Marshal.Copy(buffer.Contents, rgba, 0, rgba.Length);
            for (var i = 0; i < rgba.Length; i += 4)
                (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
        }
        return _device.UploadEffect(width, height, DrawingPixelEffects.Run(effect, rgba, width, height, scale));
    }

    private IDrawingState PushLayer(double sigma, double dx, double dy, Color? shadow, double opacity, long budget, Rect? sourceBounds, bool isOpacity = false, float[]? colorFilter = null, DrawingPixelEffect? pixelEffect = null, ShaderPass? shader = null)
    {
        Check(); if (budget <= 0) throw new ArgumentOutOfRangeException(nameof(budget));
        var matrix = _state.Matrix;
        var (sx, sy) = DrawingRasterEffectSpace.Sigma(sigma, matrix.M11, matrix.M12, matrix.M21, matrix.M22);
        (dx, dy) = DrawingRasterEffectSpace.Offset(dx, dy, matrix.M11, matrix.M12, matrix.M21, matrix.M22);
        if (Math.Max(sx, sy) > 512) throw new NotSupportedException("Metal blur sigma exceeds 512 physical pixels.");
        if (_layers.Count >= 16) throw new InvalidOperationException("Metal effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = isOpacity ? Intersection(_state.Clip, _target!.Bounds) :
            sourceBounds is Rect bounds ? Map(_state.Matrix, bounds) : _target!.Bounds;
        if (isOpacity && sourceBounds is Rect ink)
            capture = Intersection(capture, Map(_state.Matrix, ink));
        var padX = Math.Ceiling(sx * 3);
        var padY = Math.Ceiling(sy * 3);
        if (!isOpacity) capture = new(capture.X - padX + Math.Min(0, dx), capture.Y - padY + Math.Min(0, dy),
            capture.Width + 2 * padX + Math.Abs(dx), capture.Height + 2 * padY + Math.Abs(dy));
        capture = PixelBounds(capture);
        var targetBytes = _device.ExtendedColor ? 9 : 5;
        // Pixel effects also hold the readback, two RGBA arrays and an uploaded texture.
        var perPixel = pixelEffect is not null ? targetBytes * 2 + 11 :
            isOpacity ? targetBytes : targetBytes * (colorFilter is null && shader is null ? 3 : 2);
        var bytes = checked((long)capture.Width * (long)capture.Height * perPixel);
        if (bytes > budget) throw new InvalidOperationException("Metal effect layer budget exceeded.");
        return _states.Save(() =>
        {
            Flush(); var parent = _target; var state = _state;
            var target = _device.CreateTarget(capture); _layers.Add(target); _target = target;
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
                        Composite(target, new((byte)Math.Round(opacity * 255), 255, 255, 255));
                    }
                    else if (pixelEffect is not null)
                    {
                        var scale = DrawingPixelEffects.ScaleOf(matrix.M11, matrix.M12, matrix.M21, matrix.M22);
                        var result = ProcessPixels(target.Texture, pixelEffect, scale);
                        try
                        {
                            _target = parent; _state = state; _device.BatchMask = null; Bind();
                            Quad(target.Bounds, White, 6, texture: result, transform: DrawingTransform.Identity);
                            Flush();
                        }
                        finally { _device.ReleaseTexture(result); }
                    }
                    else if (colorFilter is not null || shader is not null)
                    {
                        var result = _device.CreateTarget(target.Bounds);
                        try
                        {
                            if (shader is not null) EncodeShader(target, result, shader);
                            else EncodeFilter(target, result, colorFilter!);
                            _target = parent; _state = state; _device.BatchMask = null; Bind();
                            Composite(result, White);
                        }
                        finally { _device.ReleaseTarget(result); }
                    }
                    else FilterLayer(target, parent!, state, sx, sy, dx, dy, shadow);
                }
                finally
                {
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    _layers.Remove(target); _device.ReleaseTarget(target); _device.BatchTexture = null;
                }
            };
        });
    }
    private void FilterLayer(MetalDrawingBackend.Target source, MetalDrawingBackend.Target parent, State state,
        double sx, double sy, double dx, double dy, Color? shadow)
    {
        MetalDrawingBackend.Target? first = null, second = null;
        try
        {
            first = _device.CreateTarget(source.Bounds); second = _device.CreateTarget(source.Bounds);
            var passes = Math.Max(1, (int)Math.Ceiling(Math.Max(sx * sx, sy * sy) / 1024));
            var divisor = Math.Sqrt(passes);
            var input = source;
            for (var i = 0; i < passes; i++)
            {
                FilterPass(input, first, sx / divisor, true, 0, 0, null);
                FilterPass(first, second, sy / divisor, false, i == passes - 1 ? dx : 0, i == passes - 1 ? dy : 0, i == passes - 1 ? shadow : null);
                input = second;
            }
            _target = parent; _state = state; _device.BatchMask = null; Bind(); Composite(second, White);
            if (shadow is not null) Composite(source, White);
        }
        finally { _device.ReleaseTarget(first); _device.ReleaseTarget(second); _device.BatchTexture = null; }
    }
    private void FilterPass(MetalDrawingBackend.Target source, MetalDrawingBackend.Target destination, double sigma,
        bool horizontal, double dx, double dy, Color? shadow)
    {
        float[] u = [F(sigma), horizontal ? 1f / source.Texture.Width : 0, horizontal ? 0 : 1f / source.Texture.Height,
            F(dx / source.Texture.Width), F(dy / source.Texture.Height), shadow is null ? 0 : 1, 0, 0, 0, 0, _device.ExtendedColor ? 1 : 0];
        var color = shadow ?? White; u[6] = color.R / 255f; u[7] = color.G / 255f; u[8] = color.B / 255f; u[9] = color.A / 255f;
        EncodeFilter(source, destination, u);
    }

    private void EncodeFilter(MetalDrawingBackend.Target source, MetalDrawingBackend.Target destination, float[] u)
    {
        using var encoder = Frame.Encoder(destination, clear: true);
        try
        {
            encoder.SetRenderPipelineState(_device.Filter); encoder.SetDepthStencilState(_device.Keep);
            Frame.Use(source.Texture); encoder.SetFragmentTexture(source.Texture.Native, 0);
            encoder.SetFragmentSamplerState(_device.Linear, 0); Frame.Uniforms(encoder, u, vertex: false);
            encoder.DrawPrimitives(MTLPrimitiveType.Triangle, 0, 6); _device.DrawCalls++;
        }
        finally { encoder.EndEncoding(); }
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
            axis = [F(projection.Start.X), F(projection.Start.Y), F(projection.End.X), F(projection.End.Y)]; radial = [0, 0, 0, 0]; stops = linear.GradientStops;
        }
        else if (brush is RadialGradientBrush radialBrush)
        {
            var projection = RadialGradientProjection.Project(radialBrush, new Size(bounds.Width, bounds.Height));
            var ox = (projection.OriginPx.X - projection.CenterPx.X) / projection.RadiusXPx;
            var oy = (projection.OriginPx.Y - projection.CenterPx.Y) / projection.RadiusYPx;
            if (projection.RadiusXPx <= 0 || projection.RadiusYPx <= 0 || ox * ox + oy * oy >= 1)
                throw new NotSupportedException("Metal radial gradients require positive radii and a focal point inside the ellipse.");
            kind = 2; stops = projection.GradientStops;
            axis = [F(bounds.X + projection.CenterPx.X), F(bounds.Y + projection.CenterPx.Y), F(bounds.X + projection.OriginPx.X), F(bounds.Y + projection.OriginPx.Y)];
            radial = [F(projection.RadiusXPx), F(projection.RadiusYPx), 0, 0];
        }
        else throw new NotSupportedException("This brush has no Metal drawing representation.");
        if (stops.Count < 2 || stops.Count > 64) throw new NotSupportedException("Metal gradients support 2..64 stops.");
        var offsets = new float[stops.Count]; var colors = new float[stops.Count * 4];
        for (var i = 0; i < stops.Count; i++)
        {
            offsets[i] = F(stops[i].Offset); var c = stops[i].Color; var a = c.A / 255f;
            colors[i * 4] = c.R / 255f * a; colors[i * 4 + 1] = c.G / 255f * a; colors[i * 4 + 2] = c.B / 255f * a; colors[i * 4 + 3] = a;
        }
        Flush(); var u = _device.Uniforms; u[9] = kind; u[10] = stops.Count;
        Array.Copy(axis, 0, u, 11, 4); Array.Copy(radial, 0, u, 15, 2); u[17] = (float)((brush as LinearGradientBrush)?.SpreadMethod ?? ((RadialGradientBrush)brush).SpreadMethod); // standard SpreadMethod (shader spreadT)
        Array.Copy(colors, 0, u, 20, colors.Length); Array.Copy(offsets, 0, u, 276, offsets.Length);
        if (path is null) { Quad(bounds, White, 3); Flush(); }
        else Stencil(path, rule, () => Quad(bounds, White, 3));
    }
}
