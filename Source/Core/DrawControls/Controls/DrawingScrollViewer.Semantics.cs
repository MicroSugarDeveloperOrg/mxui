using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingScrollViewer : IDrawingSemanticScrollElement
{
    public static readonly BindableProperty<DrawingScrollViewer, string?> AutomationNameProperty =
        BindableProperty<DrawingScrollViewer, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ScrollViewer;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public DrawingSemanticScrollState SemanticScrollState => new(
        HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && VerticalItems is null && ScrollableWidth > 0 ? HorizontalOffset / ScrollableWidth * 100 : -1,
        VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && ScrollableExtent > 0 ? VerticalOffset / ScrollableExtent * 100 : -1,
        ExtentWidth > 0 ? Math.Min(100, ViewportWidth / ExtentWidth * 100) : 100,
        ExtentHeight > 0 ? Math.Min(100, ViewportHeight / ExtentHeight * 100) : 100,
        HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled && ScrollableWidth > 0 && VerticalItems is null,
        VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && ScrollableExtent > 0);
    public bool SetSemanticScrollPercent(double horizontal, double vertical)
    {
        static bool Valid(double value) => value == -1 || !double.IsNaN(value) && !double.IsInfinity(value) && value >= 0 && value <= 100;
        if (IsDisposed || !IsVisible || !IsInputEnabled || !Valid(horizontal) || !Valid(vertical)) return false;
        var state = SemanticScrollState;
        if (horizontal != -1 && !state.HorizontallyScrollable || vertical != -1 && !state.VerticallyScrollable) return false;
        ScrollTo(horizontal == -1 ? HorizontalOffset : horizontal / 100 * ScrollableWidth,
            vertical == -1 ? VerticalOffset : vertical / 100 * ScrollableExtent); return !IsDisposed;
    }
    public bool ScrollSemantic(DrawingSemanticScrollAmount horizontal, DrawingSemanticScrollAmount vertical)
    {
        static double Delta(DrawingSemanticScrollAmount amount, double viewport) => amount switch {
            DrawingSemanticScrollAmount.None => 0, DrawingSemanticScrollAmount.SmallDecrement => -viewport / 10,
            DrawingSemanticScrollAmount.SmallIncrement => viewport / 10, DrawingSemanticScrollAmount.LargeDecrement => -viewport,
            DrawingSemanticScrollAmount.LargeIncrement => viewport, _ => double.NaN };
        var x = Delta(horizontal, ViewportWidth); var y = Delta(vertical, ViewportHeight); var state = SemanticScrollState;
        if (IsDisposed || !IsVisible || !IsInputEnabled || double.IsNaN(x) || double.IsNaN(y) || x != 0 && !state.HorizontallyScrollable || y != 0 && !state.VerticallyScrollable) return false;
        ScrollTo(Math.Max(0, HorizontalOffset + x), Math.Max(0, VerticalOffset + y)); return !IsDisposed;
    }
}
