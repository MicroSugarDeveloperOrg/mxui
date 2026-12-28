using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

// 3D projection (Rotate3DTransform): the subtree is captured in a target; on close a pass maps each destination pixel
// back through the inverse device homography (perspective-exact, linear sampling) into a temporary target that is
// composited like any layer. Ancestor clips apply to the projected output, not to the captured source.
internal sealed unsafe partial class MetalDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        Check(); if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        if (_layers.Count >= 16) throw new InvalidOperationException("Metal effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = PixelBounds(sourceBounds is Rect bounds ? Map(_state.Matrix, bounds) : _target!.Bounds);
        if (capture.Width < 1 || capture.Height < 1) capture = new Rect(capture.X, capture.Y, Math.Max(1, capture.Width), Math.Max(1, capture.Height));
        if (checked((long)capture.Width * (long)capture.Height * (_device.ExtendedColor ? 9 : 5) * 2) > budgetBytes)
            throw new InvalidOperationException("Metal projection layer budget exceeded.");
        var device = transform.ToDeviceComposite(_state.Matrix);
        return _states.Save(() =>
        {
            Flush(); var parent = _target; var state = _state;
            var target = _device.CreateTarget(capture); _layers.Add(target); _target = target;
            _state = state with { Clip = capture };
            ClearTarget(); _device.BatchMask = null;
            return () =>
            {
                Flush();
                MetalDrawingBackend.Target? projected = null;
                try
                {
                    if (_aborted) return;
                    projected = ProjectLayer(target, device, parent, state);
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    if (projected is not null) Composite(projected, White);
                }
                finally
                {
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    _layers.Remove(target); _device.ReleaseTarget(target); _device.ReleaseTarget(projected); _device.BatchTexture = null;
                }
            };
        });
    }

    private MetalDrawingBackend.Target? ProjectLayer(MetalDrawingBackend.Target source, DrawingProjectiveTransform device,
        MetalDrawingBackend.Target? parent, State state)
    {
        if (!device.TryInvert(out var inverse)) return null;
        var surface = parent?.Bounds ?? new Rect(0, 0, _info.PixelWidth, _info.PixelHeight);
        var s = source.Bounds;
        var area = device.TryTransformBounds(s, out var bounds) ? bounds : surface;
        area = PixelBounds(Intersection(Intersection(area, state.Clip), surface));
        if (area.Width < 1 || area.Height < 1) return null;
        var temp = _device.CreateTarget(area);
        try
        {
            float[] u = [F(area.X), F(area.Y), F(area.Width), F(area.Height),
                F(inverse.M11), F(inverse.M21), F(inverse.M31), F(inverse.M12), F(inverse.M22), F(inverse.M32), F(inverse.M13), F(inverse.M23), F(inverse.M33),
                F(device.M13), F(device.M23), F(device.M33), F(s.X), F(s.Y), F(s.Width), F(s.Height)];
            using var encoder = Frame.Encoder(temp, clear: true);
            try
            {
                encoder.SetRenderPipelineState(_device.Projection); encoder.SetDepthStencilState(_device.Keep);
                Frame.Use(source.Texture); encoder.SetFragmentTexture(source.Texture.Native, 0);
                encoder.SetFragmentSamplerState(_device.Linear, 0); Frame.Uniforms(encoder, u, vertex: false);
                encoder.DrawPrimitives(MTLPrimitiveType.Triangle, 0, 6); _device.DrawCalls++;
            }
            finally { encoder.EndEncoding(); }
            return temp;
        }
        catch { _device.ReleaseTarget(temp); throw; }
    }
}
