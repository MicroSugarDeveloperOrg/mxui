using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

internal sealed unsafe partial class MetalDrawingBackend
{
    private readonly Action _shaderRedraw;
    private Dictionary<DrawingShader, IMTLRenderPipelineState?>? _shaders;
    private HashSet<DrawingShader>? _failedShaders;
    private Texture? _transparent;

    internal Texture TransparentInput => _transparent ??= UploadEffect(1, 1, new byte[4]);

    // A null entry means pending or failed. Never compile or retry on the render thread.
    internal IMTLRenderPipelineState? ShaderPipeline(DrawingShaderEffect effect)
        => ShaderPipeline(effect, out _);

    internal IMTLRenderPipelineState? ShaderPipeline(DrawingShaderEffect effect, out bool pending)
    {
        pending = true;
        var cache = _shaders ??= new();
        var shader = effect.Shader;
        lock (cache)
        {
            if (cache.TryGetValue(shader, out var pipeline))
            {
                pending = pipeline is null && _failedShaders?.Contains(shader) != true;
                return pipeline;
            }
            cache.Add(shader, null);
        }
        CompileShader(cache, shader, effect.Sources);
        return null;
    }

    private void CompileShader(Dictionary<DrawingShader, IMTLRenderPipelineState?> cache, DrawingShader shader,
        IReadOnlyDictionary<string, string> sources)
    {
        _ = Task.Run(() =>
        {
            using var pool = new Foundation.NSAutoreleasePool();
            try
            {
                using var options = new MTLCompileOptions();
                using var library = Device.CreateLibrary(sources["MSL"] + Vertex, options, out var error);
                using (error)
                    if (library is null) throw new NotSupportedException(error?.LocalizedDescription);
                var compiled = Pipeline(library, "mxVertex", "Effect", false, true);
                lock (cache)
                {
                    if (_shaders is null) { compiled.Dispose(); return; }
                    _shaders[shader] = compiled;
                }
                _dispatch(() => { if (!_disposed) _shaderRedraw(); });
            }
            catch (Exception ex)
            {
                lock (cache)
                {
                    if (_shaders is null) return;
                    (_failedShaders ??= new()).Add(shader);
                }
                _dispatch(() => { if (!_disposed) _shaderRedraw(); });
                Console.Error.WriteLine($"Metal shader {shader.Name}: {ex.Message}");
            }
        });
    }

    private const string Vertex = """

        vertex float4 mxVertex(uint id [[vertex_id]]) {
            const float2 p[6]={float2(-1,-1),float2(1,-1),float2(-1,1),float2(-1,1),float2(1,-1),float2(1,1)};
            return float4(p[id],0,1);
        }
        """;

    private void DisposeShaders()
    {
        if (_shaders is not { } cache) return;
        lock (cache)
        {
            foreach (var pipeline in cache.Values) pipeline?.Dispose();
            _shaders = null;
        }
        if (_transparent is not null) ReleaseTexture(_transparent);
    }
}

internal sealed unsafe partial class MetalDrawingSession : IShaderEffectLayerDrawingContext
{
    private int _shaderFallbacks;
    internal bool HasPendingShader { get; private set; }
    private sealed record ShaderPass(IMTLRenderPipelineState Pipeline, DrawingShaderEffect Effect, Rect Element, DrawingTransform Matrix);

    public bool SupportsShaderEffects => true;

    public IDrawingState PushShaderEffect(DrawingShaderEffect effect, Rect elementBounds, Rect? layerBounds, long budgetBytes)
    {
        Check();
        ArgumentNullException.ThrowIfNull(effect);
        if (elementBounds.IsEmpty) return Save();
        if (_device.ShaderPipeline(effect, out var pending) is not { } pipeline)
        {
            // An ancestor bitmap cache must not pin the unfiltered first frame.
            HasPendingShader |= pending;
            _shaderFallbacks++;
            return Save();
        }
        var m = _state.Matrix;
        if (m.M11 * m.M22 == m.M12 * m.M21) return Save();
        return PushLayer(0, 0, 0, null, 1, budgetBytes, layerBounds, shader: new(pipeline, effect, elementBounds, m));
    }

    private void EncodeShader(MetalDrawingBackend.Target source, MetalDrawingBackend.Target destination, ShaderPass pass)
    {
        var effect = pass.Effect;
        Span<float> data = stackalloc float[DrawingShaderLayout.ValueOffset + ((effect.Values.Length + 3) & ~3)];
        DrawingShaderLayout.Write(data, effect, pass.Element, pass.Matrix, source.Bounds.X, source.Bounds.Y);
        var inputs = effect.Images.IsEmpty ? Array.Empty<MetalDrawingBackend.Texture>() : new MetalDrawingBackend.Texture[effect.Images.Length];
        Frame.Use(source.Texture);
        for (int i = 0; i < inputs.Length; i++)
        {
            var texture = inputs[i] = effect.Images[i] is { } image ? _device.Image(image) : _device.TransparentInput;
            Frame.Use(texture);
            data[10 + 4 * i] = texture.Width;
            data[11 + 4 * i] = texture.Height;
        }
        using var encoder = Frame.Encoder(destination, clear: true);
        try
        {
            encoder.SetRenderPipelineState(pass.Pipeline);
            encoder.SetDepthStencilState(_device.Keep);
            encoder.SetFragmentTexture(source.Texture.Native, 0);
            for (int i = 0; i < inputs.Length; i++) encoder.SetFragmentTexture(inputs[i].Native, (nuint)(i + 1));
            fixed (float* ptr = data) encoder.SetFragmentBytes((nint)ptr, (nuint)(data.Length * sizeof(float)), 0);
            encoder.DrawPrimitives(MTLPrimitiveType.Triangle, 0, 6);
            _device.DrawCalls++;
        }
        finally { encoder.EndEncoding(); }
    }
}
