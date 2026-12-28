using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard StackPanel snap points (IScrollSnapPointsInfo): along the stacking axis each visible child contributes its
// near edge, center or far edge. With Are*SnapPointsRegular the first child's size plus Spacing is the interval.
// A scroll viewer asks for points only when its snap type is set and only when a gesture or wheel step ends; the
// changed events are raised after an arrange that moved the points, and only while someone listens.
public partial class DrawingStack : IDrawingScrollSnapPointsInfo
{
    public static readonly BindableProperty<DrawingStack, bool> AreHorizontalSnapPointsRegularProperty =
        BindableProperty<DrawingStack, bool>.Create(nameof(AreHorizontalSnapPointsRegular), false);
    public static readonly BindableProperty<DrawingStack, bool> AreVerticalSnapPointsRegularProperty =
        BindableProperty<DrawingStack, bool>.Create(nameof(AreVerticalSnapPointsRegular), false);
    /// <summary>Horizontal snap points are evenly spaced (by the first child's width plus Spacing).</summary>
    public bool AreHorizontalSnapPointsRegular { get => GetValue(AreHorizontalSnapPointsRegularProperty); set => SetValue(AreHorizontalSnapPointsRegularProperty, value); }
    /// <summary>Vertical snap points are evenly spaced (by the first child's height plus Spacing).</summary>
    public bool AreVerticalSnapPointsRegular { get => GetValue(AreVerticalSnapPointsRegularProperty); set => SetValue(AreVerticalSnapPointsRegularProperty, value); }

    private EventHandler? _horizontalSnapPointsChanged, _verticalSnapPointsChanged;
    private object? _snapPointsChanged; // non-null while either event has handlers
    private (bool Horizontal, int Count, double Extent) _snapSignature;
    public event EventHandler? HorizontalSnapPointsChanged
    { add { _horizontalSnapPointsChanged += value; SyncSnapListeners(); } remove { _horizontalSnapPointsChanged -= value; SyncSnapListeners(); } }
    public event EventHandler? VerticalSnapPointsChanged
    { add { _verticalSnapPointsChanged += value; SyncSnapListeners(); } remove { _verticalSnapPointsChanged -= value; SyncSnapListeners(); } }
    private void SyncSnapListeners() => _snapPointsChanged = _horizontalSnapPointsChanged ?? (object?)_verticalSnapPointsChanged;

    private void NotifySnapPointsChanged(bool horizontal, int count, double extent)
    {
        var signature = (horizontal, count, extent);
        if (signature == _snapSignature) return;
        _snapSignature = signature;
        (horizontal ? _horizontalSnapPointsChanged : _verticalSnapPointsChanged)?.Invoke(this, EventArgs.Empty);
    }

    public IReadOnlyList<double> GetIrregularSnapPoints(Orientation orientation, SnapPointsAlignment alignment)
    {
        if (orientation != Orientation) return [];
        var horizontal = orientation == Orientation.Horizontal;
        var points = new List<double>();
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            var rect = child.LayoutRect;
            var start = horizontal ? rect.X : rect.Y; var length = horizontal ? rect.Width : rect.Height;
            points.Add(alignment switch { SnapPointsAlignment.Center => start + length / 2, SnapPointsAlignment.Far => start + length, _ => start });
        }
        return points;
    }

    public double GetRegularSnapPoints(Orientation orientation, SnapPointsAlignment alignment, out double offset)
    {
        offset = 0;
        if (orientation != Orientation) return 0;
        var horizontal = orientation == Orientation.Horizontal;
        foreach (var child in DrawingElementCollection.SnapshotOf(Children))
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, this)) continue;
            var rect = child.LayoutRect;
            var length = horizontal ? rect.Width : rect.Height;
            offset = (horizontal ? rect.X : rect.Y) + alignment switch { SnapPointsAlignment.Center => length / 2, SnapPointsAlignment.Far => length, _ => 0 };
            return length + Spacing;
        }
        return 0;
    }
}
