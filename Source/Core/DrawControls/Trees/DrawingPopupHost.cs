using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingPopupHost : IDisposable
{
    private readonly IDrawingPopupHost _root;
    private bool _disposed;
    public DrawingPopupHost(IDrawingPopupHost root) => _root = root ?? throw new ArgumentNullException(nameof(root));
    private Rect LayoutRect => _root.LayoutRect;
    private void InvalidateVisual() { if (!_root.IsDisposed) _root.InvalidateVisual(); }
    private PopupLayer? _popupLayer;
    private readonly Dictionary<IDrawingPopupPresentation, ViewportBackdrop> _backdrops = new();
    private readonly Dictionary<IDrawingPopupPresentation, IDrawingLogicalContainer> _logicalOwners = new();
    internal bool HasNativePopups => _nativePopups.Count != 0;
    internal bool HasOpenPopups
    {
        get
        {
            foreach (var popup in _nativePopups.Keys) if (popup.IsOpen) return true;
            if (_popupLayer is { } layer)
                for (var index = layer.Children.Count - 1; index >= 0; index--)
                    if (layer.Children[index] is IDrawingPopupPresentation { IsOpen: true }) return true;
            return false;
        }
    }
    internal bool IsTopmostOverlay(DrawingPopup popup)
    {
        if (_popupLayer is not { } layer || !ReferenceEquals(popup.VisualParent, layer) ||
            _nativePopups.Keys.Any(native => native.IsOpen)) return false;
        var order = layer.Children.GetPaintOrder();
        for (var index = order.Length - 1; index >= 0; index--)
            if (order[index] is IDrawingPopupPresentation { IsOpen: true, IsVisible: true, IsDisposed: false } open)
                return ReferenceEquals(popup, open);
        return false;
    }

    internal IDrawingViewportPopupPresentation? SemanticModal
    {
        get
        {
            if (_popupLayer is { } layer)
                for (var index = layer.Children.Count - 1; index >= 0; index--)
                    if (layer.Children[index] is IDrawingViewportPopupPresentation { IsOpen: true, IsModal: true, IsVisible: true, IsDisposed: false } modal)
                        return modal;
            return null;
        }
    }
    internal bool AllowsSemanticElement(IDrawingElement element)
    {
        if (SemanticModal is not { } modal) return true;
        if (DrawingInputOwnership.IsWithinPopup(element, modal)) return true;
        for (var ancestor = modal.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            if (ReferenceEquals(element, ancestor)) return true;
        return false;
    }
    internal bool AllowsTextInput(IDrawingElement? element)
    {
        if (_popupLayer is { } layer)
            for (var index = layer.Children.Count - 1; index >= 0; index--)
                if (layer.Children[index] is IDrawingViewportPopupPresentation { IsOpen: true, IsModal: true } modal)
                    return DrawingInputOwnership.IsWithinPopup(element, modal);
        return true;
    }
    private bool _refreshingPopups;
    public void MountPopup(IDrawingPopupPresentation popup)
    {
        if (_disposed || _root.IsDisposed) throw new ObjectDisposedException(nameof(DrawingPopupHost));
        if (popup is null) throw new ArgumentNullException(nameof(popup));
        // The subtree is attached and placed synchronously, but intermediate
        // invalidations must not hit-test and lay out a half-mounted popup for
        // every template part. Nested popup/menu updates share the same batch.
        using var update = DrawingUpdates.Begin(_root);
        try
        {
            using (RenderPerformanceDiagnostics.Begin("Popup.Attach", popup.GetType().Name))
            using (DrawingStyles.BeginUpdate())
            {
                // Standalone anchored and viewport popups borrow the trigger's
                // resource/theme context while open. Preserve caller-owned ancestry.
                if (popup.LogicalParent is null &&
                    (popup.PlacementTarget as IDrawingLogicalContainer ?? _root as IDrawingLogicalContainer) is { } owner)
                {
                    _logicalOwners.Add(popup, owner);
                    owner.LogicalOnlyChildren.Add(popup);
                }
                if (ResolvePresentationMode(popup) == DrawingPopupPresentationMode.Native)
                {
                    if (popup is IDrawingViewportPopupPresentation)
                        throw new NotSupportedException("Viewport overlays cannot use native popup placement.");
                    MountNativePopup(popup);
                    return;
                }
                if (_popupLayer is null)
                {
                    _popupLayer = new PopupLayer { ZIndex = int.MaxValue };
                    _root.Children.Add(_popupLayer);
                }
                if (popup is IDrawingViewportPopupPresentation { IsModal: true } viewport)
                {
                    var backdrop = new ViewportBackdrop(viewport);
                    _backdrops.Add(popup, backdrop); _popupLayer.Children.Add(backdrop);
                }
                var index = popup is IDrawingPopupStackOrder { NewestFirst: true } && popup is IDrawingViewportPopupPresentation { StackGroup: { } group }
                    ? _popupLayer.Children.ToList().FindIndex(child => child is IDrawingViewportPopupPresentation stacked && stacked.StackGroup == group) : -1;
                // Topmost popups stay above the rest: ordinary popups open beneath the first topmost one.
                if (index < 0 && popup is not DrawingPopup { Topmost: true })
                    index = _popupLayer.Children.ToList().FindIndex(child => child is DrawingPopup { Topmost: true });
                if (index >= 0) _popupLayer.Children.Insert(index, popup); else _popupLayer.Children.Add(popup);
            }
            DrawingStyleUpdateBatch.FlushPending();
            using (RenderPerformanceDiagnostics.Begin("Popup.Layout", popup.GetType().Name)) Refresh();
        }
        catch (Exception error)
        {
            var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => throw error);
            cleanup.Run(() => UnmountPopup(popup)); cleanup.ThrowIfAny(); throw;
        }
        InvalidateVisual();
    }
    public void UnmountPopup(IDrawingPopupPresentation popup)
    {
        // Disposal can unmount popups after the scene has begun teardown.
        using var update = _root.IsDisposed ? null : DrawingUpdates.Begin(_root);
        var cleanup = new DrawingNotificationBatch();
        // Detach popup, backdrop and empty layer as one style membership change.
        // Flush before publishing scene invalidation; disposed roots need no batch.
        var styles = _root.IsDisposed ? null : DrawingStyles.BeginUpdate();
        try
        {
            if (_nativePopups.TryGetValue(popup, out var native))
            { _nativePopups.Remove(popup); cleanup.Run(native.Dispose); }
            cleanup.Run(() => _popupLayer?.Children.Remove(popup));
            if (popup is DrawingOverlayPopup overlay) cleanup.Run(() => overlay.SetViewportClip(null));
            if (_logicalOwners.TryGetValue(popup, out var owner))
            { _logicalOwners.Remove(popup); cleanup.Run(() => owner.LogicalOnlyChildren.Remove(popup)); }
            if (_backdrops.TryGetValue(popup, out var backdrop))
            { _backdrops.Remove(popup); cleanup.Run(() => _popupLayer?.Children.Remove(backdrop)); cleanup.Run(backdrop.Dispose); }
            if (_popupLayer is { Children.Count: 0 } layer)
            { _popupLayer = null; cleanup.Run(() => _root.Children.Remove(layer)); cleanup.Run(layer.Dispose); }
        }
        finally { cleanup.Dispose(styles); }
        cleanup.Run(InvalidateVisual); cleanup.ThrowIfAny();
    }
    private void RefreshBorrowedContext(IDrawingPopupPresentation popup, IDrawingElement target)
    {
        if (!_logicalOwners.TryGetValue(popup, out var previous)) return;
        // A caller may replace our temporary parent with its own while open.
        if (!ReferenceEquals(popup.LogicalParent, previous)) { _logicalOwners.Remove(popup); return; }
        var next = target as IDrawingLogicalContainer ?? _root as IDrawingLogicalContainer;
        if (next is null || ReferenceEquals(next, previous)) return;
        using var update = DrawingUpdates.Begin(_root); using var styles = DrawingStyles.BeginUpdate();
        _logicalOwners.Remove(popup); previous.LogicalOnlyChildren.Remove(popup);
        if (popup.IsDisposed || !IsPresented(popup) || popup.LogicalParent is not null) return;
        _logicalOwners.Add(popup, next); next.LogicalOnlyChildren.Add(popup);
    }
    public void Refresh()
    {
        if (_disposed || _root.IsDisposed || _refreshingPopups) return;
        foreach (var native in _nativePopups.Values.ToArray()) native.Refresh();
        if (_popupLayer is not { } layer) return;
        _refreshingPopups = true;
        try
        {
            var hostBounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
            layer.Arrange(hostBounds);
            var stackOffsets = new Dictionary<string, double>();
            // Only opt-in stacks require a group snapshot; ordinary popups retain their placement path.
            if (layer.Children.Any(child => child is IDrawingPopupStackParticipant))
            {
                var groups = new Dictionary<string, List<IDrawingViewportPopupPresentation>>(StringComparer.Ordinal);
                foreach (var candidate in layer.Children.ToArray().OfType<IDrawingViewportPopupPresentation>())
                {
                    candidate.ValidatePlacement();
                    if (!ReferenceEquals(candidate.VisualParent, layer) || !IsPresented(candidate) || candidate.StackGroup is not { } key) continue;
                    if (!groups.TryGetValue(key, out var items)) groups.Add(key, items = new());
                    items.Add(candidate);
                }
                foreach (var items in groups.Values)
                    for (var index = 0; index < items.Count; index++)
                        if (items[index] is IDrawingPopupStackParticipant participant)
                            participant.PrepareStack(new Size(LayoutRect.Width, LayoutRect.Height), items, index);
            }
            foreach (var child in layer.Children.GetPaintOrder())
            {
                if (_disposed || _root.IsDisposed || !ReferenceEquals(_popupLayer, layer)) break;
                if (child is not IDrawingPopupPresentation popup || !ReferenceEquals(popup.VisualParent, layer)) continue;
                popup.ValidatePlacement();
                if (!ReferenceEquals(popup.VisualParent, layer) || !IsPresented(popup) || popup.PlacementTarget is not { } target) continue;
                RefreshBorrowedContext(popup, target);
                if (!ReferenceEquals(popup.VisualParent, layer) || !IsPresented(popup)) continue;
                if (popup is IDrawingViewportPopupPresentation viewport)
                {
                    if (viewport.IsModal && !_backdrops.ContainsKey(popup))
                    {
                        var newMask = new ViewportBackdrop(viewport); _backdrops.Add(popup, newMask);
                        layer.Children.Insert(layer.Children.IndexOf(popup), newMask);
                    }
                    if (_backdrops.TryGetValue(popup, out var mask))
                    {
                        if (!viewport.IsModal) { _backdrops.Remove(popup); layer.Children.Remove(mask); mask.Dispose(); }
                        else mask.Arrange(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height));
                    }
                    var group = viewport.StackGroup;
                    var offset = group is not null && stackOffsets.TryGetValue(group, out var saved) ? saved : 0;
                    var isInputPane = popup is DrawingPopup { IsDrawingInputPane: true };
                    var region = PopupLayoutRegion(hostBounds, target, isInputPane, inheritModalPane: viewport.IsModal);
                    if (!isInputPane && _root is DrawingScene scene)
                    {
                        if (viewport.IsModal) region = scene.ConstrainPopupViewport(region);
                        else if (scene.HasWindowLayoutFeatures) region = scene.AvoidPopupInputPanes(region);
                    }
                    var bounds = viewport.PlaceInViewport(new Size(region.Width, region.Height), offset);
                    if (popup is DrawingOverlayPopup dialog && dialog.UsesMovePlacement)
                        bounds = dialog.PlaceWithOffset(bounds, region);
                    else if (region != hostBounds) bounds = FitPopupToRegion(bounds, region);
                    // PlacementChanged publishes this same edge to input-pane avoidance.
                    // Two separately rasterized fractional edges can expose the window underneath.
                    if (isInputPane && _root is DrawingScene paneScene && !bounds.IsEmpty)
                    {
                        var paneScale = paneScene.LayoutScale.Y;
                        var edgePx = bounds.Top * paneScale;
                        // Never shrink the viewport. Even recomputing an already aligned
                        // height can introduce a tiny scroll range through subtraction.
                        if (Math.Abs(edgePx - Math.Round(edgePx)) > 1e-6)
                        {
                            var paneTop = Math.Max(region.Top, Math.Floor(edgePx) / paneScale);
                            bounds = new Rect(bounds.X, paneTop, bounds.Width, bounds.Bottom - paneTop);
                        }
                    }
                    if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                    var previousBounds = popup.LayoutRect;
                    DrawingFlowLayout.ArrangePhysical(popup, bounds);
                    if (popup is DrawingOverlayPopup overlay)
                        overlay.SetViewportClip(viewport.IsModal && region != hostBounds ? region : null);
                    if (popup is IDrawingPopupPlacementObserver observer) observer.OnPopupPlaced(previousBounds, popup.LayoutRect);
                    if (group is not null) stackOffsets[group] = offset + bounds.Height + viewport.StackGap;
                    continue;
                }
                if (popup is DrawingPopup docked && (DrawingPopup.GetDockToViewportBottom(docked) ||
                    target is DrawingElement trigger && (DrawingPopup.GetDockToViewportBottom(trigger) ||
                        DrawingTree.ResolveSource(trigger, DrawingSourceReference.TemplatedParent) is DrawingElement owner &&
                        DrawingPopup.GetDockToViewportBottom(owner))))
                {
                    ArrangeBottomPopup(docked, layer, target, hostBounds);
                    continue;
                }
                var matrix = DrawingTransform.Identity;
                for (var element = target; element is not null && !ReferenceEquals(element, _root); element = element.VisualParent)
                    matrix = DrawingTransform.Translation(element.LayoutRect.X, element.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(element)).Concat(matrix);
                // InheritsTransform: placement below works in root units at the popup's scaled visual size; measure and
                // arrange convert through the target's scale, which the popup then draws with (see ArrangeScaled).
                var scale = popup is DrawingPopup { InheritsTransform: true } ? InheritedScale(matrix) : new Size(1, 1);
                var anchorBounds = (popup as IDrawingPopupAnchorBounds)?.PlacementAnchorBounds;
                if (anchorBounds is { } empty && (empty.Width <= 0 || empty.Height <= 0))
                { popup.Close(false); continue; }
                var targetBounds = (popup as DrawingPopup)?.PlacementRect ?? anchorBounds ?? new Rect(0, 0, target.LayoutRect.Width, target.LayoutRect.Height);
                var p1 = matrix.TransformPoint(new Point(targetBounds.Left, targetBounds.Top)); var p2 = matrix.TransformPoint(new Point(targetBounds.Right, targetBounds.Top));
                var p3 = matrix.TransformPoint(new Point(targetBounds.Left, targetBounds.Bottom)); var p4 = matrix.TransformPoint(new Point(targetBounds.Right, targetBounds.Bottom));
                var left = Math.Min(Math.Min(p1.X, p2.X), Math.Min(p3.X, p4.X));
                var right = Math.Max(Math.Max(p1.X, p2.X), Math.Max(p3.X, p4.X));
                var bottom = Math.Max(Math.Max(p1.Y, p2.Y), Math.Max(p3.Y, p4.Y));
                var top = Math.Min(Math.Min(p1.Y, p2.Y), Math.Min(p3.Y, p4.Y));
                var available = hostBounds;
                if (_root is DrawingScene rootScene)
                {
                    var preferred = new Point((left + right) / 2, (top + bottom) / 2);
                    var region = rootScene.SelectWindowLayoutRegion(hostBounds, preferred);
                    available = rootScene.AvoidPopupInputPanes(region, preferred);
                }
                left -= available.X; right -= available.X;
                top = Math.Max(0, Math.Min(available.Height, top - available.Y));
                bottom = Math.Max(0, Math.Min(available.Height, bottom - available.Y));
                var x = Math.Max(0, Math.Min(available.Width, left));
                var budgetHeight = Math.Min(available.Height, popup.MaxPopupHeight * scale.Height);
                var width = popup.MatchTargetWidth ? Math.Min(available.Width, Math.Max(popup.MinWidth * scale.Width, right - left)) : available.Width;
                // MaxWidth must constrain the content's first measure, not only clamp
                // the resulting box after an unbounded single-line measurement.
                if (!popup.MatchTargetWidth && DrawingElement.IsExplicitLayoutLength(popup.MaxWidth)) width = Math.Min(width, popup.MaxWidth * scale.Width);
                var measured = popup.MeasureForPlacement(width / scale.Width, budgetHeight / scale.Height);
                var desired = new Size(measured.Width * scale.Width, measured.Height * scale.Height);
                if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                if (!popup.MatchTargetWidth) width = Math.Min(width, desired.Width);
                var height = Math.Min(budgetHeight, desired.Height);
                if (popup is DrawingPopup { UsesPositioner: true } positioned)
                {
                    // Anchor/gravity positioning with flip, slide and resize constraints (standard popup positioner).
                    var (anchorEdge, gravity) = DrawingPopupPositioner.Defaults(positioned.Placement, positioned.PlacementGravity);
                    if (positioned.PlacementAnchorEdge is { } edge) anchorEdge = edge;
                    var constraints = positioned.PlacementConstraintAdjustment;
                    var offset = new Point(positioned.HorizontalOffset, positioned.VerticalOffset);
                    var anchorRect = new Rect(left, top, right - left, bottom - top);
                    if (positioned.CustomPopupPlacementCallback is { } callback)
                    {
                        var parameters = new CustomPopupPlacement(new Size(width, height), target)
                        { AnchorRectangle = targetBounds, Anchor = anchorEdge, Gravity = gravity, ConstraintAdjustment = constraints, Offset = offset };
                        callback(parameters);
                        if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                        anchorEdge = parameters.Anchor; gravity = parameters.Gravity; constraints = parameters.ConstraintAdjustment; offset = parameters.Offset;
                        if (parameters.AnchorRectangle != targetBounds)
                        {
                            var r = parameters.AnchorRectangle;
                            var c1 = matrix.TransformPoint(new Point(r.Left, r.Top)); var c2 = matrix.TransformPoint(new Point(r.Right, r.Top));
                            var c3 = matrix.TransformPoint(new Point(r.Left, r.Bottom)); var c4 = matrix.TransformPoint(new Point(r.Right, r.Bottom));
                            var minX = Math.Min(Math.Min(c1.X, c2.X), Math.Min(c3.X, c4.X)); var minY = Math.Min(Math.Min(c1.Y, c2.Y), Math.Min(c3.Y, c4.Y));
                            anchorRect = new Rect(minX - available.X, minY - available.Y, Math.Max(Math.Max(c1.X, c2.X), Math.Max(c3.X, c4.X)) - minX, Math.Max(Math.Max(c1.Y, c2.Y), Math.Max(c3.Y, c4.Y)) - minY);
                        }
                    }
                    var placed = DrawingPopupPositioner.Place(anchorRect, new Size(available.Width, available.Height), new Size(width, height),
                        anchorEdge, gravity, constraints, offset, DrawingFlowLayout.IsRightToLeft(target));
                    if (available != hostBounds) placed = FitPopupToRegion(placed, available);
                    popup.Measure(placed.Width / scale.Width, placed.Height / scale.Height);
                    if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                    var before = popup.LayoutRect;
                    ArrangeScaled(popup, placed, scale);
                    if (popup is IDrawingPopupPlacementObserver positionedObserver) positionedObserver.OnPopupPlaced(before, popup.LayoutRect);
                    continue;
                }
                if (popup is IDrawingAnchoredPopupPlacement customPlacement)
                {
                    var bounds = customPlacement.PlaceAtAnchor(new Rect(left, top, right - left, bottom - top),
                        new Size(available.Width, available.Height), new Size(width, height), DrawingFlowLayout.IsRightToLeft(target));
                    if (available != hostBounds) bounds = FitPopupToRegion(bounds, available);
                    popup.Measure(bounds.Width / scale.Width, bounds.Height / scale.Height);
                    if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                    var previous = popup.LayoutRect;
                    ArrangeScaled(popup, bounds, scale);
                    if (popup is IDrawingPopupPlacementObserver placed) placed.OnPopupPlaced(previous, popup.LayoutRect);
                    continue;
                }
                var y = bottom;
                var rtl = DrawingFlowLayout.IsRightToLeft(target);
                if (rtl) x = right - width;
                var placement = rtl ? popup.Placement switch { PopupPlacement.Left => PopupPlacement.Right, PopupPlacement.Right => PopupPlacement.Left, _ => popup.Placement } : popup.Placement;
                switch (placement)
                {
                    case PopupPlacement.Top:
                        y = top - height; if (y < 0 && available.Height - bottom >= top) y = bottom; break;
                    case PopupPlacement.Bottom:
                        if (bottom + height > available.Height && top > available.Height - bottom) y = top - height; break;
                    case PopupPlacement.Left:
                        x = left - width; y = top;
                        if (x < 0 && available.Width - right >= left) x = right; break;
                    case PopupPlacement.Right:
                        x = right; y = top;
                        if (x + width > available.Width && left > available.Width - right) x = left - width; break;
                    case PopupPlacement.Relative: x = rtl ? right - width : left; y = top; break;
                    case PopupPlacement.Center: x = (left + right - width) / 2; y = (top + bottom - height) / 2; break;
                }
                if (anchorBounds is not null && placement is PopupPlacement.Top or PopupPlacement.Bottom)
                    x = (left + right - width) / 2;
                if (popup.PlacementAnchor is { } targetPoint)
                { var anchor = matrix.TransformPoint(targetPoint); x = anchor.X - available.X; y = anchor.Y - available.Y; }
                x = Math.Max(0, Math.Min(x + (rtl ? -popup.HorizontalOffset : popup.HorizontalOffset), available.Width - width));
                y = Math.Max(0, Math.Min(y + popup.VerticalOffset, available.Height - height));
                // Re-measure after clamping; wrapping and the viewport use the actual popup width.
                popup.Measure(width / scale.Width, height / scale.Height);
                if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) continue;
                var previousPlacement = popup.LayoutRect;
                ArrangeScaled(popup, new Rect(available.X + x, available.Y + y, width, Math.Max(0, height)), scale);
                if (popup is IDrawingPopupPlacementObserver placementObserver) placementObserver.OnPopupPlaced(previousPlacement, popup.LayoutRect);
            }
        }
        finally { _refreshingPopups = false; }
    }
    private Rect PopupLayoutRegion(Rect viewport, IDrawingElement target, bool isInputPane = false, bool inheritModalPane = false)
    {
        if (_root is not DrawingScene { HasWindowLayoutFeatures: true } scene) return viewport;
        // The parent overlay's template may be sliding across the seam.
        // Resolve descendants from the same stationary opener.
        if (inheritModalPane) target = ModalPlacementAnchor(target);
        Point? preferred = DrawingVisualGeometry.GetBounds(scene, target) is { IsEmpty: false } bounds
            ? DrawingScene.Center(bounds) : null;
        if (inheritModalPane && preferred is null)
        {
            // Reflow can scroll an opener out of view while its modal is active.
            // Its nearest visible viewport still identifies the intended pane.
            for (var parent = target.VisualParent; parent is not null && !ReferenceEquals(parent, scene); parent = parent.VisualParent)
                if (DrawingVisualGeometry.GetBounds(scene, parent) is { IsEmpty: false } visible)
                {
                    preferred = DrawingScene.Center(visible);
                    break;
                }
        }
        if (isInputPane && scene.CurrentWindowEnvironment.IsHorizontallyHalfOpened)
            preferred = new Point(viewport.Left + viewport.Width / 2, viewport.Bottom);
        return scene.SelectWindowLayoutRegion(viewport, preferred);
    }

    private static IDrawingElement ModalPlacementAnchor(IDrawingElement target)
    {
        for (var depth = 0; depth < 64; depth++)
        {
            IDrawingElement? node = target;
            while (node is not null && node is not IDrawingViewportPopupPresentation { IsModal: true, IsOpen: true })
                node = node.VisualParent;
            if (node is not IDrawingViewportPopupPresentation { PlacementTarget: { } parent } || ReferenceEquals(parent, target))
                break;
            target = parent;
        }
        return target;
    }

    internal static Rect FitPopupToRegion(Rect local, Rect region)
    {
        var width = Math.Min(local.Width, region.Width);
        var height = Math.Min(local.Height, region.Height);
        var x = region.X + Math.Max(0, Math.Min(local.X, region.Width - width));
        var y = region.Y + Math.Max(0, Math.Min(local.Y, region.Height - height));
        return new Rect(x, y, width, height);
    }

    private void ArrangeBottomPopup(DrawingPopup popup, PopupLayer layer, IDrawingElement target, Rect hostBounds)
    {
        var viewport = hostBounds;
        if (_root is DrawingScene scene)
        {
            var environment = scene.CurrentWindowEnvironment;
            var origin = scene.NativeContentOrigin ?? Point.Zero;
            if (environment.GetVisibleContentBounds() is { IsEmpty: false } visible)
            {
                var withinHost = WindowEnvironmentSnapshot.Intersect(viewport, visible.Offset(-origin.X, -origin.Y));
                if (!withinHost.IsEmpty) viewport = withinHost;
            }

            viewport = scene.AvoidPopupInputPanes(PopupLayoutRegion(viewport, target));
        }
        var width = DrawingElement.IsExplicitLayoutLength(popup.MaxWidth) ? Math.Min(viewport.Width, popup.MaxWidth) : viewport.Width;
        var budget = Math.Min(viewport.Height, popup.MaxPopupHeight);
        var measured = popup.MeasureForPlacement(width, budget);
        if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) return;
        var height = Math.Min(budget, measured.Height);
        popup.Measure(width, height);
        if (popup.IsDisposed || !IsPresented(popup) || !ReferenceEquals(popup.VisualParent, layer)) return;
        var before = popup.LayoutRect;
        ArrangeScaled(popup, new Rect(viewport.X + (viewport.Width - width) / 2, viewport.Bottom - height, width, height), new Size(1, 1));
        ((IDrawingPopupPlacementObserver)popup).OnPopupPlaced(before, popup.LayoutRect);
    }

    // Axis scale of the target-to-root transform (InheritsTransform); rotation and skew are dropped. Degenerate
    // scales fall back to 1 so a collapsed target cannot produce an infinite measure.
    private static Size InheritedScale(DrawingTransform matrix)
    {
        static double Axis(double a, double b) { var s = Math.Sqrt(a * a + b * b); return s > 1e-6 && !double.IsInfinity(s) ? s : 1; }
        return new Size(Axis(matrix.M11, matrix.M12), Axis(matrix.M21, matrix.M22));
    }
    // Arranges the popup at the visual rect divided by the inherited scale and draws it with that scale, anchored at
    // its physical top-left (its logical top-right under a right-to-left layer), so the drawn popup covers `visual`.
    private static void ArrangeScaled(IDrawingElement popup, Rect visual, Size scale)
    {
        var layout = new Rect(visual.X, visual.Y, visual.Width / scale.Width, visual.Height / scale.Height);
        if (popup is DrawingElement element)
        {
            var transform = DrawingTransform.Identity;
            if (scale.Width != 1 || scale.Height != 1)
            {
                var originX = DrawingFlowLayout.IsRightToLeft(popup.VisualParent) ? layout.Width : 0;
                transform = DrawingTransform.Translation(originX, 0).Concat(DrawingTransform.Scaling(scale.Width, scale.Height)).Concat(DrawingTransform.Translation(-originX, 0));
            }
            element.SetHostTransform(transform);
        }
        DrawingFlowLayout.ArrangePhysical(popup, layout);
    }
    /// <summary>Margin around a flyout and its target before the standard pointer-away dismissal closes it.</summary>
    internal const double PointerAwayMargin = 40;
    /// <summary>Standard FlyoutShowMode.TransientWithDismissOnPointerMoveAway: a hovering pointer that leaves the flyout and its
    /// target by more than <see cref="PointerAwayMargin"/> closes it. Native surfaces use the region they may occupy.</summary>
    internal void DismissPointerAway(Point point)
    {
        List<IDrawingPopupPresentation>? away = null;
        foreach (var pair in _nativePopups) Check(pair.Key, pair.Value.ApproximateBounds);
        if (_popupLayer is { } layer)
            foreach (var popup in layer.Children.OfType<IDrawingPopupPresentation>()) Check(popup, DrawingVisualGeometry.GetBounds(_root, popup));
        if (away is null) return;
        foreach (var popup in away) if (popup.IsOpen) popup.DismissFromPointer();
        void Check(IDrawingPopupPresentation popup, Rect? bounds)
        {
            if (!popup.IsOpen || popup is not IDrawingFlyoutShowMode { ShowMode: FlyoutShowMode.TransientWithDismissOnPointerMoveAway } || bounds is not { } area) return;
            if (popup.PlacementTarget is { } target && DrawingVisualGeometry.GetBounds(_root, target) is { } anchor)
            {
                var left = Math.Min(area.X, anchor.X); var top = Math.Min(area.Y, anchor.Y);
                area = new Rect(left, top, Math.Max(area.Right, anchor.Right) - left, Math.Max(area.Bottom, anchor.Bottom) - top);
            }
            if (point.X < area.X - PointerAwayMargin || point.Y < area.Y - PointerAwayMargin ||
                point.X > area.Right + PointerAwayMargin || point.Y > area.Bottom + PointerAwayMargin) (away ??= new()).Add(popup);
        }
    }
    public bool DismissPointer(PointerEventArgs e, IDrawingElement? hit)
    {
        foreach (var popup in _nativePopups.Keys.Reverse().ToArray())
        {
            if (!popup.IsOpen) continue;
            if (popup.ContainsInputTarget(hit)) return false;
            // A retained-focus picker continues receiving input in its trigger/editor.
            if (popup is IDrawingPopupInputPolicy { TakesFocusOnOpen: false } &&
                popup.PlacementTarget is { } target && DrawingInputOwnership.BelongsTo(hit,target)) return false;
            if (popup is DrawingPopup { OverlayInputPassThroughElement: { } nativePass } && DrawingInputOwnership.BelongsTo(hit, nativePass)) return false;
            if (popup.IsLightDismissEnabled) { popup.DismissFromPointer(); return !PassesDismiss(popup); }
        }
        if (_popupLayer is not { } layer || e.X is null || e.Y is null) return false;
        foreach (var popup in layer.Children.OfType<IDrawingPopupPresentation>().Reverse())
        {
            if (!popup.IsOpen) continue;
            if (popup.ContainsInputTarget(hit)) return false;
            if (popup is DrawingPopup { OverlayInputPassThroughElement: { } pass } && DrawingInputOwnership.BelongsTo(hit, pass)) return false;
            if (popup is IDrawingViewportPopupPresentation { IsModal: false }) continue;
            if (popup.IsLightDismissEnabled) { popup.DismissFromPointer(); return !PassesDismiss(popup); }
            return popup is IDrawingViewportPopupPresentation { IsModal: true };
        }
        return false;
    }
    // A pass-through dismissal closes the popup and still lets the press reach the element under it.
    private static bool PassesDismiss(IDrawingPopupPresentation popup) => popup is DrawingPopup { OverlayDismissEventPassThrough: true };
    public bool DismissKey(KeyEventArgs e)
    {
        if (e.Handled || e.IsComposing) return false;
        if (e.Key == Key.Escape)
        {
            if (e.Modifiers != ModifierKeys.None) return false;
            if (e.IsRepeat && (_nativePopups.Keys.Any(popup => popup.IsOpen) ||
                _popupLayer?.Children.OfType<IDrawingPopupPresentation>().Any(popup => popup.IsOpen) == true))
            { e.Handled = true; return true; }
        }
        foreach (var popup in _nativePopups.Keys.Reverse().ToArray())
        {
            if (!popup.IsOpen) continue;
            if (popup.DismissFromKey(e)) { e.Handled = true; return true; }
            break;
        }
        if (_popupLayer is not { } layer) return false;
        foreach (var popup in layer.Children.OfType<IDrawingPopupPresentation>().Reverse().ToArray())
        {
            if (!popup.IsOpen) continue;
            var handled = popup.DismissFromKey(e);
            if (handled) { e.Handled = true; return true; }
            if (e.Key == Key.Tab && !popup.IsOpen) continue;
            if (popup is not IDrawingViewportPopupPresentation { IsModal: false }) break;
        }
        return false;
    }
    public void CloseAll(bool preserveNative = false, IDrawingElement? focusWithin = null)
    {
        var cleanup = new DrawingNotificationBatch();
        if (!preserveNative)
            foreach (var popup in _nativePopups.Keys.ToArray()) cleanup.Run(() => CloseNow(popup));
        if (_popupLayer is { } layer)
            foreach (var popup in layer.Children.ToArray().OfType<IDrawingPopupPresentation>())
            {
                // Focus handed to an owned native child is still inside its modal
                // session. Closing the parent here also destroys that child.
                if (preserveNative && _nativePopups.Keys.Any(child => child.IsOpen &&
                    DrawingInputOwnership.IsWithinPopup(child.PlacementTarget, popup))) continue;
                if (preserveNative && focusWithin is not null && DrawingInputOwnership.IsWithinPopup(focusWithin, popup)) continue;
                cleanup.Run(() => CloseNow(popup));
            }
        cleanup.ThrowIfAny();
    }
    /// <summary>
    /// Scene focus loss (the window was deactivated) is a light-dismiss trigger, like a press outside:
    /// it closes menus, drop-downs and flyouts and the soft keyboard (an input pane follows focus), and
    /// completes closes already in progress. Popups that opted out of light dismiss — dialogs, message
    /// boxes, notifications, messages, loading overlays — stay open, as an application window's dialogs
    /// do when the user switches to another application. Native popups and popups holding the native
    /// focus are kept, as before. Locked rule (AGENTS.md, 2026-11-24): change only with the user's approval.
    /// </summary>
    internal void DismissForFocusLoss(IDrawingElement? focusWithin)
    {
        if (_popupLayer is not { } layer) return;
        var cleanup = new DrawingNotificationBatch();
        foreach (var popup in layer.Children.ToArray().OfType<IDrawingPopupPresentation>())
        {
            if (!popup.IsLightDismissEnabled && popup is not DrawingPopup { IsDrawingInputPane: true } &&
                popup is not IDrawingPopupCloseTransition { IsClosing: true }) continue;
            // Focus handed to an owned native child is still inside its modal
            // session. Closing the parent here also destroys that child.
            if (_nativePopups.Keys.Any(child => child.IsOpen &&
                DrawingInputOwnership.IsWithinPopup(child.PlacementTarget, popup))) continue;
            if (focusWithin is not null && DrawingInputOwnership.IsWithinPopup(focusWithin, popup)) continue;
            cleanup.Run(() => CloseNow(popup));
        }
        cleanup.ThrowIfAny();
    }
    private static bool IsPresented(IDrawingPopupPresentation popup)
        => popup.IsOpen || popup is IDrawingPopupCloseTransition { IsClosing: true };
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        var cleanup = new DrawingNotificationBatch(); cleanup.Run(() => CloseAll());
        if (_popupLayer is { } layer)
        {
            _popupLayer = null;
            cleanup.Run(() => layer.Children.Clear());
            cleanup.Run(() => _root.Children.Remove(layer)); cleanup.Run(layer.Dispose);
        }
        cleanup.ThrowIfAny();
    }
    private sealed class PopupLayer() : DrawingPanel(DrawingChildRelationship.Visual)
    {
        protected override bool DrawOwnBackground => false;
        // The host sets this layer's viewport independently of its children.
        // Text metric backfill still dirties/updates the subtree and placement,
        // but need not invalidate the scene root's measure/arrange state.
        protected override bool ContainsChildMeasureInvalidation => true;
        protected override bool ContainsChildArrangeInvalidation => true;
    }
    internal ViewportBackdrop? FindBackdrop(IDrawingViewportPopupPresentation popup) =>
        _backdrops.TryGetValue(popup, out var backdrop) ? backdrop : null;

    internal sealed class ViewportBackdrop(IDrawingViewportPopupPresentation popup) : DrawingElement
    {
        internal static readonly BindableProperty<ViewportBackdrop, double> MaskOpacityProperty =
            BindableProperty<ViewportBackdrop, double>.Create(nameof(MaskOpacity), 1d,
                options: BindablePropertyOptions.AffectsRender);
        internal double MaskOpacity => popup is DrawingPopup { ExitCompleted: true } ? 0 : GetValue(MaskOpacityProperty);

        protected override bool DrawOwnBackground => false;
        protected override void OnDraw(IDrawingContext context)
        {
            var opacity = MaskOpacity;
            if (opacity <= 0 || popup.MaskBrush is not { } brush) return;
            var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
            if (opacity < 1 && brush is SolidColorBrush { HasComposition: false } solid)
            {
                var color = solid.Color;
                context.FillRectangle(bounds, Color.FromArgb((byte)Math.Round(color.A * opacity), color.R, color.G, color.B));
                return;
            }
            using var layer = opacity < 1 && context is IOpacityLayerDrawingContext opacityContext
                ? opacityContext.PushOpacity(opacity) : null;
            DrawingBrushPainter.FillRectangle(context, bounds, brush);
        }
    }
}
