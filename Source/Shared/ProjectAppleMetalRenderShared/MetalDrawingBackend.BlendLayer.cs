using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

// Blend-layer composite pipelines: the drawing shaders with a Porter-Duff mode's premultiplied blend factors. Created on
// first use per mode (startup and frames without blend layers pay nothing) from the retained shader library.
internal sealed unsafe partial class MetalDrawingBackend
{
    private IMTLLibrary? _library;
    private readonly Dictionary<DrawingBlendMode, IMTLRenderPipelineState> _blendPipelines = new();

    internal IMTLRenderPipelineState BlendPipeline(DrawingBlendMode mode)
    {
        Check();
        if (_blendPipelines.TryGetValue(mode, out var cached)) return cached;
        var (source, destination) = mode switch
        {
            DrawingBlendMode.Source => (MTLBlendFactor.One, MTLBlendFactor.Zero),
            DrawingBlendMode.DestinationOver => (MTLBlendFactor.OneMinusDestinationAlpha, MTLBlendFactor.One),
            DrawingBlendMode.SourceIn => (MTLBlendFactor.DestinationAlpha, MTLBlendFactor.Zero),
            DrawingBlendMode.DestinationIn => (MTLBlendFactor.Zero, MTLBlendFactor.SourceAlpha),
            DrawingBlendMode.SourceOut => (MTLBlendFactor.OneMinusDestinationAlpha, MTLBlendFactor.Zero),
            DrawingBlendMode.DestinationOut => (MTLBlendFactor.Zero, MTLBlendFactor.OneMinusSourceAlpha),
            DrawingBlendMode.SourceAtop => (MTLBlendFactor.DestinationAlpha, MTLBlendFactor.OneMinusSourceAlpha),
            DrawingBlendMode.DestinationAtop => (MTLBlendFactor.OneMinusDestinationAlpha, MTLBlendFactor.SourceAlpha),
            DrawingBlendMode.Xor => (MTLBlendFactor.OneMinusDestinationAlpha, MTLBlendFactor.OneMinusSourceAlpha),
            DrawingBlendMode.Plus => (MTLBlendFactor.One, MTLBlendFactor.One),
            _ => (MTLBlendFactor.One, MTLBlendFactor.OneMinusSourceAlpha),
        };
        var pipeline = Pipeline(_library ?? throw new ObjectDisposedException(nameof(MetalDrawingBackend)), "drawingVertex", "drawingFragment", true, true, source: source, destination: destination);
        _blendPipelines[mode] = pipeline;
        return pipeline;
    }
}
