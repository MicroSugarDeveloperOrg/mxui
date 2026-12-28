using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Standard XAML DataGrid scroll bar visibility, layered on the existing auto-hiding scroll bar chrome:
/// Auto (default) is the existing behavior: the bar part stays in the template and its chrome hides it while the axis
/// has nothing to scroll or the pointer is away. Visible keeps the bar shown (AutoHide off). Hidden removes the bar but
/// keeps wheel, touch and keyboard scrolling. Disabled removes it and pins that axis at offset 0, including
/// programmatic scrolling. The template binds each bar's IsVisible to IsHorizontalScrollBarVisible / IsVerticalScrollBarVisible.
/// </summary>
public partial class DrawingDataGrid
{
    public static readonly BindableProperty<DrawingDataGrid, ScrollBarVisibility> HorizontalScrollBarVisibilityProperty =
        BindableProperty<DrawingDataGrid, ScrollBarVisibility>.Create(nameof(HorizontalScrollBarVisibility), ScrollBarVisibility.Auto,
            validateValue: static (_, value) => Enum.IsDefined(typeof(ScrollBarVisibility), value), propertyChanged: static (grid, _, _) => grid.ScrollBarVisibilityChanged());
    public static readonly BindableProperty<DrawingDataGrid, ScrollBarVisibility> VerticalScrollBarVisibilityProperty =
        BindableProperty<DrawingDataGrid, ScrollBarVisibility>.Create(nameof(VerticalScrollBarVisibility), ScrollBarVisibility.Auto,
            validateValue: static (_, value) => Enum.IsDefined(typeof(ScrollBarVisibility), value), propertyChanged: static (grid, _, _) => grid.ScrollBarVisibilityChanged());
    private static readonly BindablePropertyKey<DrawingDataGrid, bool> IsHorizontalScrollBarVisibleKey =
        BindableProperty<DrawingDataGrid, bool>.CreateReadOnly(nameof(IsHorizontalScrollBarVisible), true);
    private static readonly BindablePropertyKey<DrawingDataGrid, bool> IsVerticalScrollBarVisibleKey =
        BindableProperty<DrawingDataGrid, bool>.CreateReadOnly(nameof(IsVerticalScrollBarVisible), true);
    public static readonly BindableProperty<DrawingDataGrid, bool> IsHorizontalScrollBarVisibleProperty = IsHorizontalScrollBarVisibleKey.BindableProperty;
    public static readonly BindableProperty<DrawingDataGrid, bool> IsVerticalScrollBarVisibleProperty = IsVerticalScrollBarVisibleKey.BindableProperty;

    public ScrollBarVisibility HorizontalScrollBarVisibility { get => GetValue(HorizontalScrollBarVisibilityProperty); set => SetValue(HorizontalScrollBarVisibilityProperty, value); }
    public ScrollBarVisibility VerticalScrollBarVisibility { get => GetValue(VerticalScrollBarVisibilityProperty); set => SetValue(VerticalScrollBarVisibilityProperty, value); }
    /// <summary>Whether the template keeps the horizontal bar part (Auto or Visible); its chrome still auto-hides under Auto.</summary>
    public bool IsHorizontalScrollBarVisible => GetValue(IsHorizontalScrollBarVisibleProperty);
    /// <summary>Whether the template keeps the vertical bar part (Auto or Visible); its chrome still auto-hides under Auto.</summary>
    public bool IsVerticalScrollBarVisible => GetValue(IsVerticalScrollBarVisibleProperty);

    internal bool IsHorizontalScrollDisabled => HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled;
    internal bool IsVerticalScrollDisabled => VerticalScrollBarVisibility == ScrollBarVisibility.Disabled;
    private bool _horizontalForcedShown, _verticalForcedShown;

    private void UpdateScrollBarVisibility()
    {
        SetValue(IsHorizontalScrollBarVisibleKey, HorizontalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible);
        SetValue(IsVerticalScrollBarVisibleKey, VerticalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible);
        // Visible turns the bar's auto-hide off; leaving Visible restores whatever the theme sets.
        static void Force(DrawingScrollBar? bar, bool show, ref bool forced)
        {
            if (bar is not { IsDisposed: false }) { forced = false; return; }
            if (show) { bar.AutoHide = false; forced = true; }
            else if (forced) { bar.ClearValue(DrawingScrollBar.AutoHideProperty); forced = false; }
        }
        Force(_horizontal, HorizontalScrollBarVisibility == ScrollBarVisibility.Visible, ref _horizontalForcedShown);
        Force(_vertical, VerticalScrollBarVisibility == ScrollBarVisibility.Visible, ref _verticalForcedShown);
    }

    private void ScrollBarVisibilityChanged()
    {
        if (IsDisposed) return;
        (_part as DrawingDataGridPresenter)?.ReclampOffsets();
        SynchronizeBars();
        UpdateScrollBarVisibility();
        InvalidateMeasure();
    }
}
