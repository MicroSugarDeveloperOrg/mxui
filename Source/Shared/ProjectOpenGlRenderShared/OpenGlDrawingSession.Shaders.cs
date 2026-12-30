#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

public sealed unsafe partial class OpenGlDrawingBackend
{
    internal sealed class ShaderProgram(GlApi gl, uint handle)
    {
        internal readonly uint Handle = handle;
        internal readonly int Data = gl.Location(handle, "mxData[0]");
        internal readonly int[] Inputs = [gl.Location(handle, "mxImage0"), gl.Location(handle, "mxImage1"),
            gl.Location(handle, "mxImage2"), gl.Location(handle, "mxImage3")];
    }

    private Dictionary<DrawingShader, ShaderProgram?>? _shaders;
    private System.Runtime.CompilerServices.ConditionalWeakTable<DrawingImage, DrawingImage>? _shaderImages;

    private Dictionary<DrawingShader, uint>? _pendingShaders;
    private bool? _parallelCompile;

    internal ShaderProgram? GetShader(DrawingShaderEffect effect, out bool pending)
    {
        pending = false;
#if MXUI_GLES
        const string language = "GLSLES300";
#else
        const string language = "GLSL330";
#endif
        var cache = _shaders ??= new();
        if (cache.TryGetValue(effect.Shader, out var cached)) return cached;
        if (!effect.Shader.Sources.TryGetValue(language, out var source))
        {
            cache[effect.Shader] = null;
            var detail = $"{effect.Shader.Name}: no compatible {language} shader source. Drawing original content.";
            System.Diagnostics.Trace.TraceWarning(detail);
            RenderPerformanceDiagnostics.Count("Effects.Shader.MissingVariant", detail);
            return null;
        }
        uint handle = 0;
        try
        {
            if (_pendingShaders is null || !_pendingShaders.TryGetValue(effect.Shader, out handle))
            {
                using var timing = RenderPerformanceDiagnostics.Begin("Effects.Shader.Compile", effect.Shader.Name);
                bool defer = _parallelCompile ??= Gl.HasParallelCompile();
                if (Hdr) source = source.Insert(source.IndexOf('\n') + 1, "#define MX_LINEAR_TARGET 1\n");
                handle = Gl.Program(GlShaders.FilterVertex, source, defer);
                if (defer)
                {
                    (_pendingShaders ??= new())[effect.Shader] = handle;
                    pending = true;
                    return null;
                }
            }
            if (_parallelCompile == true)
            {
                if (!Gl.LinkComplete(handle))
                {
                    pending = true;
                    return null;
                }
                _pendingShaders!.Remove(effect.Shader);
            }
            return cache[effect.Shader] = new ShaderProgram(Gl, handle);
        }
        catch (InvalidOperationException error)
        {
            _pendingShaders?.Remove(effect.Shader);
            if (handle != 0) Gl.DeleteProgram(handle);
            cache[effect.Shader] = null;
            var detail = $"{language} {effect.Shader.Name}: {error.Message}";
            System.Diagnostics.Trace.TraceWarning(detail);
            RenderPerformanceDiagnostics.Count("Effects.Shader.CompileFailed", detail);
            return null;
        }
    }

    // Premultiply before bilinear sampling so hidden RGB cannot bleed into translucent edges.
    internal Texture ShaderImage(DrawingImage? image)
    {
        image ??= MissingImage.Value;
        var converted = (_shaderImages ??= new()).GetValue(image, static source =>
        {
            byte[]? data = null;
            var bytes = source.PixelsForReadOnlyUse;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                int alpha = bytes[i + 3];
                if (alpha == 255) continue;
                data ??= source.CopyRgba32Pixels();
                for (int j = i; j < i + 3; j++) data[j] = (byte)((data[j] * alpha + 127) / 255);
            }
            return data is null ? source : DrawingImage.FromOwnedRgba32(source.PixelWidth, source.PixelHeight, data);
        });
        return Image(converted);
    }

    private static class MissingImage
    {
        internal static readonly DrawingImage Value = DrawingImage.FromRgba32(1, 1, new byte[4]);
    }
}

internal sealed unsafe partial class OpenGlDrawingSession : IShaderEffectLayerDrawingContext
{
    private int _pendingShaderLayers;
    public bool SupportsShaderEffects => true;

    public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes)
    {
        Check();
        ArgumentNullException.ThrowIfNull(effect);
        var m = _state.Matrix;
        if (m.M11 * m.M22 == m.M12 * m.M21) return Save();
        if (elementBounds.IsEmpty) return Save();
        if (_device.GetShader(effect, out var pending) is not { } shader)
        {
            if (!pending) return Save();
            _pendingShaderLayers++;
            return new PendingShaderState(Save());
        }
        return ClippedLayer.Push(this, layerBounds, () => PushLayer(0, 0, 0, null, 1, budgetBytes, layerBounds,
            shader: shader, effect: effect, element: elementBounds));
    }

    private void Shade(OpenGlDrawingBackend.Target source, OpenGlDrawingBackend.Target destination,
        OpenGlDrawingBackend.ShaderProgram program, DrawingShaderEffect effect, Rect element, DrawingTransform matrix)
    {
        _device.EnsureFilterVertices();
        Span<float> data = stackalloc float[DrawingShaderLayout.ValueOffset + ((effect.Values.Length + 3) & ~3)];
        DrawingShaderLayout.Write(data, effect, element, matrix, source.Bounds.X, source.Bounds.Y, source.Texture.Height);

        // The ordinary drawing path borrows only units 0..2. Save unit 3 lazily.
        int texture = 0, sampler = 0;
        if (effect.Images.Length == 3)
        {
            Gl.ActiveTexture(0x84c3);
            texture = Gl.Integer(0x8069);
            sampler = Gl.Integer(0x8919);
        }
        try
        {
            Gl.UseProgram(program.Handle);
            for (int i = 0; i < effect.Images.Length; i++)
            {
                var input = _device.ShaderImage(effect.Images[i]);
                Gl.ActiveTexture((uint)(0x84c1 + i));
                Gl.BindSampler((uint)(1 + i), 0);
                Gl.BindTexture(0x0de1, input.Handle);
                Gl.Uniform1i(program.Inputs[i + 1], i + 1);
            }
            Gl.BindFramebuffer(0x8d40, destination.Framebuffer);
            Gl.Viewport(0, 0, destination.Texture.Width, destination.Texture.Height);
            Gl.BindVertexArray(_device.FilterVao);
            Gl.ActiveTexture(0x84c0);
            Gl.BindTexture(0x0de1, source.Texture.Handle);
            Gl.Uniform1i(program.Inputs[0], 0);
            fixed (float* values = data) Gl.Uniform4fv(program.Data, data.Length / 4, values);
            Gl.Disable(0x0be2);
            Gl.DrawArrays(0x0004, 0, 6);
            _device.DrawCalls++;
        }
        finally
        {
            Gl.Enable(0x0be2);
            if (effect.Images.Length == 3)
            {
                Gl.ActiveTexture(0x84c3);
                Gl.BindTexture(0x0de1, (uint)texture);
                Gl.BindSampler(3, (uint)sampler);
                Gl.ActiveTexture(0x84c0);
            }
        }
    }
}
