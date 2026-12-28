using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
public abstract class DrawingTreeDataGridColumn : BindableObject
{
    private static readonly BindablePropertyKey<DrawingTreeDataGridColumn, double> ActualWidthKey = BindableProperty<DrawingTreeDataGridColumn, double>.CreateReadOnly(nameof(ActualWidth), 0d);
    public static readonly BindableProperty<DrawingTreeDataGridColumn, double> ActualWidthProperty = ActualWidthKey.BindableProperty;
    public double ActualWidth => GetValue(ActualWidthProperty);

    internal void SetActualWidth(double value) => SetValue(ActualWidthKey, value);
    public static readonly BindableProperty<DrawingTreeDataGridColumn, bool?> AllowTriStateSortingProperty = BindableProperty<DrawingTreeDataGridColumn, bool?>.Create(nameof(AllowTriStateSorting), null);
    public bool? AllowTriStateSorting { get => GetValue(AllowTriStateSortingProperty); set => SetValue(AllowTriStateSortingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, DrawingTreeDataGridBeginEditGestures> BeginEditGesturesProperty = BindableProperty<DrawingTreeDataGridColumn, DrawingTreeDataGridBeginEditGestures>.Create(nameof(BeginEditGestures), DrawingTreeDataGridBeginEditGestures.Default);
    public DrawingTreeDataGridBeginEditGestures BeginEditGestures { get => GetValue(BeginEditGesturesProperty); set => SetValue(BeginEditGesturesProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, bool?> CanUserReorderProperty = BindableProperty<DrawingTreeDataGridColumn, bool?>.Create(nameof(CanUserReorder), null);
    public bool? CanUserReorder { get => GetValue(CanUserReorderProperty); set => SetValue(CanUserReorderProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, bool?> CanUserResizeProperty = BindableProperty<DrawingTreeDataGridColumn, bool?>.Create(nameof(CanUserResize), null);
    public bool? CanUserResize { get => GetValue(CanUserResizeProperty); set => SetValue(CanUserResizeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, bool?> CanUserSortProperty = BindableProperty<DrawingTreeDataGridColumn, bool?>.Create(nameof(CanUserSort), null);
    public bool? CanUserSort { get => GetValue(CanUserSortProperty); set => SetValue(CanUserSortProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, Comparison<object?>?> CompareAscendingProperty = BindableProperty<DrawingTreeDataGridColumn, Comparison<object?>?>.Create(nameof(CompareAscending), null);
    public Comparison<object?>? CompareAscending { get => GetValue(CompareAscendingProperty); set => SetValue(CompareAscendingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, Comparison<object?>?> CompareDescendingProperty = BindableProperty<DrawingTreeDataGridColumn, Comparison<object?>?>.Create(nameof(CompareDescending), null);
    public Comparison<object?>? CompareDescending { get => GetValue(CompareDescendingProperty); set => SetValue(CompareDescendingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, object?> HeaderProperty = BindableProperty<DrawingTreeDataGridColumn, object?>.Create(nameof(Header), null);
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, bool> IsVisibleProperty = BindableProperty<DrawingTreeDataGridColumn, bool>.Create(nameof(IsVisible), true);
    public bool IsVisible { get => GetValue(IsVisibleProperty); set => SetValue(IsVisibleProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, GridLength?> MaxWidthProperty = BindableProperty<DrawingTreeDataGridColumn, GridLength?>.Create(nameof(MaxWidth), null, validateValue: static (_, value) => value is null || ValidLength(value.Value, false));
    public GridLength? MaxWidth { get => GetValue(MaxWidthProperty); set => SetValue(MaxWidthProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, GridLength> MinWidthProperty = BindableProperty<DrawingTreeDataGridColumn, GridLength>.Create(nameof(MinWidth), new GridLength(30), validateValue: static (_, value) => ValidLength(value, false));
    public GridLength MinWidth { get => GetValue(MinWidthProperty); set => SetValue(MinWidthProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, ListSortDirection?> SortDirectionProperty = BindableProperty<DrawingTreeDataGridColumn, ListSortDirection?>.Create(nameof(SortDirection), null);
    public ListSortDirection? SortDirection { get => GetValue(SortDirectionProperty); set => SetValue(SortDirectionProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, object?> TagProperty = BindableProperty<DrawingTreeDataGridColumn, object?>.Create(nameof(Tag), null);
    public object? Tag { get => GetValue(TagProperty); set => SetValue(TagProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, HorizontalAlignment> HorizontalContentAlignmentProperty = BindableProperty<DrawingTreeDataGridColumn, HorizontalAlignment>.Create(nameof(HorizontalContentAlignment), HorizontalAlignment.Stretch);
    public HorizontalAlignment HorizontalContentAlignment { get => GetValue(HorizontalContentAlignmentProperty); set => SetValue(HorizontalContentAlignmentProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, VerticalAlignment> VerticalContentAlignmentProperty = BindableProperty<DrawingTreeDataGridColumn, VerticalAlignment>.Create(nameof(VerticalContentAlignment), VerticalAlignment.Center);
    public VerticalAlignment VerticalContentAlignment { get => GetValue(VerticalContentAlignmentProperty); set => SetValue(VerticalContentAlignmentProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridColumn, GridLength> WidthProperty = BindableProperty<DrawingTreeDataGridColumn, GridLength>.Create(nameof(Width), GridLength.Auto, validateValue: static (_, value) => ValidLength(value, true));
    public GridLength Width { get => GetValue(WidthProperty); set => SetValue(WidthProperty, value); }

    private static bool ValidLength(GridLength value, bool allowStar) => !double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value >= 0 && (!value.IsStar || allowStar && value.Value > 0);
    public virtual DrawingTreeDataGridCellRenderer? CellRenderer => null;
    internal virtual DrawingTreeDataGridColumn ValueColumn => this;
    internal virtual DrawingTreeDataGridBinding? ValueBinding => null;

    internal object? Read(object? item)
    {
        var value = ValueBinding?.Read(item);
        return ReferenceEquals(value, DrawingTreeDataGridBinding.UnsetValue) ? null : value;
    }

    internal virtual bool CanEdit => false;
}

public abstract class DrawingTreeDataGridBoundColumn : DrawingTreeDataGridColumn
{
    public static readonly BindableProperty<DrawingTreeDataGridBoundColumn, DrawingTreeDataGridBinding?> BindingProperty = BindableProperty<DrawingTreeDataGridBoundColumn, DrawingTreeDataGridBinding?>.Create(nameof(Binding), null);
    public DrawingTreeDataGridBinding? Binding { get => GetValue(BindingProperty); set => SetValue(BindingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridBoundColumn, bool> IsReadOnlyProperty = BindableProperty<DrawingTreeDataGridBoundColumn, bool>.Create(nameof(IsReadOnly), false);
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    internal override DrawingTreeDataGridBinding? ValueBinding => Binding;
    internal override bool CanEdit => !IsReadOnly && Binding is { CanWrite: true };
}

public class DrawingTreeDataGridTextColumn : DrawingTreeDataGridBoundColumn
{
    public override DrawingTreeDataGridCellRenderer? CellRenderer => UseDrawnCells ? DrawingTreeDataGridTextCellRenderer.Instance : null;

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, bool> IsTextSearchEnabledProperty = BindableProperty<DrawingTreeDataGridTextColumn, bool>.Create(nameof(IsTextSearchEnabled), true);
    public bool IsTextSearchEnabled { get => GetValue(IsTextSearchEnabledProperty); set => SetValue(IsTextSearchEnabledProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutAlignment> TextAlignmentProperty = BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Start);
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutTrimming> TextTrimmingProperty = BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutTrimming>.Create(nameof(TextTrimming), TextLayoutTrimming.CharacterEllipsis);
    public TextLayoutTrimming TextTrimming { get => GetValue(TextTrimmingProperty); set => SetValue(TextTrimmingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutWrapping> TextWrappingProperty = BindableProperty<DrawingTreeDataGridTextColumn, TextLayoutWrapping>.Create(nameof(TextWrapping), TextLayoutWrapping.NoWrap);
    public TextLayoutWrapping TextWrapping { get => GetValue(TextWrappingProperty); set => SetValue(TextWrappingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, bool> UseDrawnCellsProperty = BindableProperty<DrawingTreeDataGridTextColumn, bool>.Create(nameof(UseDrawnCells), false);
    public bool UseDrawnCells { get => GetValue(UseDrawnCellsProperty); set => SetValue(UseDrawnCellsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, string?> StringFormatProperty = BindableProperty<DrawingTreeDataGridTextColumn, string?>.Create(nameof(StringFormat), null);
    public string? StringFormat { get => GetValue(StringFormatProperty); set => SetValue(StringFormatProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextColumn, CultureInfo> CultureProperty = BindableProperty<DrawingTreeDataGridTextColumn, CultureInfo>.Create(nameof(Culture), CultureInfo.CurrentCulture);
    public CultureInfo Culture { get => GetValue(CultureProperty); set => SetValue(CultureProperty, value); }
}

public class DrawingTreeDataGridCheckBoxColumn : DrawingTreeDataGridBoundColumn
{
    public static readonly BindableProperty<DrawingTreeDataGridCheckBoxColumn, bool> IsThreeStateProperty = BindableProperty<DrawingTreeDataGridCheckBoxColumn, bool>.Create(nameof(IsThreeState), false);
    public bool IsThreeState { get => GetValue(IsThreeStateProperty); set => SetValue(IsThreeStateProperty, value); }
}

public class DrawingTreeDataGridTemplateColumn : DrawingTreeDataGridColumn
{
    public static readonly BindableProperty<DrawingTreeDataGridTemplateColumn, IDrawingDataTemplate?> CellTemplateProperty = BindableProperty<DrawingTreeDataGridTemplateColumn, IDrawingDataTemplate?>.Create(nameof(CellTemplate), null);
    public IDrawingDataTemplate? CellTemplate { get => GetValue(CellTemplateProperty); set => SetValue(CellTemplateProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTemplateColumn, IDrawingDataTemplate?> CellEditingTemplateProperty = BindableProperty<DrawingTreeDataGridTemplateColumn, IDrawingDataTemplate?>.Create(nameof(CellEditingTemplate), null);
    public IDrawingDataTemplate? CellEditingTemplate { get => GetValue(CellEditingTemplateProperty); set => SetValue(CellEditingTemplateProperty, value); }

    public DrawingTreeDataGridTemplateColumn()
    {
    }

    public DrawingTreeDataGridTemplateColumn(object cellTemplateResourceKey, object? cellEditingTemplateResourceKey = null)
    {
        CellTemplateResourceKey = cellTemplateResourceKey ?? throw new ArgumentNullException(nameof(cellTemplateResourceKey));
        CellEditingTemplateResourceKey = cellEditingTemplateResourceKey;
    }

    public object? CellTemplateResourceKey { get; }
    public object? CellEditingTemplateResourceKey { get; }
    public DrawingTreeDataGridBinding? TextSearchBinding { get; set; }
    internal override bool CanEdit => CellEditingTemplate is not null || CellEditingTemplateResourceKey is not null;
}

[MicroSugar.Mxui.Markup.ContentProperty(nameof(Inner))]
public class DrawingTreeDataGridHierarchicalExpanderColumn : DrawingTreeDataGridColumn
{
    internal bool InnerLocked;
    public static readonly BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?> ChildrenBindingProperty = BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?>.Create(nameof(ChildrenBinding), null);
    public DrawingTreeDataGridBinding? ChildrenBinding { get => GetValue(ChildrenBindingProperty); set => SetValue(ChildrenBindingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?> HasChildrenBindingProperty = BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?>.Create(nameof(HasChildrenBinding), null);
    public DrawingTreeDataGridBinding? HasChildrenBinding { get => GetValue(HasChildrenBindingProperty); set => SetValue(HasChildrenBindingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?> IsExpandedBindingProperty = BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridBinding?>.Create(nameof(IsExpandedBinding), null);
    public DrawingTreeDataGridBinding? IsExpandedBinding { get => GetValue(IsExpandedBindingProperty); set => SetValue(IsExpandedBindingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridColumn?> InnerProperty = BindableProperty<DrawingTreeDataGridHierarchicalExpanderColumn, DrawingTreeDataGridColumn?>.Create(nameof(Inner), null, validateValue: static (column, value) => !column.InnerLocked || ReferenceEquals(column.Inner, value));
    public DrawingTreeDataGridColumn? Inner { get => GetValue(InnerProperty); set => SetValue(InnerProperty, value); }

    public IEnumerable? GetChildModels(object? model) => ChildrenBinding?.Read(model) as IEnumerable;
    public bool GetModelIsExpanded(object? model) => IsExpandedBinding?.Read(model)is true;
    public bool HasChildren(object? model)
    {
        if (HasChildrenBinding?.Read(model)is bool value)
            return value;
        var children = GetChildModels(model);
        return children is ICollection collection ? collection.Count > 0 : children?.GetEnumerator()is { } enumerator && Any(enumerator);
    }

    private static bool Any(IEnumerator enumerator)
    {
        try
        {
            return enumerator.MoveNext();
        }
        finally
        {
            (enumerator as IDisposable)?.Dispose();
        }
    }

    internal override DrawingTreeDataGridColumn ValueColumn => Inner?.ValueColumn ?? this;
    internal override DrawingTreeDataGridBinding? ValueBinding => Inner?.ValueBinding;
    internal override bool CanEdit => Inner?.CanEdit == true;
}

public class DrawingTreeDataGridRowHeaderColumn : DrawingTreeDataGridColumn
{
    static DrawingTreeDataGridRowHeaderColumn()
    {
        CanUserReorderProperty.OverrideMetadata<DrawingTreeDataGridRowHeaderColumn, bool?>(false);
        CanUserResizeProperty.OverrideMetadata<DrawingTreeDataGridRowHeaderColumn, bool?>(false);
        CanUserSortProperty.OverrideMetadata<DrawingTreeDataGridRowHeaderColumn, bool?>(false);
        WidthProperty.OverrideMetadata<DrawingTreeDataGridRowHeaderColumn, GridLength>(new GridLength(50));
    }
}

/// <summary>Exclusive column declarations, transactional validation and precise collection changes.</summary>
public sealed class DrawingTreeDataGridColumns : ObservableCollection<DrawingTreeDataGridColumn>
{
    public new event PropertyChangedEventHandler? PropertyChanged { add => base.PropertyChanged += value; remove => base.PropertyChanged -= value; }

    internal Action<IReadOnlyList<DrawingTreeDataGridColumn>>? Validate;
    private int _notifying;
    private void Check(IReadOnlyList<DrawingTreeDataGridColumn> proposed)
    {
        if (_notifying != 0)
            throw new InvalidOperationException("Columns cannot change during their own notification.");
        var seen = new HashSet<DrawingTreeDataGridColumn>();
        var expanders = 0;
        foreach (var column in proposed)
        {
            if (column is null || !seen.Add(column))
                throw new ArgumentException("Column instances must be non-null and unique.");
            if (column is DrawingTreeDataGridHierarchicalExpanderColumn expander)
            {
                expanders++;
                if (expander.Inner is null || ReferenceEquals(expander.Inner, expander) || expander.Inner is DrawingTreeDataGridHierarchicalExpanderColumn)
                    throw new ArgumentException("An expander requires one non-expander inner column.");
            }
        }

        if (expanders > 1)
            throw new ArgumentException("Only one hierarchical expander column is allowed.");
        Validate?.Invoke(proposed);
    }

    protected override void InsertItem(int index, DrawingTreeDataGridColumn item)
    {
        var next = this.ToList();
        next.Insert(index, item);
        Check(next);
        base.InsertItem(index, item);
    }

    protected override void SetItem(int index, DrawingTreeDataGridColumn item)
    {
        var next = this.ToList();
        next[index] = item;
        Check(next);
        base.SetItem(index, item);
    }

    protected override void RemoveItem(int index)
    {
        var next = this.ToList();
        next.RemoveAt(index);
        Check(next);
        base.RemoveItem(index);
    }

    protected override void ClearItems()
    {
        Check(Array.Empty<DrawingTreeDataGridColumn>());
        base.ClearItems();
    }

    protected override void MoveItem(int oldIndex, int newIndex)
    {
        var next = this.ToList();
        var item = next[oldIndex];
        next.RemoveAt(oldIndex);
        next.Insert(newIndex, item);
        Check(next);
        base.MoveItem(oldIndex, newIndex);
    }

    protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
    {
        _notifying++;
        try
        {
            base.OnCollectionChanged(e);
        }
        finally
        {
            _notifying--;
        }
    }

    public void AddRange(IEnumerable<DrawingTreeDataGridColumn> columns)
    {
        if (columns is null)
            throw new ArgumentNullException(nameof(columns));
        var values = columns.ToArray();
        Check(this.Concat(values).ToArray());
        foreach (var value in values)
            Add(value);
    }
}

public abstract class DrawingTreeDataGridCellRenderer
{
    public abstract Size MeasureContent(DrawingControl owner, object? value, Size constraint);
    public abstract void RenderContent(DrawingControl owner, IDrawingContext context, object? value, Rect bounds, bool selected);
    public abstract DrawingControl CreateEditControl(object? value);
    public abstract void CommitEdit(DrawingControl editor);
}
