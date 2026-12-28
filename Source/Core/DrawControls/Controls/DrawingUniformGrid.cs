using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Equal-sized cells with automatic rows/columns; hidden children do not occupy cells.</summary>
public class DrawingUniformGrid : DrawingPanel, IDrawingUniformGrid
{
    public static readonly BindableProperty<DrawingUniformGrid, int> RowsProperty =
        BindableProperty<DrawingUniformGrid, int>.Create(nameof(Rows), 0, validateValue: static (_, v) => v >= 0 && v <= 65536, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingUniformGrid, int> ColumnsProperty =
        BindableProperty<DrawingUniformGrid, int>.Create(nameof(Columns), 0, validateValue: static (_, v) => v >= 0 && v <= 65536, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingUniformGrid, int> FirstColumnProperty =
        BindableProperty<DrawingUniformGrid, int>.Create(nameof(FirstColumn), 0, validateValue: static (_, v) => v >= 0 && v <= 65536, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Gap between columns / rows (standard UniformGrid.ColumnSpacing / RowSpacing); cells share the remaining space.</summary>
    public static readonly BindableProperty<DrawingUniformGrid, double> ColumnSpacingProperty =
        BindableProperty<DrawingUniformGrid, double>.Create(nameof(ColumnSpacing), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingUniformGrid, double> RowSpacingProperty =
        BindableProperty<DrawingUniformGrid, double>.Create(nameof(RowSpacing), 0d, validateValue: static (_, v) => v >= 0 && !double.IsInfinity(v), options: BindablePropertyOptions.AffectsMeasure);
    public double ColumnSpacing { get => GetValue(ColumnSpacingProperty); set => SetValue(ColumnSpacingProperty, value); }
    public double RowSpacing { get => GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }
    public int Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }
    public int FirstColumn { get => GetValue(FirstColumnProperty); set => SetValue(FirstColumnProperty, value); }
    internal (int Rows, int Columns, int First) GetCellLayout(int count)
    {
        var columns = Columns;
        if (columns == 0) columns = Rows > 0 ? Math.Max(1, (int)Math.Ceiling((double)count / Rows)) : Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count)));
        var first = FirstColumn < columns ? FirstColumn : 0;
        var rows = Rows > 0 ? Rows : Math.Max(1, (int)Math.Ceiling((count + (double)first) / columns));
        return (rows, columns, first);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var children = Children.Where(c => c.IsVisible && !c.IsDisposed).ToArray(); var cells = GetCellLayout(children.Length);
        double width = 0, height = 0;
        foreach (var child in children)
        {
            if (IsDisposed) break;
            if (!ReferenceEquals(child.VisualParent, this) || child.IsDisposed) continue;
            child.Measure(Cell(constraint.Width, cells.Columns, ColumnSpacing), Cell(constraint.Height, cells.Rows, RowSpacing));
            width = Math.Max(width, child.DesiredSize.Width); height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width * cells.Columns + ColumnSpacing * (cells.Columns - 1), height * cells.Rows + RowSpacing * (cells.Rows - 1));
    }
    protected override void ArrangeOverride(Size size)
    {
        var children = Children.Where(c => c.IsVisible && !c.IsDisposed).ToArray(); var cells = GetCellLayout(children.Length);
        var width = Cell(size.Width, cells.Columns, ColumnSpacing); var height = Cell(size.Height, cells.Rows, RowSpacing); var index = cells.First;
        foreach (var child in children)
        {
            if (IsDisposed) break;
            if (!ReferenceEquals(child.VisualParent, this) || child.IsDisposed) continue;
            child.Arrange(new Rect(index % cells.Columns * (width + ColumnSpacing), index / cells.Columns * (height + RowSpacing), width, height)); index++;
        }
    }
    // Cell size along one axis: the available length minus the gaps, shared evenly (unbounded stays unbounded).
    private static double Cell(double available, int count, double spacing)
        => double.IsInfinity(available) ? available : Math.Max(0, available - spacing * (count - 1)) / count;
}
