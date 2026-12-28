#if MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Blend layers (opacity mask, element / image blend modes): the subtree renders into a layer target that is composited
// with the Porter-Duff mode's premultiplied blend factors (masks use DestinationIn). Separable / HSL modes need the
// destination in a shader and are not provided yet: SupportsBlendMode reports them, and elements draw source-over.
internal sealed unsafe partial class OpenGlDrawingSession : IBlendLayerDrawingContext
{
    private const uint Zero = 0, One = 1, SrcAlpha = 0x0302, OneMinusSrcAlpha = 0x0303, DstAlpha = 0x0304, OneMinusDstAlpha = 0x0305;

    public bool SupportsBlendMode(DrawingBlendMode mode) => mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Plus;

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        Check(); DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (_layers.Count >= 16) throw new InvalidOperationException("OpenGL effect nesting budget exceeded.");
        if (sourceBounds is Rect source) Bounds(source);
        var capture = Intersection(_state.Clip, _target!.Bounds);
        if (sourceBounds is Rect bounds) capture = Intersection(capture, Map(_state.Matrix, bounds));
        capture = PixelBounds(capture);
        var bytes = checked((long)capture.Width * (long)capture.Height * 4 * (_device.Hdr ? 2 : 1));
        if (bytes > budgetBytes) throw new InvalidOperationException("OpenGL blend layer budget exceeded.");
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
                    var (source, destination) = Factors(blendMode);
                    Gl.BlendFuncSeparate(source, destination, source, destination);
                    try { Composite(target, White, opacity); }
                    finally { Gl.BlendFuncSeparate(One, OneMinusSrcAlpha, One, OneMinusSrcAlpha); }
                }
                finally
                {
                    _target = parent; _state = state; _device.BatchMask = null; Bind();
                    _layers.Remove(target); _device.ReleaseTarget(target); _device.BatchTexture = null;
                }
            };
        });
    }

    private static (uint Source, uint Destination) Factors(DrawingBlendMode mode) => mode switch
    {
        DrawingBlendMode.Source => (One, Zero),
        DrawingBlendMode.DestinationOver => (OneMinusDstAlpha, One),
        DrawingBlendMode.SourceIn => (DstAlpha, Zero),
        DrawingBlendMode.DestinationIn => (Zero, SrcAlpha),
        DrawingBlendMode.SourceOut => (OneMinusDstAlpha, Zero),
        DrawingBlendMode.DestinationOut => (Zero, OneMinusSrcAlpha),
        DrawingBlendMode.SourceAtop => (DstAlpha, OneMinusSrcAlpha),
        DrawingBlendMode.DestinationAtop => (OneMinusDstAlpha, SrcAlpha),
        DrawingBlendMode.Xor => (OneMinusDstAlpha, OneMinusSrcAlpha),
        DrawingBlendMode.Plus => (One, One),
        _ => (One, OneMinusSrcAlpha),
    };
}
