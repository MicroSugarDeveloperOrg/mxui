using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginPopupRegion(IDrawingElement element)
    {
        if (ContentIdentities is not { } identities || element is not DrawingPopup { IsOpen: true } popup) return null;
        var type = popup.GetType();
        if (type != typeof(DrawingPopup) && type != typeof(DrawingOverlayPopup) &&
            type != typeof(DrawingDrawer) && type != typeof(DrawingOverlayMessageBox) && type != typeof(DrawingFlyout)) return null;

        var blocked = popup.VisualRoot is IDrawingSemanticScope { IsSemanticScopeActive: true } scope &&
            !scope.IsInSemanticScope(popup);
        var overlay = popup as DrawingOverlayPopup;
        var name = overlay?.Title as string ?? (popup.PlacementTarget as IDrawingSemanticElement)?.SemanticName ?? "";
        if (!DomInterop.BeginPopupRegion(ImmediateSession, identities.GetId(popup), name,
            popup.LayoutRect.Width, popup.LayoutRect.Height, overlay?.IsModal == true, blocked)) return null;
        return new PopupRegionScope(this);
    }

    private sealed class PopupRegionScope(WasmDrawingSession owner) : IDisposable
    {
        public void Dispose() => DomInterop.EndPopupRegion(owner.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginPopupRegion", WasmDrawingInterop.Module)]
    internal static partial bool BeginPopupRegion(JSObject session, int id, string name, double width, double height, bool modal, bool blocked);
    [JSImport("endPopupRegion", WasmDrawingInterop.Module)]
    internal static partial void EndPopupRegion(JSObject session);
}
