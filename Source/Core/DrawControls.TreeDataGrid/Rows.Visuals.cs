using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
[DrawingTemplateContract]
[DrawingTemplatePart("PART_CellsPresenter", typeof(DrawingTreeDataGridCellsPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingPseudoClasses("selected", "expanded", "leaf")]
public partial class DrawingTreeDataGridRow : DrawingTemplatedControl
{
    static DrawingTreeDataGridRow()
    {
        FocusableProperty.OverrideMetadata<DrawingTreeDataGridRow, bool>(true);
        IsTabStopProperty.OverrideMetadata<DrawingTreeDataGridRow, bool>(false);
    }

    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[] { DrawingTemplatePart.Create<DrawingTreeDataGridCellsPresenter>("PART_CellsPresenter", DrawingTemplatePartRequirement.Required) });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
    protected override bool DrawOwnBackground => false;

    private static readonly BindablePropertyKey<DrawingTreeDataGridRow, bool> IsSelectedKey = BindableProperty<DrawingTreeDataGridRow, bool>.CreateReadOnly(nameof(IsSelected), false);
    public static readonly BindableProperty<DrawingTreeDataGridRow, bool> IsSelectedProperty = IsSelectedKey.BindableProperty;
    public bool IsSelected => GetValue(IsSelectedProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridRow, object?> ModelKey = BindableProperty<DrawingTreeDataGridRow, object?>.CreateReadOnly(nameof(Model), null);
    public static readonly BindableProperty<DrawingTreeDataGridRow, object?> ModelProperty = ModelKey.BindableProperty;
    public object? Model => GetValue(ModelProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridRow, int> RowIndexKey = BindableProperty<DrawingTreeDataGridRow, int>.CreateReadOnly(nameof(RowIndex), -1);
    public static readonly BindableProperty<DrawingTreeDataGridRow, int> RowIndexProperty = RowIndexKey.BindableProperty;
    public int RowIndex => GetValue(RowIndexProperty);
    internal DrawingTreeDataGrid? Owner { get; private set; }
    internal IDrawingTreeDataGridRowModel? RowModel { get; private set; }
    internal DrawingTreeDataGridSource? DataSource { get; private set; }

    private static readonly BindablePropertyKey<DrawingTreeDataGridRow, DrawingTreeDataGridColumns?> ColumnsKey = BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridColumns?>.CreateReadOnly(nameof(Columns), null);
    public static readonly BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridColumns?> ColumnsProperty = ColumnsKey.BindableProperty;
    public DrawingTreeDataGridColumns? Columns => GetValue(ColumnsProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridRow, DrawingTreeDataGridRows?> RowsKey = BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridRows?>.CreateReadOnly(nameof(Rows), null);
    public static readonly BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridRows?> RowsProperty = RowsKey.BindableProperty;
    public DrawingTreeDataGridRows? Rows => GetValue(RowsProperty);

    public static readonly BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridElementFactory> ElementFactoryProperty = BindableProperty<DrawingTreeDataGridRow, DrawingTreeDataGridElementFactory>.Create(nameof(ElementFactory), new DrawingTreeDataGridElementFactory(), validateValue: static (_, value) => value is not null);
    public DrawingTreeDataGridElementFactory ElementFactory { get => GetValue(ElementFactoryProperty); set => SetValue(ElementFactoryProperty, value); }

    private readonly object _ownerDefaults = new();
    public DrawingTreeDataGridCellsPresenter? CellsPresenter { get; private set; }

    public DrawingControl? TryGetCell(int columnIndex) => CellsPresenter?.TryGetElement(columnIndex);
    internal void Prepare(DrawingTreeDataGrid owner, IDrawingTreeDataGridRowModel row, int index)
    {
        Owner = owner;
        DataSource = owner.ActiveSource;
        RowModel = row;
        SetValueFromProvider(ElementFactoryProperty, owner.ElementFactory, BindableValuePriority.Localization, _ownerDefaults);
        SetValue(ColumnsKey, owner.Columns);
        SetValue(RowsKey, owner.Rows);
        SetValue(ModelKey, row.Model);
        SetValue(RowIndexKey, index);
        DataContext = row.Model;
        if (owner.RowTheme is { } theme)
            SetValueFromProvider(ThemeProperty, theme, BindableValuePriority.Localization, _ownerDefaults);
        else
            ClearValueFromProvider(ThemeProperty, _ownerDefaults);
        SynchronizeSelection();
        ApplyTemplate();
        CellsPresenter?.Attach(this);
        owner.Prepared(this);
    }

    internal void RefreshRow(IDrawingTreeDataGridRowModel row, int index)
    {
        DataSource = Owner?.ActiveSource;
        RowModel = row;
        SetValue(ColumnsKey, Owner?.Columns);
        SetValue(RowsKey, Owner?.Rows);
        SetValue(RowIndexKey, index);
        if (CellsPresenter is { } presenter)
        {
            foreach (var cell in presenter.GetRealizedElements().OfType<DrawingTreeDataGridCell>())
                cell.RefreshRow(row, index);
            presenter.Synchronize();
        }

        SynchronizeSelection();
        InvalidateVisual();
    }

    internal void SynchronizeSelection()
    {
        var selected = Owner?.Selection?.RowSelected(RowModel?.ModelIndexPath ?? default) == true;
        if (IsSelected != selected)
        {
            SetValue(IsSelectedKey, selected);
            InvalidateVisual();
        }

        CellsPresenter?.SynchronizeSelection();
    }

    private bool _clearing;
    internal void Clear(bool recycleViewportCells = false)
    {
        if (_clearing)
            return;
        _clearing = true;
        try
        {
            CancelPointerDrag();
            var owner = Owner;
            var cleanup = new TreeGridCleanup();
            if (owner is not null)
                cleanup.Run(() => owner.Clearing(this));
            Owner = null;
            DataSource = null;
            RowModel = null;
            cleanup.Run(() => CellsPresenter?.RecycleRealization(recycleViewportCells));
            if (!recycleViewportCells)
            {
                ClearValueFromProvider(ThemeProperty, _ownerDefaults);
                DataContext = null;
                SetValue(ColumnsKey, null);
                SetValue(RowsKey, null);
                SetValue(ModelKey, null);
                SetValue(RowIndexKey, -1);
                SetValue(IsSelectedKey, false);
            }
            cleanup.ThrowIfAny();
        }
        finally
        {
            _clearing = false;
        }
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        CellsPresenter = e.NameScope.Find<DrawingTreeDataGridCellsPresenter>("PART_CellsPresenter");
        CellsPresenter?.Attach(this);
    }

    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        if (Owner?.EditingCell?.Row?.ModelIndexPath == RowModel?.ModelIndexPath)
            Owner?.CancelEdit();
        CellsPresenter?.Detach();
        CellsPresenter = null;
        base.OnTemplateRemoving(e);
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates())
            yield return state;
        if (IsSelected)
            yield return "selected";
        if (RowModel is TreeGridRowModel row)
        {
            if (row.IsExpanded)
                yield return "expanded";
            if (!row.HasChildren)
                yield return "leaf";
        }
    }

    protected override void OnDispose()
    {
        try
        {
            Clear();
        }
        finally
        {
            base.OnDispose();
        }
    }
}

[DrawingPseudoClasses("sortascending", "sortdescending", "resizable")]
[DrawingTemplatePart("PART_ResizeThumb", typeof(DrawingThumb), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingTreeDataGridColumnHeader : DrawingButton, IDrawingSemanticTablePartElement
{
    private DrawingTreeDataGrid? _owner;
    private DrawingTreeDataGridColumn? _column;
    private static readonly IReadOnlyList<DrawingTemplatePart> HeaderParts = Array.AsReadOnly(new[] { DrawingTemplatePart.Create<DrawingContentPresenter>("PART_ContentPresenter", DrawingTemplatePartRequirement.Optional), DrawingTemplatePart.Create<DrawingThumb>("PART_ResizeThumb", DrawingTemplatePartRequirement.Optional) });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => HeaderParts;
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.ColumnHeader;
    public IDrawingSemanticTableElement? SemanticTable => _owner;
    public int SemanticRowIndex => -1;
    public int SemanticColumnIndex => ColumnIndex;
    public bool SemanticIsSelected => false;

    public bool SelectSemantic(bool selected, bool addToSelection = false) => selected && InvokeSemantic();
    private static readonly BindablePropertyKey<DrawingTreeDataGridColumnHeader, bool> CanUserReorderKey = BindableProperty<DrawingTreeDataGridColumnHeader, bool>.CreateReadOnly(nameof(CanUserReorder), false);
    public static readonly BindableProperty<DrawingTreeDataGridColumnHeader, bool> CanUserReorderProperty = CanUserReorderKey.BindableProperty;
    public bool CanUserReorder => GetValue(CanUserReorderProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridColumnHeader, bool> CanUserResizeKey = BindableProperty<DrawingTreeDataGridColumnHeader, bool>.CreateReadOnly(nameof(CanUserResize), false);
    public static readonly BindableProperty<DrawingTreeDataGridColumnHeader, bool> CanUserResizeProperty = CanUserResizeKey.BindableProperty;
    public bool CanUserResize => GetValue(CanUserResizeProperty);
    public int ColumnIndex { get; private set; } = -1;

    public static readonly BindableProperty<DrawingTreeDataGridColumnHeader, object?> HeaderProperty = BindableProperty<DrawingTreeDataGridColumnHeader, object?>.Create(nameof(Header), null);
    public object? Header { get => GetValue(HeaderProperty); set => SetValue(HeaderProperty, value); }

    private static readonly BindablePropertyKey<DrawingTreeDataGridColumnHeader, ListSortDirection?> SortDirectionKey = BindableProperty<DrawingTreeDataGridColumnHeader, ListSortDirection?>.CreateReadOnly(nameof(SortDirection), null);
    public static readonly BindableProperty<DrawingTreeDataGridColumnHeader, ListSortDirection?> SortDirectionProperty = SortDirectionKey.BindableProperty;
    public ListSortDirection? SortDirection => GetValue(SortDirectionProperty);

    private readonly object _ownerDefaults = new();
    public DrawingTreeDataGridColumnHeader()
    {
        InitializeHeaderDrag();
        Click += (_, _) =>
        {
            if (_column is not null)
                _owner?.CycleSort(_column);
        };
    }

    internal void Prepare(DrawingTreeDataGrid owner, DrawingTreeDataGridColumn column, int index)
    {
        if (!ReferenceEquals(_column, column))
            CancelHeaderDrag();
        _owner = owner;
        _column = column;
        ColumnIndex = index;
        SetValue(CanUserReorderKey, column.CanUserReorder ?? owner.EffectiveCanReorder);
        SetValue(CanUserResizeKey, column.CanUserResize ?? owner.EffectiveCanResize);
        SetValue(SortDirectionKey, column.SortDirection);
        SetValueFromProvider(HeaderProperty, column.Header, BindableValuePriority.Localization, _ownerDefaults);
        SetValueFromProvider(ContentProperty, Header, BindableValuePriority.Localization, _ownerDefaults);
        DataContext = column;
        if (owner.ColumnHeaderTheme is { } theme)
            SetValueFromProvider(ThemeProperty, theme, BindableValuePriority.Localization, _ownerDefaults);
        else
            ClearValueFromProvider(ThemeProperty, _ownerDefaults);
        InvalidateVisual();
    }

    internal void Clear()
    {
        CancelHeaderDrag();
        _owner = null;
        _column = null;
        ColumnIndex = -1;
        SetValue(CanUserReorderKey, false);
        SetValue(CanUserResizeKey, false);
        SetValue(SortDirectionKey, null);
        ClearValueFromProvider(HeaderProperty, _ownerDefaults);
        ClearValueFromProvider(ContentProperty, _ownerDefaults);
        ClearValueFromProvider(ThemeProperty, _ownerDefaults);
        DataContext = null;
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<DrawingThumb>("PART_ResizeThumb")is { } thumb)
        {
            EventHandler<DragDeltaEventArgs> changed = (_, args) =>
            {
                if (CanUserResize && _column is not null)
                    _owner?.ResizeColumn(_column, _column.ActualWidth + args.HorizontalChange);
            };
            thumb.DragDelta += changed;
            RegisterTemplateCleanup(new TreeGridLease(() => thumb.DragDelta -= changed));
        }
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates())
            yield return state;
        if (SortDirection == ListSortDirection.Ascending)
            yield return "sortascending";
        if (SortDirection == ListSortDirection.Descending)
            yield return "sortdescending";
        if (CanUserResize)
            yield return "resizable";
    }

    protected override void OnDispose()
    {
        Clear();
        base.OnDispose();
    }
}

/// <summary>Statically typed factory for behavioral containers. Themes supply their complete visuals.</summary>
public class DrawingTreeDataGridElementFactory
{
    // Only the built-in factory has a statically known result. Overrides keep their
    // existing creation contract, including constructors with per-column state.
    internal Type? GetKnownCellType(DrawingTreeDataGridColumn column) => GetType() != typeof(DrawingTreeDataGridElementFactory) ? null : column switch
    {
        DrawingTreeDataGridHierarchicalExpanderColumn => typeof(DrawingTreeDataGridExpanderCell),
        DrawingTreeDataGridCheckBoxColumn => typeof(DrawingTreeDataGridCheckBoxCell),
        DrawingTreeDataGridTemplateColumn => typeof(DrawingTreeDataGridTemplateCell),
        DrawingTreeDataGridRowHeaderColumn => typeof(DrawingTreeDataGridRowHeaderCell),
        _ => typeof(DrawingTreeDataGridTextCell)
    };
    public virtual DrawingTreeDataGridRow CreateRow() => new();
    public virtual DrawingTreeDataGridColumnHeader CreateColumnHeader() => new();
    public virtual DrawingTreeDataGridCell CreateCell(DrawingTreeDataGridColumn column) => column switch
    {
        DrawingTreeDataGridHierarchicalExpanderColumn => new DrawingTreeDataGridExpanderCell(),
        DrawingTreeDataGridCheckBoxColumn => new DrawingTreeDataGridCheckBoxCell(),
        DrawingTreeDataGridTemplateColumn => new DrawingTreeDataGridTemplateCell(),
        DrawingTreeDataGridRowHeaderColumn => new DrawingTreeDataGridRowHeaderCell(),
        _ => new DrawingTreeDataGridTextCell()};
}
