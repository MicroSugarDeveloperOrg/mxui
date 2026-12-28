using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    internal bool InteractiveTemplateLayoutEnabled { get; init; }

    private static bool IsInteractiveTemplatePanel(DrawingPanel panel)
    {
        for (IDrawingElement? node = panel; node is not null; node = node.VisualParent)
        {
            if (!DomNativeControlPolicy.IsInteractiveTemplateContainer(node.GetType())) return false;
            if (node.VisualParent is DrawingContentControl control && control.GetType() == typeof(DrawingContentControl) &&
                ReferenceEquals(control.TemplateRoot, node))
                return DomNativeControlPolicy.InteractiveTemplateBranch(node, out var interactive) && interactive;
            if (node.VisualParent is DrawingContentPresenter presenter &&
                DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is DrawingContentControl row &&
                row is DrawingListBoxItem or DrawingTreeViewRow)
                return DomNativeControlPolicy.NativeStandaloneSelectionRow(row, out var interactiveRow) is not null && interactiveRow &&
                    ReferenceEquals(row.TemplateNameScope?.Find<DrawingContentPresenter>("PART_ContentPresenter"), presenter);
        }
        return false;
    }

    private sealed class ChildScope(WasmDrawingSession session) : IDisposable
    {
        public void Dispose() => DomInterop.EndInteractiveTemplateChild(session.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginInteractiveTemplateChild", WasmDrawingInterop.Module)]
    internal static partial void BeginInteractiveTemplateChild(JSObject session, int index);
    [JSImport("endInteractiveTemplateChild", WasmDrawingInterop.Module)]
    internal static partial void EndInteractiveTemplateChild(JSObject session);
    [JSImport("endInteractiveTemplate", WasmDrawingInterop.Module)]
    internal static partial void EndInteractiveTemplate(JSObject session);
}
