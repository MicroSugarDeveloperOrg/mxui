using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

/// <summary>Only the last committed DOM frame can submit two-axis scroll input.</summary>
internal sealed class DomAxisScrolls
{
    private Dictionary<int, Lease> _live = new();
    private Dictionary<int, Lease> _drawing = new();
    private int _nextId;
    private bool _building;

    internal void BeginFrame() => _building = true;

    internal bool Present(IDrawingElement element, JSObject session, DrawingSemanticBridge? semantics)
    {
        if (!TryRead(element, out var state)) return false;
        var viewport = element;
        // Match the concrete mounted presenter, independent of semantic IDs.
        var lease = _live.Values.FirstOrDefault(value => ReferenceEquals(value.Viewport, viewport)) ??
            new Lease(checked(++_nextId), viewport);
        lease.Refresh(state);
        _drawing.Add(lease.Id, lease);
        DomInterop.BeginAxisScroll(session, lease.Id, lease.Generation, lease.Accepted,
            state.Width, state.Height, state.MaxX, state.MaxY, state.X, state.Y, state.AllowsInput, state.RightToLeft,
            state.Kind is ScrollKind.Table or ScrollKind.VerticalTree or ScrollKind.PopupTree or ScrollKind.PopupList ? 0 : semantics?.GetElementId(state.Owner) ?? 0, (int)state.Kind);
        return true;
    }

    internal bool Submit(JSObject report)
    {
        using (report)
        {
            if (_building || !_live.TryGetValue(report.GetPropertyAsInt32("id"), out var lease) ||
                report.GetPropertyAsInt32("generation") != lease.Generation)
                return false;
            var phase = report.GetPropertyAsInt32("phase");
            if (phase == 0) return lease.CanApply();
            return phase is 1 or 2 && lease.Submit(report.GetPropertyAsInt32("sequence"),
                report.GetPropertyAsDouble("x"), report.GetPropertyAsDouble("y"), flush: phase == 2);
        }
    }

    internal void Commit()
    {
        foreach (var lease in _live.Values)
            if (!_drawing.ContainsKey(lease.Id)) lease.Cancel();
        (_live, _drawing) = (_drawing, _live);
        _drawing.Clear();
        _building = false;
    }

    internal void Reset()
    {
        foreach (var lease in _live.Values) lease.Cancel();
        foreach (var lease in _drawing.Values) lease.Cancel();
        _live.Clear();
        _drawing.Clear();
        _building = false;
    }

    private static bool TryRead(IDrawingElement viewport, out State state)
    {
        state = default;
        if (viewport is not (DrawingDataGridPresenter or DrawingScrollContentPresenter) ||
            viewport.IsDisposed || !viewport.IsVisible || !viewport.IsHitTestVisible || viewport is not DrawingElement drawingViewport || drawingViewport.Clip is not null ||
            drawingViewport.VisualRoot is not DrawingScene scene)
            return false;

        var width = viewport.LayoutRect.Width;
        var height = viewport.LayoutRect.Height;
        var rightToLeft = DrawingFlowLayout.IsRightToLeft(viewport);
        DrawingPopup? popup = null;
        State candidate;
        if (viewport is DrawingDataGridPresenter grid)
        {
            if (!grid.TryGetNativeScrollState(out var model)) return false;
            candidate = new(grid, grid, scene, model.Attachment, model.DataRevision,
                model.RowLayoutVersion, model.ColumnLayoutVersion, model.RequestVersion, width, height,
                model.MaximumX, model.MaximumY, grid.HorizontalOffset, grid.VerticalOffset, model.AllowsInput, rightToLeft);
        }
        else
        {
            var content = (DrawingScrollContentPresenter)viewport;
            if (content.ScrollOwner?.Content is IDrawingTableScrollViewport)
            {
                if (!TryReadTreeTable(content, scene, rightToLeft, out candidate)) return false;
            }
            else if (DomNativeControlPolicy.NativeStackScrollItems(content, out var list, out var tree) is { } items &&
                content.ScrollOwner is { } stack && ReferenceEquals(stack.VisualRoot, scene))
            {
                var horizontal = items.IsHorizontal;
                var offset = horizontal ? stack.HorizontalOffset : stack.VerticalOffset;
                if (!items.TryGetStackScrollState(horizontal, out var model) ||
                    Math.Abs(offset - model.Offset) > .001) return false;
                if (tree is not null) popup = DomNativeControlPolicy.PopupTreeSelect(tree)?.DropDownPopup;
                else if (list is not null) popup = DomNativeControlPolicy.NativePickerListPopup(list);
                var kind = horizontal ? list is null ? ScrollKind.HorizontalItems : ScrollKind.HorizontalListBox :
                    tree is not null ? popup is null ? ScrollKind.VerticalTree : ScrollKind.PopupTree :
                    popup is not null ? ScrollKind.PopupList :
                    list is null ? ScrollKind.VerticalItems : ScrollKind.VerticalListBox;
                candidate = new(stack, items, scene, items.ItemsSource ?? (object)items,
                    tree?.SemanticItemsVersion ?? list?.SemanticItemsVersion ?? model.ItemsRevision,
                    model.LayoutVersion, 0, stack.ScrollRequestVersion,
                    width, height, horizontal ? stack.ScrollableWidth : 0, horizontal ? 0 : stack.ScrollableExtent,
                    horizontal ? offset : 0, horizontal ? 0 : offset, true, rightToLeft, kind, items.ItemTemplate);
            }
            else if (DomNativeControlPolicy.NativeSpatialScrollItems(content) is { } spatial &&
                content.ScrollOwner is { } spatialOwner && ReferenceEquals(spatialOwner.VisualRoot, scene))
            {
                if (!spatial.Viewport.Equals(new Rect(spatialOwner.HorizontalOffset, spatialOwner.VerticalOffset, width, height)) ||
                    !spatial.Extent.Equals(spatialOwner.Extent)) return false;
                candidate = new(spatialOwner, spatial, scene, spatial.ItemsSource ?? (object)spatial, spatial.ScrollLayoutRevision,
                    0, 0, spatialOwner.ScrollRequestVersion, width, height,
                    content.CanHorizontallyScroll ? spatialOwner.ScrollableWidth : 0,
                    content.CanVerticallyScroll ? spatialOwner.ScrollableExtent : 0,
                    spatialOwner.HorizontalOffset, spatialOwner.VerticalOffset, true, rightToLeft, ScrollKind.SpatialItems, spatial.ItemTemplate);
            }
            else if (DomNativeControlPolicy.NativeAxisScrollOwner(content) is { Content: { } child } viewer &&
                ReferenceEquals(viewer.VisualRoot, scene))
            {
                candidate = new(viewer, child, scene, child, 0, 0, 0, viewer.ScrollRequestVersion,
                    width, height, viewer.ScrollableWidth, content.CanVerticallyScroll ? viewer.ScrollableExtent : 0,
                    viewer.HorizontalOffset, viewer.VerticalOffset, true, rightToLeft, ScrollKind.Viewer);
            }
            else return false;
        }

        var (maxX, maxY, x, y) = (candidate.MaxX, candidate.MaxY, candidate.X, candidate.Y);
        var segmented = candidate.Kind != ScrollKind.Viewer;
        if (!(FitsAxis(width, maxX, segmented) && FitsAxis(height, maxY, segmented) && (maxX > 0 || maxY > 0) &&
            x >= 0 && y >= 0 && x <= maxX + .001 && y <= maxY + .001)) return false;
        for (IDrawingElement? node = viewport; node is not null; node = node.VisualParent)
        {
            if (!node.IsVisible || !node.IsHitTestVisible || !DrawingPresentation.GetTransform(node).IsIdentity ||
                node is DrawingElement drawing && (drawing.Effects.Count != 0 || drawing.OpacityMask is not null) ||
                !ReferenceEquals(node, viewport) && node is DrawingScrollContentPresenter parent &&
                    DomNativeControlPolicy.NativeScrollOwnsInput(parent)) return false;
        }
        // Managed snap gestures have distinct mandatory/single-step rules;
        // the DOM viewport mirrors their offset without competing for input.
        var allowsInput = candidate.AllowsInput && scene.AllowsNativeViewportScroll(popup) &&
            (candidate.Owner is not DrawingScrollViewer viewerWithSnap || DomNativeControlPolicy.NativeScrollCanOwnGestures(viewerWithSnap));
        state = candidate with { AllowsInput = allowsInput };
        return true;
    }

    private static bool FitsAxis(double size, double maximum, bool segmented) =>
        size > 0 && maximum >= 0 && (size + maximum <= DomNativeControlPolicy.MaximumNativeScrollExtent ||
            segmented &&
            size <= DomNativeControlPolicy.MaximumNativeScrollExtent - 1 && size + maximum <= 9_007_199_254_740_991d);

    private static bool TryReadTreeTable(DrawingScrollContentPresenter viewport, DrawingScene scene, bool rightToLeft, out State state)
    {
        state = default;
        if (viewport.GetType() != typeof(DrawingScrollContentPresenter) || !viewport.ClipToBounds ||
            !viewport.CornerRadius.IsZero ||
            viewport.ScrollOwner is not { IsDisposed: false, IsVisible: true } viewer ||
            viewer.GetType() != typeof(DrawingScrollViewer) || !viewer.IsInputEnabled ||
            viewer.IsIndependentScrollActive || DrawingFlowLayout.IsRightToLeft(viewer) != rightToLeft ||
            viewer.HorizontalSnapPointsType != SnapPointsType.None || viewer.VerticalSnapPointsType != SnapPointsType.None ||
            viewer.SnapInterval.X != 0 || viewer.SnapInterval.Y != 0 ||
            viewer.Content is not IDrawingTableScrollViewport table || viewer.Content is not IDrawingElement rows ||
            !ReferenceEquals(rows.VisualParent, viewport) || !table.TryGetTableScrollState(viewer, out var model) ||
            !ReferenceEquals(viewer.VisualRoot, scene)) return false;
        state = new(viewer, rows, scene, model.Source, model.Version, 0, 0, viewer.ScrollRequestVersion,
            viewport.LayoutRect.Width, viewport.LayoutRect.Height,
            viewport.CanHorizontallyScroll ? viewer.ScrollableWidth : 0,
            viewport.CanVerticallyScroll ? viewer.ScrollableExtent : 0,
            viewer.HorizontalOffset, viewer.VerticalOffset, model.AllowsInput, rightToLeft);
        return true;
    }

    private enum ScrollKind { Table, Viewer, HorizontalItems, HorizontalListBox, SpatialItems, VerticalItems, VerticalListBox, VerticalTree, PopupTree, PopupList }

    private readonly record struct State(IDrawingElement Owner, IDrawingElement Content, DrawingScene Scene,
        object Source, long Version, int RowLayoutVersion, int ColumnLayoutVersion, long RequestVersion,
        double Width, double Height, double MaxX, double MaxY, double X, double Y, bool AllowsInput, bool RightToLeft,
        ScrollKind Kind = ScrollKind.Table, object? ItemTemplate = null)
    {
        internal bool SameAuthority(State other) =>
            ReferenceEquals(Owner, other.Owner) && ReferenceEquals(Content, other.Content) &&
            ReferenceEquals(Scene, other.Scene) && ReferenceEquals(Source, other.Source) &&
            Version == other.Version && RowLayoutVersion == other.RowLayoutVersion &&
            ColumnLayoutVersion == other.ColumnLayoutVersion && Width == other.Width && Height == other.Height &&
            MaxX == other.MaxX && MaxY == other.MaxY && AllowsInput == other.AllowsInput && RightToLeft == other.RightToLeft &&
            Kind == other.Kind && ReferenceEquals(ItemTemplate, other.ItemTemplate);
        internal bool SameOffset(State other) =>
            X == other.X && Y == other.Y && RequestVersion == other.RequestVersion;

        internal void ScrollTo(Point position)
        {
            if (Owner is DrawingDataGridPresenter grid) grid.ScrollTo(position.X, position.Y);
            else ((DrawingScrollViewer)Owner).ScrollTo(position.X, position.Y);
        }
    }

    private sealed class Lease(int id, IDrawingElement viewport)
    {
        internal int Id => id;
        internal IDrawingElement Viewport => viewport;
        internal int Generation { get; private set; }
        internal int Accepted { get; private set; }
        private State _state;
        private int _received;
        private Point _pending;
        private IDisposable? _work;

        internal void Refresh(State next)
        {
            if (Generation == 0 || !_state.SameAuthority(next) || !_state.SameOffset(next))
            {
                Cancel();
                Generation = checked(Generation + 1);
                Accepted = _received = 0;
            }
            _state = next;
        }

        internal bool CanApply() => _state.AllowsInput && TryRead(Viewport, out var current) &&
            _state.SameAuthority(current) && _state.SameOffset(current);

        internal bool Submit(int sequence, double x, double y, bool flush)
        {
            if (!CanApply() || sequence < _received || sequence <= 0 || !double.IsFinite(x) || !double.IsFinite(y) ||
                x < 0 || y < 0 || x > _state.MaxX + .001 || y > _state.MaxY + .001) return false;
            if (sequence > _received)
            {
                _received = sequence;
                _pending = new Point(x, y);
            }
            if (Accepted >= sequence) return true;
            if (flush)
            {
                Apply();
                _state.Scene.UpdateLayout();
            }
            else if (_work is null)
            {
                _work = _state.Scene.ScheduleBeforeRender(Viewport, Apply, () => _work = null);
                if (_work is null) Apply();
            }
            return true;
        }

        private void Apply()
        {
            Cancel();
            if (Accepted >= _received || !CanApply()) return;
            var version = _state.RequestVersion;
            _state.ScrollTo(_pending);
            // Scroll callbacks can replace the source or issue a new request.
            if (!TryRead(Viewport, out var next) || !_state.SameAuthority(next) || next.RequestVersion != version + 1)
                return;
            Accepted = _received;
            _state = next;
        }

        internal void Cancel()
        {
            var work = _work;
            _work = null;
            work?.Dispose();
        }
    }
}

internal sealed partial class WasmDrawingSession
{
    internal DomAxisScrolls? AxisScrolls { get; init; }

    private void SubmitDomFrame()
    {
        try
        {
            WasmDrawingInterop.End(_session);
            AxisScrolls?.Commit();
        }
        catch
        {
            AxisScrolls?.Reset();
            throw;
        }
    }
}

internal static partial class DomInterop
{
    [JSImport("attachAxisScroll", WasmDrawingInterop.Module)]
    internal static partial void AttachAxisScroll(JSObject root,
        [JSMarshalAs<JSType.Function<JSType.Object, JSType.Boolean>>] Func<JSObject, bool> submit);
    [JSImport("beginAxisScroll", WasmDrawingInterop.Module)]
    internal static partial void BeginAxisScroll(JSObject session, int id, int generation, int accepted,
        double width, double height, double maxX, double maxY, double x, double y, bool ownsInput, bool rightToLeft, int semanticId, int kind);
}
