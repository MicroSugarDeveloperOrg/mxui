using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    public static readonly BindableProperty<DrawingScene, bool> AvoidWindowLayoutFeaturesProperty =
        BindableProperty<DrawingScene, bool>.Create(nameof(AvoidWindowLayoutFeatures), false,
            options: BindablePropertyOptions.AffectsMeasure);

    /// <summary>Keep the root Content in one usable region when the window reports a division or occlusion.
    /// Applications laying out multiple panes can read the window's layout features and arrange their own content.</summary>
    public bool AvoidWindowLayoutFeatures
    {
        get => GetValue(AvoidWindowLayoutFeaturesProperty);
        set => SetValue(AvoidWindowLayoutFeaturesProperty, value);
    }

    private IWindowEnvironment? _layoutEnvironment;
    private Rect? _layoutRegion;
    private double? _layoutRegionWidth;

    internal WindowEnvironmentSnapshot CurrentWindowEnvironment =>
        _layoutEnvironment?.Current ?? WindowEnvironmentSnapshot.Unknown;

    internal bool HasWindowLayoutFeatures => CurrentWindowEnvironment.LayoutFeatures is { Count: > 0 };

    private void WindowLayoutEnvironmentChanged(object? sender, WindowEnvironmentChangedEventArgs args)
    {
        if (IsDisposed || !ReferenceEquals(sender, _layoutEnvironment)) return;
        var before = args.Previous;
        var after = args.Current;
        if (before.LayoutFeatures is not { Count: > 0 } && after.LayoutFeatures is not { Count: > 0 } &&
            _popups?.HasOpenPopups != true) return;
        if (before != after) InvalidateMeasure();
    }

    internal Rect SelectWindowLayoutRegion(Rect viewport, Point? preferred = null)
    {
        var environment = CurrentWindowEnvironment;
        if (environment.LayoutFeatures is not { Count: > 0 }) return viewport;
        var origin = NativeContentOrigin ?? Point.Zero;
        return environment.GetUsableContentRegion(viewport.Offset(origin.X, origin.Y),
            preferred is { } point ? new Point(point.X + origin.X, point.Y + origin.Y) : null).Offset(-origin.X, -origin.Y);
    }

    private bool HasPopupInputPaneOcclusions =>
        (CurrentWindowEnvironment.IsInputPaneVisible != false && CurrentWindowEnvironment.InputPaneOcclusionCount > 0) ||
        DrawingInputPaneRegions.Count > 0;

    internal Rect AvoidPopupInputPanes(Rect viewport, Point? preferred = null)
    {
        if (viewport.IsEmpty || !HasPopupInputPaneOcclusions) return viewport;
        var environment = CurrentWindowEnvironment;
        var origin = NativeContentOrigin ?? Point.Zero;
        List<Rect>? occlusions = null;
        var bottom = viewport.Bottom;
        if (environment.IsInputPaneVisible != false)
        {
            for (var i = 0; i < environment.InputPaneOcclusionCount; i++)
                if (environment.GetContentOcclusion(i) is { } pane) Include(pane.Offset(-origin.X, -origin.Y));
        }
        foreach (var pane in DrawingInputPaneRegions) Include(pane);
        var available = new Rect(viewport.X, viewport.Y, viewport.Width, Math.Max(0, bottom - viewport.Top));
        return occlusions is null || available.IsEmpty
            ? available
            : WindowEnvironmentSnapshot.AvoidOcclusions(available, occlusions, preferred);

        void Include(Rect pane)
        {
            if (pane.IsEmpty || pane.Right <= viewport.Left || pane.Left >= viewport.Right ||
                pane.Bottom <= viewport.Top || pane.Top >= viewport.Bottom) return;
            // Keep the established top-aligned budget for a docked, full-width keyboard.
            if (pane.Left <= viewport.Left && pane.Right >= viewport.Right && pane.Bottom >= viewport.Bottom)
                bottom = Math.Min(bottom, pane.Top);
            else
                (occlusions ??= new()).Add(pane);
        }
    }

    internal Rect? GetNativePopupRegion(Rect anchor)
    {
        if (LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return null;
        var viewport = new Rect(LayoutRect.Size);
        var preferred = Center(anchor);
        if (HasWindowLayoutFeatures)
            return ConstrainPopupViewport(SelectWindowLayoutRegion(viewport, preferred), preferred);
        if (!HasPopupInputPaneOcclusions) return null;
        var region = AvoidPopupInputPanes(viewport, preferred);
        return region == viewport ? null : region;
    }

    internal Rect ConstrainPopupViewport(Rect region, Point? preferred = null)
    {
        var origin = NativeContentOrigin ?? Point.Zero;
        if (CurrentWindowEnvironment.GetVisibleContentBounds() is { IsEmpty: false } visible)
        {
            var intersection = WindowEnvironmentSnapshot.Intersect(region, visible.Offset(-origin.X, -origin.Y));
            if (!intersection.IsEmpty) region = intersection;
        }
        return AvoidPopupInputPanes(region, preferred);
    }

    private Rect? SelectContentLayoutRegion(Size size)
    {
        if (!AvoidWindowLayoutFeatures || !HasWindowLayoutFeatures ||
            !DrawingRangeBase.Finite(size.Width) || !DrawingRangeBase.Finite(size.Height)) return null;

        var surface = new Rect(size);
        var preferred = _layoutRegion is { IsEmpty: false } previous ? Center(previous) : (Point?)null;
        if (ViewportFocus is { } focus && Content is { } content && DrawingVisualGeometry.Contains(content, focus) &&
            DrawingVisualGeometry.GetBounds(this, focus) is { IsEmpty: false } focused)
            preferred = Center(focused);
        var region = SelectWindowLayoutRegion(surface, preferred);
        return region == surface ? null : region;
    }

    internal static Point Center(Rect rect) => new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);

    private void PublishContentRegionWidth(IDrawingElement? content, double? width)
    {
        if (width == _layoutRegionWidth || content is not BindableObject target || content.IsDisposed) return;
        _layoutRegionWidth = width;
        if (width is { } value) target.SetValueFromProvider(Adaptive.ViewportWidthProperty, value, BindableValuePriority.Theme, this);
        else target.ClearValueFromProvider(Adaptive.ViewportWidthProperty, this);
    }
}
