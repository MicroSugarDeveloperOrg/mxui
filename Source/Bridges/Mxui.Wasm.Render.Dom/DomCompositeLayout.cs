using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginDisclosureLayout(DrawingDisclosurePanel panel)
    {
        if (ContentIdentities is not { } identities || panel.GetType() != typeof(DrawingDisclosurePanel) ||
            panel.Children.Count is < 1 or > 2 || panel.LayoutRect is not { Width: > 0, Height: > 0 } bounds)
            return null;

        var horizontal = panel.ExpandDirection is ExpandDirection.Left or ExpandDirection.Right;
        var slots = new List<(IDrawingElement Child, Rect Slot)>(2);
        foreach (var child in panel.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, panel)) continue;
            if (child is not DrawingElement element || element.ZIndex != 0 || !element.TryGetArrangedSlot(out var logicalSlot)) return null;
            slots.Add((child, DrawingFlowLayout.ConvertSlot(panel, logicalSlot)));
        }
        if (slots.Count == 0) return null;
        slots.Sort((left, right) => horizontal ? left.Slot.X.CompareTo(right.Slot.X) : left.Slot.Y.CompareTo(right.Slot.Y));

        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var tracks = new List<double>(slots.Count * 6);
        double offset = 0;
        foreach (var (child, slot) in slots)
        {
            if (Math.Abs((horizontal ? slot.X : slot.Y) - offset) > .001) return null;
            var extent = horizontal ? slot.Width : slot.Height;
            var rect = child.LayoutRect;
            indices.Add(child, indices.Count);
            tracks.Add(identities.GetId(child)); tracks.Add(extent);
            tracks.Add(rect.X - slot.X); tracks.Add(rect.Y - slot.Y);
            tracks.Add(rect.Width); tracks.Add(rect.Height);
            offset += extent;
        }
        var data = tracks.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginDisclosureLayout(ImmediateSession,
            bounds.Width, bounds.Height, horizontal, data));
    }

    private IDisposable? TryBeginLayoutRegion(IDrawingElement element)
    {
        if (element.IsDisposed || !element.IsVisible || element.LayoutRect is not { Width: > 0, Height: > 0 } rect)
            return null;
        if (element is DrawingCarouselSlide { IsCurrent: true, VisualParent: DrawingCarouselPresenter presenter } slide &&
            DrawingTree.ResolveSource(presenter, DrawingSourceReference.TemplatedParent) is DrawingCarousel carousel &&
            DomNativeControlPolicy.IsNativeCarousel(carousel) &&
            ReferenceEquals(carousel.TemplateNameScope?.Find<IDrawingCarouselPresenter>("PART_ItemsPresenter"), presenter))
        {
            var name = DrawingControlText.Get(carousel, "Carousel.Slide", new Dictionary<string, object?>
                { ["index"] = carousel.SelectedIndex + 1, ["count"] = carousel.SlideCount });
            if (DomInterop.BeginLayoutRegion(ImmediateSession, "slide", name, "", rect.Width, rect.Height))
                return new LayoutRegionScope(this);
        }
        if (element is DrawingBorder pane && pane.VisualParent is DrawingSplitViewPanel &&
            DrawingTree.ResolveSource(pane, DrawingSourceReference.TemplatedParent) is DrawingSplitView view &&
            view.GetType() == typeof(DrawingSplitView) && !view.IsDisposed && view.CurrentPaneLength > 0 &&
            ReferenceEquals(view.TemplateNameScope?.Find<DrawingBorder>("PART_PaneRoot"), pane))
        {
            if (DomInterop.BeginLayoutRegion(ImmediateSession, "pane", DrawingControlText.Get(view, "Navigation.Pane"),
                view.IsPaneOpen ? "open" : "compact", rect.Width, rect.Height))
                return new LayoutRegionScope(this);
        }
        return null;
    }

    private sealed class LayoutRegionScope(WasmDrawingSession owner) : IDisposable
    {
        public void Dispose() => DomInterop.EndLayoutRegion(owner.ImmediateSession);
    }
}

internal static partial class DomInterop
{
    [JSImport("beginDisclosureLayout", WasmDrawingInterop.Module)]
    internal static partial bool BeginDisclosureLayout(JSObject session, double width, double height, bool horizontal, double[] tracks);
    [JSImport("beginLayoutRegion", WasmDrawingInterop.Module)]
    internal static partial bool BeginLayoutRegion(JSObject session, string kind, string label, string state, double width, double height);
    [JSImport("endLayoutRegion", WasmDrawingInterop.Module)]
    internal static partial void EndLayoutRegion(JSObject session);
}
