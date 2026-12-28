using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.GallerySample;

public partial class GalleryShell
{
    private const double HeaderHeight = 64;
    private const double NavigationBreakpoint = 600;
    private readonly record struct PaneEnvironment(WindowEnvironmentSnapshot Snapshot, Point Origin);
    private static readonly BindableProperty<GalleryShell, PaneEnvironment> LayoutEnvironmentProperty =
        BindableProperty<GalleryShell, PaneEnvironment>.Create("LayoutEnvironment", default,
            options: BindablePropertyOptions.AffectsMeasure);

    private DrawingScene? _scene;
    private IWindowEnvironment? _windowEnvironment;
    private Rect? _singleRegion;
    private DrawingElement? _navigationFocusTarget;
    private IDisposable? _navigationFocusWork;

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    {
        ObserveScene(null);
        base.OnVisualRootChanged(args);
        ObserveScene(VisualRoot as DrawingScene);
    }

    private void ObserveScene(DrawingScene? scene)
    {
        _navigationFocusWork?.Dispose();
        _navigationFocusTarget = null;
        if (_scene is not null)
        {
            _scene.WindowChanged -= WindowChanged;
            _scene.NativeContentOriginChanged -= OriginChanged;
        }
        _scene = scene;
        if (scene is not null)
        {
            scene.WindowChanged += WindowChanged;
            scene.NativeContentOriginChanged += OriginChanged;
        }
        WindowChanged(this, EventArgs.Empty);
    }

    private void WindowChanged(object? sender, EventArgs args)
    {
        var environment = _scene?.Window?.GetWindowEnvironment();
        if (ReferenceEquals(environment, _windowEnvironment)) return;
        if (_windowEnvironment is not null) _windowEnvironment.Changed -= EnvironmentChanged;
        _windowEnvironment = environment;
        if (environment is not null) environment.Changed += EnvironmentChanged;
        _singleRegion = null;
        PublishEnvironment();
    }

    private void OriginChanged(object? sender, EventArgs args) => PublishEnvironment();

    private void EnvironmentChanged(object? sender, WindowEnvironmentChangedEventArgs args)
    {
        if (ReferenceEquals(sender, _windowEnvironment)) PublishEnvironment();
    }

    private void PublishEnvironment()
    {
        if (IsDisposed) return;
        var snapshot = _windowEnvironment?.Current ?? WindowEnvironmentSnapshot.Unknown;
        if (snapshot.LayoutFeatures is not { Count: > 0 } features)
        {
            ClearValue(LayoutEnvironmentProperty);
            return;
        }
        var origin = _scene?.NativeContentOrigin ?? Point.Zero;
        var before = GetValue(LayoutEnvironmentProperty);
        if (before.Origin.Equals(origin) && before.Snapshot.ContentBounds == snapshot.ContentBounds &&
            before.Snapshot.LayoutFeatures is { } previous && previous.SequenceEqual(features)) return;
        SetValue(LayoutEnvironmentProperty, new PaneEnvironment(snapshot, origin));
    }

    protected override Size MeasureOverride(Size constraint)
    {
        MeasurePanes(constraint, arrange: false);
        return new(double.IsFinite(constraint.Width) ? constraint.Width : Math.Max(LayoutHeader.DesiredSize.Width,
            LayoutSidebar.DesiredSize.Width + LayoutContent.DesiredSize.Width),
            double.IsFinite(constraint.Height) ? constraint.Height : LayoutHeader.DesiredSize.Height +
            Math.Max(LayoutSidebar.DesiredSize.Height, LayoutContent.DesiredSize.Height));
    }

    protected override void ArrangeOverride(Size size)
    {
        var plan = MeasurePanes(size, arrange: true);
        if (plan.Sidebar is { } sidebar) LayoutSidebar.Arrange(sidebar);
        LayoutContent.Arrange(plan.Content);
        LayoutHeader.Arrange(plan.Header);
    }

    private void RestoreNavigationFocus(object? sender, EventArgs args)
    {
        if (_navigationFocusTarget is null || _scene is not { } scene || _navigationFocusWork is not null) return;
        // A resize can retire the old popup's native focus peer in this frame.
        // Set focus after that publication and the new menu layout settle.
        _navigationFocusWork = scene.ScheduleBeforeRender(this, FocusLaidOutNavigation, () => _navigationFocusWork = null);
        if (_navigationFocusWork is null) FocusLaidOutNavigation();
    }

    private void FocusLaidOutNavigation()
    {
        _navigationFocusWork = null;
        var target = _navigationFocusTarget;
        if (target is null || _scene is not { } scene) return;
        _navigationFocusTarget = null;
        if (ReferenceEquals(target, LayoutSidebar))
        {
            var items = DrawingSemanticTree.GetChildren(SidebarMenu).OfType<DrawingMenuItem>();
            target = items.FirstOrDefault(item => item.IsNavigationSelected && item.Focusable && item.IsInputEnabled) ??
                items.FirstOrDefault(item => item.Focusable && item.IsInputEnabled) as DrawingElement ?? SearchBox;
        }
        scene.RestoreLogicalFocus(target);
    }

    private (Rect Header, Rect? Sidebar, Rect Content) MeasurePanes(Size size, bool arrange)
    {
        var viewport = new Rect(size);
        var (environment, origin) = GetValue(LayoutEnvironmentProperty);
        Rect? navigation = null;
        var main = viewport;
        if (double.IsFinite(size.Width) && double.IsFinite(size.Height) && environment.LayoutFeatures is { Count: > 0 } &&
            environment.ContentBounds is { } contentBounds)
        {
            var nativeViewport = viewport.Offset(origin.X, origin.Y);
            if (TryVerticalPanes(environment, nativeViewport, contentBounds, out var left, out var right))
            {
                navigation = left.Offset(-origin.X, -origin.Y);
                main = right.Offset(-origin.X, -origin.Y);
            }
            else
            {
                var preferred = _singleRegion is { IsEmpty: false } previous ? Center(previous) : (Point?)null;
                if (_scene?.FocusedElement is { } focus && IsWithin(focus, this) &&
                    DrawingVisualGeometry.GetBounds(_scene, focus) is { IsEmpty: false } focused)
                    preferred = Center(focused);
                // In tabletop posture the top half stays interactive even if the
                // editor used to sit in the lower half before the fold.
                var preferredPoint = environment.IsHorizontallyHalfOpened
                    ? new Point(nativeViewport.Left + nativeViewport.Width / 2, nativeViewport.Top)
                    : preferred is { } p ? new Point(p.X + origin.X, p.Y + origin.Y) : (Point?)null;
                main = environment.GetUsableContentRegion(nativeViewport, preferredPoint).Offset(-origin.X, -origin.Y);
            }
        }
        var separated = navigation is not null;
        var showSidebar = separated || main.Width >= NavigationBreakpoint;
        if (arrange)
        {
            // Native hosts also measure with unbounded constraints. Only the arranged
            // viewport should change sidebar mode, focus, or inherited breakpoints.
            _singleRegion = !separated && main != viewport ? main : null;
            var constrainedWidth = separated || _singleRegion is not null ? main.Width : (double?)null;
            SetPaneWidth(LayoutHeader, constrainedWidth);
            SetPaneWidth(LayoutContent, constrainedWidth);
            SetNavigationMode(separated, showSidebar);
        }
        var headerHeight = Math.Min(HeaderHeight, main.Height);
        var header = new Rect(main.X, main.Y, main.Width, headerHeight);
        var body = new Rect(main.X, main.Y + headerHeight, main.Width, Math.Max(0, main.Height - headerHeight));
        if (showSidebar)
        {
            var sidebarSize = (navigation ?? body).Size;
            LayoutSidebar.Measure(sidebarSize.Width, sidebarSize.Height);
            if (!separated)
            {
                var width = Math.Min(body.Width, LayoutSidebar.DesiredSize.Width);
                navigation = new Rect(body.X, body.Y, width, body.Height);
                body = new Rect(body.X + width, body.Y, body.Width - width, body.Height);
            }
        }
        LayoutHeader.Measure(header.Width, header.Height);
        LayoutContent.Measure(body.Width, body.Height);
        return (header, navigation, body);
    }

    private void SetPaneWidth(DrawingElement element, double? width)
    {
        if (width is { } value) element.SetValueFromProvider(Adaptive.ViewportWidthProperty, value, BindableValuePriority.Theme, this);
        else element.ClearValueFromProvider(Adaptive.ViewportWidthProperty, this);
    }

    private void SetNavigationMode(bool separated, bool showSidebar)
    {
        var focus = _scene?.FocusedElement;
        if (showSidebar && NavigationToggle.IsVisible)
        {
            if (focus is not null && (ReferenceEquals(focus, NavigationToggle) || IsWithin(focus, _navigationDrawer)))
                _navigationFocusTarget = LayoutSidebar;
            _navigationDrawer.CloseImmediately();
        }
        if (!showSidebar && LayoutSidebar.IsVisible && focus is not null &&
            (IsWithin(focus, LayoutSidebar) || ReferenceEquals(focus, DesktopNavigationToggle)))
            _navigationFocusTarget = NavigationToggle;
        if (separated && ReferenceEquals(focus, DesktopNavigationToggle)) _navigationFocusTarget = LayoutSidebar;

        // The divider belongs at the edge of the allocated pane.
        SidebarGrid.ColumnDefinitions[0].Width = separated ? GridLength.Star(1) : GridLength.Auto;
        _viewModel?.SetSeparateNavigationPane(separated);
        LayoutSidebar.IsVisible = showSidebar;
        DesktopNavigationToggle.IsVisible = showSidebar && !separated;
        NavigationToggle.IsVisible = !showSidebar;
    }

    private static bool IsWithin(IDrawingElement node, IDrawingElement ancestor)
    {
        for (IDrawingElement? current = node; current is not null; current = current.VisualParent)
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    private static Point Center(Rect rect) => new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);

    private static bool TryVerticalPanes(WindowEnvironmentSnapshot environment, Rect viewport, Rect contentBounds,
        out Rect left, out Rect right)
    {
        left = right = default;
        foreach (var feature in environment.LayoutFeatures!)
        {
            if (feature.Division != WindowDivisionAxis.Vertical) continue;
            var seam = feature.Bounds.Offset(-contentBounds.X, -contentBounds.Y);
            if (seam.Bottom <= viewport.Top || seam.Top >= viewport.Bottom) continue;
            var reserve = feature.IsOccluding || feature.ReserveDivisionBounds;
            var middle = seam.X + seam.Width / 2;
            var leftEdge = reserve ? seam.Left : middle;
            var rightEdge = reserve ? seam.Right : middle;
            if (leftEdge <= viewport.Left || rightEdge >= viewport.Right) continue;
            left = environment.GetUsableContentRegion(new Rect(viewport.X, viewport.Y, leftEdge - viewport.Left, viewport.Height));
            right = environment.GetUsableContentRegion(new Rect(rightEdge, viewport.Y, viewport.Right - rightEdge, viewport.Height));
            if (!left.IsEmpty && !right.IsEmpty && Math.Min(left.Bottom, right.Bottom) > Math.Max(left.Top, right.Top)) return true;
        }
        return false;
    }

}
