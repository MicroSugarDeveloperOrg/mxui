using MicroSugar.Mxui.Rendering;

#if MXUI_WEBGL2
namespace MicroSugar.Mxui.Wasm.Rendering.WebGL2;
#elif MXUI_WASM_SKIA
namespace MicroSugar.Mxui.Wasm.Rendering.Skia;
#elif MXUI_WASM_DOM
namespace MicroSugar.Mxui.Wasm.Rendering.Dom;
#else
namespace MicroSugar.Mxui.Wasm.Rendering;
#endif

// Blend layers (opacity mask, element / image blend modes), composited natively by each browser renderer:
// Canvas2D (offscreen canvas + globalCompositeOperation) and CanvasKit (SaveLayer blend paint) have every mode; WebGL2
// composites Porter-Duff modes with blend factors (masks work; separable modes not yet); DOM uses CSS mix-blend-mode
// (separable / HSL modes and plus-lighter; no Porter-Duff, so no masks).
internal sealed partial class WasmDrawingSession : IBlendLayerDrawingContext
{
    public bool SupportsBlendMode(DrawingBlendMode mode) =>
#if MXUI_WEBGL2
        mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Plus;
#elif MXUI_WASM_DOM
        mode is DrawingBlendMode.SourceOver or >= DrawingBlendMode.Plus and <= DrawingBlendMode.Luminosity;
#else
        mode is >= DrawingBlendMode.SourceOver and <= DrawingBlendMode.Luminosity;
#endif

    public IDrawingState PushBlendLayer(double opacity, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        DrawingOpacity.Validate(opacity);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is Rect supplied) Validate(supplied);
        return _states.Save(() =>
        {
            var area = sourceBounds ?? default;
            WasmDrawingInterop.PushBlendLayer(ImmediateSession, opacity, (int)blendMode, sourceBounds is not null, area.X, area.Y, area.Width, area.Height, budgetBytes);
            return () => WasmDrawingInterop.PopBlendLayer(ImmediateSession);
        });
    }
}
