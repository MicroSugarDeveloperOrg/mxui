using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    // Attached like the standard ScrollViewer properties: set on a control (ListBox, TextBox, ...), they configure the
    // ScrollViewer inside its template (see DrawingScrollViewer.Attached.cs); on a viewer they are its own settings.
    public static readonly BindableProperty<DrawingElement, ScrollBarVisibility> VerticalScrollBarVisibilityProperty =
        BindableProperty<DrawingElement, ScrollBarVisibility>.CreateAttached(typeof(DrawingScrollViewer), nameof(VerticalScrollBarVisibility), ScrollBarVisibility.Auto,
            validateValue: static (_, value) => ValidVisibility(value), propertyChanged: static (element, _, _) => ScrollSettingChanged(element, policy: true));
    public static readonly BindableProperty<DrawingElement, ScrollBarVisibility> HorizontalScrollBarVisibilityProperty =
        BindableProperty<DrawingElement, ScrollBarVisibility>.CreateAttached(typeof(DrawingScrollViewer), nameof(HorizontalScrollBarVisibility), ScrollBarVisibility.Disabled,
            validateValue: static (_, value) => ValidVisibility(value), propertyChanged: static (element, _, _) => ScrollSettingChanged(element, policy: true));
    public static readonly BindableProperty<DrawingElement, bool> AutoHideScrollBarsProperty =
        BindableProperty<DrawingElement, bool>.CreateAttached(typeof(DrawingScrollViewer), nameof(AutoHideScrollBars), true,
            propertyChanged: static (element, _, _) => ScrollSettingChanged(element, policy: false));
    public static readonly BindableProperty<DrawingScrollViewer, double> ScrollBarThicknessProperty =
        BindableProperty<DrawingScrollViewer, double>.Create(nameof(ScrollBarThickness), 12d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value),
            propertyChanged: static (viewer, _, _) => viewer.SynchronizeScrollBars());
    public ScrollBarVisibility VerticalScrollBarVisibility { get => GetValue(VerticalScrollBarVisibilityProperty); set => SetValue(VerticalScrollBarVisibilityProperty, value); }
    public ScrollBarVisibility HorizontalScrollBarVisibility { get => GetValue(HorizontalScrollBarVisibilityProperty); set => SetValue(HorizontalScrollBarVisibilityProperty, value); }
    public bool AutoHideScrollBars { get => GetValue(AutoHideScrollBarsProperty); set => SetValue(AutoHideScrollBarsProperty, value); }
    public double ScrollBarThickness { get => GetValue(ScrollBarThicknessProperty); set => SetValue(ScrollBarThicknessProperty, value); }
    /// <summary>Template chrome (PART_VerticalScrollBar / PART_HorizontalScrollBar); never part of the scrolling content.</summary>
    public DrawingScrollBar? VerticalScrollBar => _vertical;
    public DrawingScrollBar? HorizontalScrollBar => _horizontal;
    private DrawingScrollBar? _vertical, _horizontal;
    private bool _synchronizingScrollBars;
    private static bool ValidVisibility(ScrollBarVisibility value)
        => value is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible or ScrollBarVisibility.Hidden or ScrollBarVisibility.Disabled;
    private void ScrollBarPolicyChanged()
    {
        if (IsDisposed) return;
        if (_content is not null and not IDrawingSpatialViewport) InvalidateViewportMeasure();
        ScrollTo(HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : HorizontalOffset,
            VerticalScrollBarVisibility == ScrollBarVisibility.Disabled ? 0 : VerticalOffset);
        SynchronizeScrollBars();
    }
    private void ScrollBarValueChanged(object? sender, EventArgs args)
    {
        if (_synchronizingScrollBars || IsDisposed) return;
        if (ReferenceEquals(sender, VerticalScrollBar))
        {
            if (VerticalScrollBar!.IsDragging) { if (!IsDeferredScrollingEnabled) ScrollFromInput(HorizontalOffset, VerticalScrollBar.Value); }
            else ScrollTo(VerticalScrollBar.Value);
        }
        else if (ReferenceEquals(sender, HorizontalScrollBar))
        {
            if (HorizontalScrollBar!.IsDragging) { if (!IsDeferredScrollingEnabled) ScrollFromInput(HorizontalScrollBar.Value, VerticalOffset); }
            else ScrollTo(HorizontalScrollBar.Value, VerticalOffset);
        }
    }
    private void ScrollBarValueCompleted(object? sender, EventArgs args)
    { if (!_synchronizingScrollBars) SynchronizeScrollBars(); }
    // Deferred scrolling applies the thumb position once, when the drag ends.
    private void ScrollBarScrolled(object? sender, ScrollEventArgs args)
    {
        if (args.ScrollEventType != ScrollEventType.EndScroll || !IsDeferredScrollingEnabled || _synchronizingScrollBars || IsDisposed) return;
        if (ReferenceEquals(sender, VerticalScrollBar)) ScrollFromInput(HorizontalOffset, VerticalScrollBar!.Value);
        else if (ReferenceEquals(sender, HorizontalScrollBar)) ScrollFromInput(HorizontalScrollBar!.Value, VerticalOffset);
        SynchronizeScrollBars();
    }
    private void AttachScrollBars(DrawingScrollBar? vertical, DrawingScrollBar? horizontal)
    {
        DetachScrollBars();
        _vertical = vertical; _horizontal = horizontal;
        foreach (var bar in new[] { vertical, horizontal })
        {
            if (bar is null) continue;
            bar.ValueChanged += ScrollBarValueChanged; bar.ValueSetCompleted += ScrollBarValueCompleted; bar.Scroll += ScrollBarScrolled;
            bar.PropertyChanged += ScrollBarPropertyChanged;
        }
        RefreshExpanded();
        SynchronizeScrollBars();
    }
    private void DetachScrollBars()
    {
        foreach (var bar in new[] { _vertical, _horizontal })
        {
            if (bar is null) continue;
            bar.ValueChanged -= ScrollBarValueChanged; bar.ValueSetCompleted -= ScrollBarValueCompleted; bar.Scroll -= ScrollBarScrolled;
            bar.PropertyChanged -= ScrollBarPropertyChanged;
        }
        _vertical = _horizontal = null;
    }
    /// <summary>Pushes range, viewport and visibility policy to the template scrollbars. Placement and size
    /// (ScrollBarThickness) belong to the template.</summary>
    private void SynchronizeScrollBars()
    {
        if (IsDisposed || _synchronizingScrollBars) return;
        _synchronizingScrollBars = true;
        try
        {
            bool Show(ScrollBarVisibility policy, double range) => policy == ScrollBarVisibility.Visible || policy == ScrollBarVisibility.Auto && range > 0;
            void Sync(DrawingScrollBar? bar, bool visible, double range, double viewport, double value, ScrollBarVisibility policy)
            {
                if (bar is null || bar.IsDisposed) return;
                if (bar.IsVisible != visible) bar.IsVisible = visible;
                bar.AutoHide = AutoHideScrollBars && policy != ScrollBarVisibility.Visible;
                bar.Maximum = range; bar.ViewportSize = viewport; bar.LargeChange = Math.Max(1, viewport);
                if (!(IsDeferredScrollingEnabled && bar.IsDragging)) bar.Value = value;
            }
            Sync(_vertical, Show(VerticalScrollBarVisibility, ScrollableExtent), ScrollableExtent, ViewportHeight, VerticalOffset, VerticalScrollBarVisibility);
            Sync(_horizontal, VerticalItems is null && Show(HorizontalScrollBarVisibility, ScrollableWidth), ScrollableWidth, ViewportWidth, HorizontalOffset, HorizontalScrollBarVisibility);
        }
        finally { _synchronizingScrollBars = false; }
    }
}
