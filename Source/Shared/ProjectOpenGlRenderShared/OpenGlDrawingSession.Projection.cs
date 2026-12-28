using MicroSugar.Mxui.Media;

#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// 3D projection (Rotate3DTransform): the subtree is captured in a target; on close a pass maps each destination pixel
// back through the inverse device homography (perspective-exact, linear sampling) into a temporary target that is
// composited like any layer. Ancestor clips apply to the projected output, not to the captured source.
internal sealed unsafe partial class OpenGlDrawingSession : IProjectiveDrawingContext
{
    public IDrawingState PushProjection(DrawingProjectiveTransform transform, Rect? sourceBounds, long budgetBytes, EffectLayerKey key)
    {
        Check(); if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (!transform.TryInvert(out _)) throw new ArgumentOutOfRangeException(nameof(transform), "An edge-on projection has no visible output.");
        if (_layers.Count >= 16) throw new InvalidOperationException("OpenGL effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = PixelBounds(sourceBounds is Rect bounds ? Map(_state.Matrix, bounds) : _target!.Bounds);
        if (capture.Width < 1 || capture.Height < 1) capture = new Rect(capture.X, capture.Y, Math.Max(1, capture.Width), Math.Max(1, capture.Height));
        if (checked((long)capture.Width * (long)capture.Height * 8 * (_device.Hdr ? 2 : 1)) > budgetBytes)
            throw new InvalidOperationException("OpenGL projection layer budget exceeded.");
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
                OpenGlDrawingBackend.Target? projected = null;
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

    private OpenGlDrawingBackend.Target? ProjectLayer(OpenGlDrawingBackend.Target source, DrawingProjectiveTransform device,
        OpenGlDrawingBackend.Target? parent, State state)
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
            _target = temp; Bind(); ClearTarget();
            _device.EnsureProjection(); var u = _device.ProjectionUniforms;
            Gl.Disable(0x0be2); Gl.UseProgram(_device.ProjectionProgram); Gl.BindVertexArray(_device.ProjectionVao); Gl.BindBuffer(0x8892, _device.ProjectionBuffer);
            float l = F(area.X), t = F(area.Y), r = F(area.Right), b = F(area.Bottom);
            float[] vertices = [l, t, r, t, l, b, l, b, r, t, r, b];
            fixed (float* p = vertices) Gl.BufferData(0x8892, vertices.Length * sizeof(float), p, 0x88e0);
            Gl.Uniform2f(u["resolution"], F(area.Width), F(area.Height)); Gl.Uniform2f(u["origin"], l, t);
            Gl.ActiveTexture(0x84c0); Gl.BindTexture(0x0de1, source.Texture.Handle); Gl.Uniform1i(u["image"], 0);
            // Column-vector rows of the inverse: x = M11·X + M21·Y + M31, y = M12·X + M22·Y + M32, w = M13·X + M23·Y + M33.
            Gl.Uniform4f(u["row0"], F(inverse.M11), F(inverse.M21), F(inverse.M31), 0);
            Gl.Uniform4f(u["row1"], F(inverse.M12), F(inverse.M22), F(inverse.M32), 0);
            Gl.Uniform4f(u["row2"], F(inverse.M13), F(inverse.M23), F(inverse.M33), 0);
            Gl.Uniform4f(u["forwardW"], F(device.M13), F(device.M23), F(device.M33), 0);
            Gl.Uniform4f(u["source"], F(s.X), F(s.Y), F(s.Width), F(s.Height));
            Gl.DrawArrays(0x0004, 0, 6); _device.DrawCalls++; Gl.Enable(0x0be2);
            return temp;
        }
        catch { Gl.Enable(0x0be2); _device.ReleaseTarget(temp); throw; }
    }
}
