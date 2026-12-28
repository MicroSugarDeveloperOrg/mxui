using System.Collections;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Indexed horizontal/grid/wrap virtualization; no off-screen visual generation.</summary>
public class DrawingSpatialItemsControl : DrawingItemsControl, IDrawingSpatialItemsControl
{
    public static readonly BindableProperty<DrawingSpatialItemsControl, DrawingSpatialLayout> LayoutProperty =
        BindableProperty<DrawingSpatialItemsControl, DrawingSpatialLayout>.Create(nameof(Layout), DrawingSpatialLayout.Wrap,
            validateValue: static (_, value) => value is DrawingSpatialLayout.Vertical or DrawingSpatialLayout.Horizontal or DrawingSpatialLayout.UniformGrid or DrawingSpatialLayout.Wrap,
            propertyChanged: static (control, _, _) => control.RefreshSpatialLayout(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSpatialItemsControl, double> ItemWidthProperty =
        BindableProperty<DrawingSpatialItemsControl, double>.Create(nameof(ItemWidth), 120d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (c, _, _) => c.RefreshSpatialLayout());
    public static readonly BindableProperty<DrawingSpatialItemsControl, double> ItemHeightProperty =
        BindableProperty<DrawingSpatialItemsControl, double>.Create(nameof(ItemHeight), 32d, validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (c, _, _) => c.RefreshSpatialLayout());
    public static readonly BindableProperty<DrawingSpatialItemsControl, int> ColumnsProperty =
        BindableProperty<DrawingSpatialItemsControl, int>.Create(nameof(Columns), 1, validateValue: static (_, value) => value > 0, propertyChanged: static (c, _, _) => c.RefreshSpatialLayout());
    public DrawingSpatialLayout Layout { get => GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }
    public double ItemWidth { get => GetValue(ItemWidthProperty); set => SetValue(ItemWidthProperty, value); }
    public double ItemHeight { get => GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public static readonly BindableProperty<DrawingSpatialItemsControl, int> OverscanProperty =
        BindableProperty<DrawingSpatialItemsControl, int>.Create(nameof(Overscan), 1, validateValue: static (_, value) => value >= 0,
            propertyChanged: static (control, _, _) => control.RefreshSpatialLayout());
    public int Overscan { get => GetValue(OverscanProperty); set => SetValue(OverscanProperty, value); }
    public Rect Viewport { get; private set; }
    public Size Extent { get; private set; }
    internal long ScrollLayoutRevision { get; private set; }
    private bool _spatialUpdating;
    private int _layoutCount = -1;
    private DrawingItemContainer[]? _arrangeContainers;
    private (int Count, int Columns, int FirstRow, int LastRow, int FirstColumn, int LastColumn)? _window;
    public int CurrentIndex { get; private set; } = -1;
    public DrawingSpatialItemsControl()
    {
        Focusable = true; ClipToBounds = true; SetRealizationWindow(0, 0);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled || args.Key.IsComposing || args.Key.Modifiers != ModifierKeys.None ||
                !(DrawingInputOwnership.BelongsTo(args.OriginalSource, this) ||
                    ItemContainers.Any(item => DrawingInputOwnership.BelongsTo(args.OriginalSource, item)))) return;
            var next = CurrentIndex < 0 ? (Count > 0 ? 0 : -1) : GetNeighbor(CurrentIndex, args.Key.Key);
            if (args.Key.Key == Key.Home) next = Count > 0 ? 0 : -1;
            if (args.Key.Key == Key.End) next = Count - 1;
            if (args.Key.Key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End) || next < 0) return;
            FocusItem(next); args.Handled = true;
        });
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (!args.Pointer.IsPrimaryPress) return;
            for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            { var position = ItemContainers.Cast<IDrawingElement>().ToList().IndexOf(node); if (position >= 0) { CurrentIndex = RealizationIndexes[position]; break; } }
        }, handledEventsToo: true);
    }
    public bool FocusItem(int index)
    {
        var bounds = GetItemBounds(index); CurrentIndex = index;
        // Templated viewers host content in PART_ContentPresenter; ask the viewer that owns it.
        if ((VisualParent is DrawingScrollContentPresenter { ScrollOwner: { } owner } ? owner : VisualParent as IDrawingContentScrollViewer) is { } host) host.BringIntoView(bounds);
        else SetViewport(new Rect(ScrollViewport.VisibleOffset(Viewport.X, Viewport.Width, bounds.Left, bounds.Right),
            ScrollViewport.VisibleOffset(Viewport.Y, Viewport.Height, bounds.Top, bounds.Bottom), Viewport.Width, Viewport.Height));
        var position = RealizationIndexes.ToList().IndexOf(index);
        if (position < 0) return false;
        if (ItemContainers[position] is DrawingElement element) { element.Focusable = true; return element.Focus(); }
        return false;
    }
    private int Count => (SourceItems as IList)?.Count ?? 0;
    private int ColumnCount => Layout switch {
        DrawingSpatialLayout.Horizontal => Math.Max(1, Count), DrawingSpatialLayout.Vertical => 1,
        DrawingSpatialLayout.Wrap => Math.Max(1, (int)Math.Min(int.MaxValue, Math.Floor(Viewport.Width / ItemWidth))), _ => Columns };
    public void SetViewport(Rect viewport)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingSpatialItemsControl));
        ScrollViewport.ValidateBounds(viewport);
        if (Overscan < 0) throw new ArgumentOutOfRangeException(nameof(Overscan));
        if (SourceItems is not null and not IList) throw new InvalidOperationException("Spatial viewports require an IList source.");
        if (Viewport.Equals(viewport)) return;
        var resized = Viewport.Width != viewport.Width || Viewport.Height != viewport.Height;
        Viewport = viewport; RefreshSpatialLayout(resized);
    }
    public Rect GetItemBounds(int index)
    {
        if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
        var columns = ColumnCount;
        return new(index % columns * ItemWidth, index / columns * ItemHeight, ItemWidth, ItemHeight);
    }
    public int GetNeighbor(int index, Key direction)
    {
        if (index < 0 || index >= Count) return -1;
        var columns = ColumnCount;
        var next = DrawingFlowLayout.LogicalKey(this, direction) switch { Key.Left => index % columns == 0 ? -1 : index - 1,
            Key.Right => index % columns == columns - 1 ? -1 : index + 1, Key.Up => index - columns, Key.Down => index + columns, _ => -1 };
        return next >= 0 && next < Count ? next : -1;
    }
    private void RefreshSpatialLayout(bool measure = true)
    {
        if (IsDisposed) return;
        // Pending browser offsets belong to the source and geometry of the committed window.
        if (measure) ScrollLayoutRevision++;
        if (_spatialUpdating || IsUpdatingItems) return;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin(measure ? "Spatial.Viewport.Geometry" : "Spatial.Viewport.Scroll", nameof(DrawingSpatialItemsControl));
        _spatialUpdating = true;
        try
        {
            var count = Count; _layoutCount = count; var columns = ColumnCount; var rows = (int)Math.Ceiling(count / (double)columns);
            Extent = count == 0 ? default : new(Math.Min(count, columns) * ItemWidth, rows * ItemHeight);
            if (!DrawingRangeBase.Finite(Extent.Width) || !DrawingRangeBase.Finite(Extent.Height)) throw new InvalidOperationException("Spatial extent overflow.");
            if (SourceItems is null) { SetRealizationWindow(0, 0); return; }
            var firstRow = 0; var lastRow = 0; var firstColumn = 0; var lastColumn = 0;
            if (Viewport.Width > 0 && Viewport.Height > 0)
            {
                firstRow = Math.Max(0, (int)Math.Min(rows, Viewport.Y / ItemHeight) - Overscan);
                lastRow = (int)Math.Min(rows, Math.Ceiling(Viewport.Bottom / ItemHeight) + Overscan);
                firstColumn = Math.Max(0, (int)Math.Min(columns, Viewport.X / ItemWidth) - Overscan);
                lastColumn = (int)Math.Min(columns, Math.Ceiling(Viewport.Right / ItemWidth) + Overscan);
            }
            var window = (count, columns, firstRow, lastRow, firstColumn, lastColumn);
            if (measure || _window != window)
            {
                var indexes = new List<int>();
                for (var row = firstRow; row < lastRow; row++) for (var column = firstColumn; column < lastColumn; column++)
                { var index = (long)row * columns + column; if (index < count) indexes.Add((int)index); }
                SetRealizationIndexes(indexes);
                _window = window;
                InvalidateMeasure();
            }
            else InvalidateArrange();
        }
        finally { _spatialUpdating = false; }
    }
    protected override void OnItemsChanged() { base.OnItemsChanged(); CurrentIndex = Math.Min(CurrentIndex, Count - 1); RefreshSpatialLayout(); }
    protected override void OnContainersChanged()
    {
        _arrangeContainers = null;
        base.OnContainersChanged();
        if (!_spatialUpdating && _layoutCount != Count) { CurrentIndex = Math.Min(CurrentIndex, Count - 1); RefreshSpatialLayout(); }
    }
    protected override Size MeasureOverride(Size constraint)
    {
        if (_spatialUpdating || IsUpdatingItems) return DesiredSize;
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Spatial.Measure", nameof(DrawingSpatialItemsControl));
        foreach (var container in ItemContainers) container.Measure(ItemWidth, ItemHeight);
        return new(Math.Min(constraint.Width, Viewport.Width), Math.Min(constraint.Height, Viewport.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Spatial.Arrange", nameof(DrawingSpatialItemsControl));
        var indexes = RealizationIndexes; var containers = _arrangeContainers ??= ItemContainers.ToArray();
        for (var i = 0; i < Math.Min(indexes.Count, containers.Length); i++)
        {
            if (!ReferenceEquals(containers, _arrangeContainers)) break; // Reentrant realization owns the next pass.
            if (indexes[i] < Count && !containers[i].IsDisposed) containers[i].Arrange(GetItemBounds(indexes[i]).Offset(-Viewport.X, -Viewport.Y));
        }
    }
    protected override void OnDispose()
    { _arrangeContainers = null; _window = null; base.OnDispose(); }
}
