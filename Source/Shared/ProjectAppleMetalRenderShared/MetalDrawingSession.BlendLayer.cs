using Metal;

namespace MicroSugar.Mxui.Rendering.Metal;

// Blend layers (opacity mask, element / image blend modes): the subtree renders into a layer target composited with a
// pipeline carrying the Porter-Duff mode's blend factors (masks use DestinationIn). Separable / HSL modes need the
// destination in a shader and are not provided yet: SupportsBlendMode reports them, and elements draw source-over.
internal sealed unsafe partial class MetalDrawingSession : IBlendLayerDrawingContext
{
    private IMTLRenderPipelineState? _compositePipeline;

    public bool SupportsBlendMode(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Plus;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        Check(); DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_layers.Count >= 16) throw new InvalidOperationException("Metal effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = Intersection(_state.Clip, _target!.Bounds);
        if (sourceBounds is Rect bounds) capture = Intersection(capture, Map(_state.Matrix, bounds));
        capture = PixelBounds(capture);
        var bytes = checked((long)capture.Width * (long)capture.Height * (_device.ExtendedColor ? 9 : 5));
        if (bytes > budgetBytes) throw new InvalidOperationException("Metal blend layer budget exceeded.");
        return _states.Save(() =>
        {
            Flush(); var parent = _target; var state = _state;
            var target = _device.CreateTarget(capture); _layers.Add(target); _target = target;
            ClearTarget(); _device.BatchMask = null;
            return () =>
            {
                Flush();
                try
                {
                    if (_aborted || blendMode == DrawingBlendMode.Destination) return;
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    // The presentation pass has no stencil attachment: composite source-over there.
                    _compositePipeline = parent is null ? null : _device.BlendPipeline(blendMode);
                    try { Composite(target, new MicroSugar.Mxui.Media.Color((byte)Math.Round(opacity * 255), 255, 255, 255)); }
                    finally { _compositePipeline = null; }
                }
                finally
                {
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    _layers.Remove(target); _device.ReleaseTarget(target); _device.BatchTexture = null;
                }
            };
        });
    }
}
