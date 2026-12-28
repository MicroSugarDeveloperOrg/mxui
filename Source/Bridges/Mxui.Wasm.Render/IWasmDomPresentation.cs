using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering;

// Shared host lifecycle/input, independent presentation and resource caches.
// Internal bridge seam, not a second public render registration system.
internal interface IWasmDomPresentation : IDisposable
{
    void AttachTextOwner(SurfaceLayoutLifetime owner);
    TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature;
    JSObject Create(Action changed, Action<double> frame);
    IDrawingSession Begin(JSObject element, RenderSurfaceInfo info, Action completed, DrawingSemanticBridge semantics);
    void Reset(bool preservePrototypeStyles = false);
    bool? ApplyNativeEditorText(int id, string text, int caret);
    bool ApplyRichEditorCommand(JSObject state, int id, string pattern, string text, int start, int end);
    void SyncEditors(JSObject state, DrawingSemanticBridge semantics, IReadOnlyList<DrawingSemanticNode> nodes);
}
