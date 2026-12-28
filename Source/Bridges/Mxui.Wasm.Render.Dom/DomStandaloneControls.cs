using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDisposable? TryBeginStandaloneControl(IDrawingElement element)
    {
        if (element.IsDisposed || !element.IsVisible || element is not IDrawingSemanticElement semantic) return null;
        var kind = element switch
        {
            DrawingScrollBar bar when bar.GetType() == typeof(DrawingScrollBar) && HasStandaloneTrack(bar) => "scrollbar",
            DrawingImageView image when image.GetType() == typeof(DrawingImageView) && image.IsSemanticVisible => "image",
            DrawingTimeline timeline when StandardTimelinePresenter(timeline) is not null => "timeline",
            DrawingTimelineItem item when item.GetType() == typeof(DrawingTimelineItem) &&
                item.VisualParent is DrawingTimelinePresenter presenter &&
                DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is DrawingTimeline owner &&
                ReferenceEquals(StandardTimelinePresenter(owner), presenter) &&
                ReferenceEquals(DrawingTree.ResolveSource(item, DrawingSourceReference.TemplatedParent), owner) => "timeline-item",
            _ => null
        };
        if (kind is null || NativeSemantics?.GetElementId(element) is not int id || id <= 0) return null;
        var name = DrawingAutomation.GetName((DrawingElement)element) ?? semantic.SemanticName ?? "";
        if (!DomInterop.BeginStandaloneControl(ImmediateSession, id, name, semantic.IsSemanticEnabled && element.IsInputEnabled,
            element.LayoutRect.Width, element.LayoutRect.Height, kind, element is DrawingScrollBar { Orientation: Orientation.Vertical }))
            return null;
        return new NativeControlScope(this);
    }

    private static DrawingTimelinePresenter? StandardTimelinePresenter(DrawingTimeline timeline)
        => timeline.GetType() == typeof(DrawingTimeline) &&
            timeline.TemplateNameScope?.Find<DrawingTimelinePresenter>("PART_ItemsPresenter") is { IsDisposed: false, IsVisible: true } presenter &&
            presenter.GetType() == typeof(DrawingTimelinePresenter) &&
            ReferenceEquals(DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent), timeline)
            ? presenter : null;

    private static bool HasStandaloneTrack(DrawingScrollBar bar)
        => bar.TemplateNameScope?.Find<DrawingRangePresenter>("PART_Track") is { IsDisposed: false, IsVisible: true } track &&
            ReferenceEquals(DrawingTree.ResolveSource(track, DrawingSourceReference.TemplatedParent), bar) &&
            !(DrawingTree.ResolveSource(bar, DrawingSourceReference.TemplatedParent) is DrawingScrollViewer viewer &&
              (ReferenceEquals(viewer.HorizontalScrollBar, bar) || ReferenceEquals(viewer.VerticalScrollBar, bar)));
}

internal static partial class DomInterop
{
    [JSImport("beginStandaloneControl", WasmDrawingInterop.Module)]
    internal static partial bool BeginStandaloneControl(JSObject session, int id, string name, bool enabled,
        double width, double height, string kind, bool vertical);
}
