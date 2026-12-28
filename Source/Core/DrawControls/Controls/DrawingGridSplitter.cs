using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Which tracks a <see cref="DrawingGridSplitter"/> resizes.</summary>
public enum GridResizeDirection { Auto, Columns, Rows }
/// <summary>Which two tracks around a <see cref="DrawingGridSplitter"/> share the size change.</summary>
public enum GridResizeBehavior { BasedOnAlignment, CurrentAndNext, PreviousAndCurrent, PreviousAndNext }

/// <summary>
/// Standard XAML GridSplitter: a thumb inside a <see cref="DrawingGrid"/> that moves size between two adjacent rows
/// or columns by dragging or with the arrow keys. The two tracks keep their combined size and their Min/Max limits;
/// star tracks stay star (in the new proportion), other tracks become pixel sizes.
/// </summary>
public partial class DrawingGridSplitter : DrawingThumb, IDrawingSemanticRangeElement
{
    public static readonly BindableProperty<DrawingGridSplitter, string?> AutomationNameProperty =
        BindableProperty<DrawingGridSplitter, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Slider;
    public string? SemanticName => AutomationName ?? DrawingControlText.Get(this, "Grid.Splitter");
    public bool IsSemanticEnabled => IsInputEnabled && SemanticRangeState.HasValue;
    public bool InvokeSemantic() => Focus();

    public DrawingSemanticRangeState SemanticRangeState
    {
        get
        {
            if (Grid is not { } grid || ReadTracks(grid) is not { } pair || pair.FirstSize + pair.SecondSize <= 0)
                return new(0, 100, 0, 0, 0, true, HasValue: false);

            var total = pair.FirstSize + pair.SecondSize;
            var (low, high) = Limits(grid, pair.Columns, pair.First, pair.Second, total);
            if (high < low) return new(0, 100, 0, 0, 0, true, HasValue: false);
            var scale = 100 / total;
            return new(low * scale, high * scale, Math.Max(low, Math.Min(high, pair.FirstSize)) * scale,
                KeyboardIncrement * scale, KeyboardIncrement * scale, !IsInputEnabled);
        }
    }

    public bool SetSemanticRangeValue(double value)
    {
        if (!DrawingRangeBase.Finite(value) || IsDragging || Grid is not { } grid) return false;
        if (!BeginResize() || _drag is not { } drag) return false;
        try
        {
            var fraction = Math.Max(0, Math.Min(100, value)) * .01;
            var physical = fraction * (drag.FirstSize + drag.SecondSize) - drag.FirstSize;
            if (drag.Columns && DrawingFlowLayout.IsRightToLeft(grid)) physical = -physical;
            if (Resolve(physical) is null) return false;
            Apply(physical);
            return true;
        }
        finally { _drag = null; }
    }

    public static readonly BindableProperty<DrawingGridSplitter, GridResizeDirection> ResizeDirectionProperty =
        BindableProperty<DrawingGridSplitter, GridResizeDirection>.Create(nameof(ResizeDirection), GridResizeDirection.Auto, propertyChanged: static (s, _, _) => s.UpdateCursor());
    public static readonly BindableProperty<DrawingGridSplitter, GridResizeBehavior> ResizeBehaviorProperty =
        BindableProperty<DrawingGridSplitter, GridResizeBehavior>.Create(nameof(ResizeBehavior), GridResizeBehavior.BasedOnAlignment);
    public static readonly BindableProperty<DrawingGridSplitter, double> KeyboardIncrementProperty =
        BindableProperty<DrawingGridSplitter, double>.Create(nameof(KeyboardIncrement), 10d, validateValue: static (_, v) => v > 0 && !double.IsInfinity(v));
    public static readonly BindableProperty<DrawingGridSplitter, double> DragIncrementProperty =
        BindableProperty<DrawingGridSplitter, double>.Create(nameof(DragIncrement), 1d, validateValue: static (_, v) => v > 0 && !double.IsInfinity(v));
    public GridResizeDirection ResizeDirection { get => GetValue(ResizeDirectionProperty); set => SetValue(ResizeDirectionProperty, value); }
    public GridResizeBehavior ResizeBehavior { get => GetValue(ResizeBehaviorProperty); set => SetValue(ResizeBehaviorProperty, value); }
    public double KeyboardIncrement { get => GetValue(KeyboardIncrementProperty); set => SetValue(KeyboardIncrementProperty, value); }
    public double DragIncrement { get => GetValue(DragIncrementProperty); set => SetValue(DragIncrementProperty, value); }

    private (int First, int Second, double FirstSize, double SecondSize, bool Columns)? _drag;
    private (int First, int Second, bool Columns, double FirstSize, double SecondSize, double ArrangedFirst, double ArrangedSecond)? _applied;
    private double _dragOffset;

    public DrawingGridSplitter()
    {
        Focusable = true;
        DragStarted += (_, _) => BeginResize();
        DragDelta += (_, e) =>
        {
            if (_drag is not { } drag) return;
            _dragOffset += drag.Columns ? e.HorizontalChange : e.VerticalChange;
            if (ShowsPreview) Preview(_dragOffset); else Apply(_dragOffset);
        };
        DragCompleted += (_, e) =>
        {
            // A previewed drag resizes once on release; a cancelled drag leaves the tracks unchanged.
            if (IsPreviewing && !e.Canceled) Apply(_dragOffset);
            EndPreview(); _drag = null; _dragOffset = 0;
        };
        UpdateCursor();
    }

    private DrawingGrid? Grid => VisualParent as DrawingGrid;

    /// <summary>Columns or rows, resolving Auto from alignment and shape like the standard control.</summary>
    public bool ResizesColumns => ResizeDirection switch
    {
        GridResizeDirection.Columns => true,
        GridResizeDirection.Rows => false,
        _ => HorizontalAlignment != HorizontalAlignment.Stretch || VerticalAlignment == VerticalAlignment.Stretch && LayoutRect.Width <= LayoutRect.Height,
    };

    private void UpdateCursor() => Cursor = ResizesColumns ? CursorShape.SizeLeftRight : CursorShape.SizeUpDown;
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); if (ResizeDirection == GridResizeDirection.Auto) UpdateCursor(); }

    private (int First, int Second)? Tracks(bool columns, int count)
    {
        var index = columns ? DrawingGrid.GetColumn(this) : DrawingGrid.GetRow(this);
        var behavior = ResizeBehavior;
        if (behavior == GridResizeBehavior.BasedOnAlignment)
            behavior = columns
                ? HorizontalAlignment switch { HorizontalAlignment.Left => GridResizeBehavior.PreviousAndCurrent, HorizontalAlignment.Right => GridResizeBehavior.CurrentAndNext, _ => GridResizeBehavior.PreviousAndNext }
                : VerticalAlignment switch { VerticalAlignment.Top => GridResizeBehavior.PreviousAndCurrent, VerticalAlignment.Bottom => GridResizeBehavior.CurrentAndNext, _ => GridResizeBehavior.PreviousAndNext };
        var (first, second) = behavior switch
        {
            GridResizeBehavior.CurrentAndNext => (index, index + 1),
            GridResizeBehavior.PreviousAndCurrent => (index - 1, index),
            _ => (index - 1, index + 1),
        };
        return first >= 0 && second < count ? (first, second) : null;
    }

    private bool BeginResize()
    {
        _drag = null; _dragOffset = 0;
        if (Grid is not { } grid || !IsInputEnabled || ReadTracks(grid) is not { } pair) return false;
        _drag = pair;
        return true;
    }

    private (int First, int Second, double FirstSize, double SecondSize, bool Columns)? ReadTracks(DrawingGrid grid)
    {
        var columns = ResizesColumns;
        var tracks = grid.GetArrangedTracks(columns ? Orientation.Horizontal : Orientation.Vertical);
        var definitions = columns ? grid.ColumnDefinitions.Count : grid.RowDefinitions.Count;
        if (Tracks(columns, Math.Min(tracks.Count, definitions)) is not { } pair) return null;
        Size Extent(int i) => tracks[i].Size;
        var firstSize = columns ? Extent(pair.First).Width : Extent(pair.First).Height;
        var secondSize = columns ? Extent(pair.Second).Width : Extent(pair.Second).Height;
        // Steps faster than layout (key repeat): continue from the last applied sizes while the grid still shows the old ones.
        if (_applied is { } last && last.First == pair.First && last.Second == pair.Second && last.Columns == columns &&
            last.ArrangedFirst == firstSize && last.ArrangedSecond == secondSize)
        { firstSize = last.FirstSize; secondSize = last.SecondSize; }
        return (pair.First, pair.Second, firstSize, secondSize, columns);
    }

    // The first track's size for a drag offset, after DragIncrement and both tracks' Min/Max limits; null when the
    // limits leave no room. The offset is physical; it is mirrored for columns under right-to-left layout.
    private double? Resolve(double offset)
    {
        if (_drag is not { } drag || Grid is not { } grid) return null;
        if (drag.Columns && DrawingFlowLayout.IsRightToLeft(grid)) offset = -offset;
        offset = Math.Round(offset / DragIncrement) * DragIncrement;
        var (low, high) = Limits(grid, drag.Columns, drag.First, drag.Second, drag.FirstSize + drag.SecondSize);
        if (high < low) return null;
        return Math.Max(low, Math.Min(high, drag.FirstSize + offset));
    }

    private static (double Low, double High) Limits(DrawingGrid grid, bool columns, int first, int second, double total)
    {
        double Min(int i) => columns ? grid.ColumnDefinitions[i].MinWidth : grid.RowDefinitions[i].MinHeight;
        double Max(int i)
        {
            var max = columns ? grid.ColumnDefinitions[i].MaxWidth : grid.RowDefinitions[i].MaxHeight;
            return max > 0 ? max : double.PositiveInfinity;
        }
        return (Math.Max(Min(first), total - Max(second)), Math.Min(Max(first), total - Min(second)));
    }

    private void Apply(double offset)
    {
        if (_drag is not { } drag || Grid is not { } grid || Resolve(offset) is not { } first) return;
        GridLength Length(int i) => drag.Columns ? grid.ColumnDefinitions[i].Width : grid.RowDefinitions[i].Height;
        var total = drag.FirstSize + drag.SecondSize;
        var second = total - first;
        void Set(int i, double size)
        {
            var length = Length(i).IsStar ? GridLength.Star(Math.Max(size, 0.0001)) : GridLength.Pixels(size);
            if (drag.Columns) grid.ColumnDefinitions[i].Width = length; else grid.RowDefinitions[i].Height = length;
        }
        Set(drag.First, first); Set(drag.Second, second);
        var arranged = grid.GetArrangedTracks(drag.Columns ? Orientation.Horizontal : Orientation.Vertical);
        _applied = (drag.First, drag.Second, drag.Columns, first, second,
            drag.Columns ? arranged[drag.First].Width : arranged[drag.First].Height, drag.Columns ? arranged[drag.Second].Width : arranged[drag.Second].Height);
    }

    public static readonly RoutedCommand ResizeLeftCommand = new("ResizeLeft", typeof(DrawingGridSplitter));
    public static readonly RoutedCommand ResizeRightCommand = new("ResizeRight", typeof(DrawingGridSplitter));
    public static readonly RoutedCommand ResizeUpCommand = new("ResizeUp", typeof(DrawingGridSplitter));
    public static readonly RoutedCommand ResizeDownCommand = new("ResizeDown", typeof(DrawingGridSplitter));
    static DrawingGridSplitter() => ControlKeyMap.Register<DrawingGridSplitter>(
        static (owner, key, source, action) => { owner.HandleKey(key, action); },
        GestureModifiers.Primary | GestureModifiers.Shift | GestureModifiers.Alt,
        (Key.Left, ResizeLeftCommand),
        (Key.Right, ResizeRightCommand),
        (Key.Up, ResizeUpCommand),
        (Key.Down, ResizeDownCommand));

    private void HandleKey(KeyEventArgs e, Key action)
    {
        var step = action switch
        {
            Key.Left when ResizesColumns => -KeyboardIncrement, Key.Right when ResizesColumns => KeyboardIncrement,
            Key.Up when !ResizesColumns => -KeyboardIncrement, Key.Down when !ResizesColumns => KeyboardIncrement,
            _ => 0d,
        };
        if (step != 0 && BeginResize()) { Apply(step); _drag = null; e.Handled = true; return; }
    }
}
