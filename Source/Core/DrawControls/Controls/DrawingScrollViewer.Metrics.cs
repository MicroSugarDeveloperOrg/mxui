using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer
{
    private int _viewportLayoutDepth;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ViewportWidthKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ViewportWidth), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ViewportWidthProperty = ViewportWidthKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ViewportHeightKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ViewportHeight), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ViewportHeightProperty = ViewportHeightKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ExtentWidthKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ExtentWidth), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ExtentWidthProperty = ExtentWidthKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ExtentHeightKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ExtentHeight), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ExtentHeightProperty = ExtentHeightKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> HorizontalOffsetKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(HorizontalOffset), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> HorizontalOffsetProperty = HorizontalOffsetKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> VerticalOffsetKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(VerticalOffset), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> VerticalOffsetProperty = VerticalOffsetKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ScrollableWidthKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ScrollableWidth), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ScrollableWidthProperty = ScrollableWidthKey.BindableProperty;

    private static readonly BindablePropertyKey<DrawingScrollViewer, double> ScrollableHeightKey =
        BindableProperty<DrawingScrollViewer, double>.CreateReadOnly(nameof(ScrollableHeight), 0d);
    public static readonly BindableProperty<DrawingScrollViewer, double> ScrollableHeightProperty = ScrollableHeightKey.BindableProperty;

    private void RaiseScrollChanged()
    {
        if (_viewportLayoutDepth == 0 && !IsDisposed)
        {
            Publish(HorizontalOffsetKey, HorizontalOffset);
            Publish(VerticalOffsetKey, VerticalOffset);
        }
        ScrollChanged?.Invoke(this, EventArgs.Empty);
    }

    // Keep live getters during layout. Bindings see the settled metrics only.
    private void PublishMetrics()
    {
        if (_viewportLayoutDepth != 0 || IsDisposed) return;
        Publish(ViewportWidthKey, ViewportWidth);
        Publish(ViewportHeightKey, ViewportHeight);
        Publish(ExtentWidthKey, ExtentWidth);
        Publish(ExtentHeightKey, ExtentHeight);
        Publish(HorizontalOffsetKey, HorizontalOffset);
        Publish(VerticalOffsetKey, VerticalOffset);
        Publish(ScrollableWidthKey, ScrollableWidth);
        Publish(ScrollableHeightKey, ScrollableHeight);

    }

    private void Publish(BindablePropertyKey<DrawingScrollViewer, double> key, double value)
    {
        if (GetValue(key.BindableProperty) != value) SetValue(key, value);
    }

    internal override bool ShouldInvalidateOnPropertyChanged(BindableProperty property) =>
        property != ViewportWidthProperty &&
        property != ViewportHeightProperty &&
        property != ExtentWidthProperty &&
        property != ExtentHeightProperty &&
        property != HorizontalOffsetProperty &&
        property != VerticalOffsetProperty &&
        property != ScrollableWidthProperty &&
        property != ScrollableHeightProperty &&
        base.ShouldInvalidateOnPropertyChanged(property);
}
