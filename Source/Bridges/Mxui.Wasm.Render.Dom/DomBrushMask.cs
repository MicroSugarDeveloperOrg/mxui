using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession : IBrushMaskDrawingContext
{
    public IDrawingState? TryPushMaskedLayer(Brush mask, Rect maskBounds, DrawingBlendMode blendMode, Rect? sourceBounds, long budgetBytes)
    {
        CheckAccess(); Validate(maskBounds);
        if (budgetBytes <= 0) throw new ArgumentOutOfRangeException(nameof(budgetBytes));
        if (sourceBounds is { } bounds) Validate(bounds);
        if (!SupportsBlendMode(blendMode)) throw new ArgumentOutOfRangeException(nameof(blendMode));
        if (!DomBrushMaskPaint.TryCreate(mask, maskBounds, out var image)) return null;
        return _states.Save(() =>
        {
            DomInterop.PushBrushMask(ImmediateSession, image, (int)blendMode, maskBounds.X, maskBounds.Y, maskBounds.Width, maskBounds.Height);
            return () => DomInterop.PopBrushMask(ImmediateSession);
        });
    }
}

internal static partial class DomInterop
{
    [JSImport("pushBrushMask", WasmDrawingInterop.Module)]
    internal static partial void PushBrushMask(JSObject session, string image, int mode, double x, double y, double width, double height);
    [JSImport("popBrushMask", WasmDrawingInterop.Module)]
    internal static partial void PopBrushMask(JSObject session);
}
