using System.Globalization;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
public class DrawingTreeDataGridColumnCreateOptions
{
    public GridLength? Width { get; set; } = null;
    public bool? CanUserResize { get; set; } = null;
    public bool? CanUserSort { get; set; } = null;
    public bool? CanUserReorder { get; set; } = null;
    public bool? AllowTriStateSorting { get; set; } = null;
    public GridLength MinWidth { get; set; } = new GridLength(30);
    public GridLength? MaxWidth { get; set; } = null;
    public Comparison<object?>? CompareAscending { get; set; } = null;
    public Comparison<object?>? CompareDescending { get; set; } = null;
    public DrawingTreeDataGridBeginEditGestures BeginEditGestures { get; set; } = DrawingTreeDataGridBeginEditGestures.Default;
    public HorizontalAlignment HorizontalContentAlignment { get; set; } = HorizontalAlignment.Stretch;
    public VerticalAlignment VerticalContentAlignment { get; set; } = VerticalAlignment.Center;
    public DrawingTreeDataGridBinding? Binding { get; set; }

    internal virtual void Apply(DrawingTreeDataGridColumn column)
    {
        if (Width is { } value)
            column.Width = value;
        column.CanUserResize = CanUserResize;
        column.CanUserSort = CanUserSort;
        column.CanUserReorder = CanUserReorder;
        column.AllowTriStateSorting = AllowTriStateSorting;
        column.MinWidth = MinWidth;
        column.MaxWidth = MaxWidth;
        column.CompareAscending = CompareAscending;
        column.CompareDescending = CompareDescending;
        column.BeginEditGestures = BeginEditGestures;
        column.HorizontalContentAlignment = HorizontalContentAlignment;
        column.VerticalContentAlignment = VerticalContentAlignment;
    }
}

public class DrawingTreeDataGridTextColumnCreateOptions : DrawingTreeDataGridColumnCreateOptions
{
    public bool IsReadOnly { get; set; } = false;
    public bool IsTextSearchEnabled { get; set; } = true;
    public bool UseDrawnCells { get; set; } = false;
    public string? StringFormat { get; set; } = null;
    public CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;
    public TextLayoutTrimming TextTrimming { get; set; } = TextLayoutTrimming.None;
    public TextLayoutWrapping TextWrapping { get; set; } = TextLayoutWrapping.NoWrap;
    public TextLayoutAlignment TextAlignment { get; set; } = TextLayoutAlignment.Start;

    internal override void Apply(DrawingTreeDataGridColumn value)
    {
        base.Apply(value);
        if (value is DrawingTreeDataGridTextColumn column)
        {
            column.IsReadOnly = IsReadOnly;
            column.IsTextSearchEnabled = IsTextSearchEnabled;
            column.UseDrawnCells = UseDrawnCells;
            column.StringFormat = StringFormat;
            column.Culture = Culture;
            column.TextTrimming = TextTrimming;
            column.TextWrapping = TextWrapping;
            column.TextAlignment = TextAlignment;
        }
    }
}

public class DrawingTreeDataGridCheckBoxColumnCreateOptions : DrawingTreeDataGridColumnCreateOptions
{
    public bool IsReadOnly { get; set; } = false;

    internal override void Apply(DrawingTreeDataGridColumn value)
    {
        base.Apply(value);
        if (value is DrawingTreeDataGridCheckBoxColumn column)
        {
            column.IsReadOnly = IsReadOnly;
        }
    }
}

public class DrawingTreeDataGridTemplateColumnCreateOptions : DrawingTreeDataGridColumnCreateOptions
{
    public DrawingTreeDataGridBinding? TextSearchBinding { get; set; } = null;

    internal override void Apply(DrawingTreeDataGridColumn value)
    {
        base.Apply(value);
        if (value is DrawingTreeDataGridTemplateColumn column)
        {
            column.TextSearchBinding = TextSearchBinding;
        }
    }
}

public class DrawingTreeDataGridHierarchicalExpanderColumnCreateOptions<TModel> : DrawingTreeDataGridColumnCreateOptions
{
}

public class DrawingTreeDataGridHierarchicalExpanderTextColumnCreateOptions<TModel> : DrawingTreeDataGridTextColumnCreateOptions
{
}
