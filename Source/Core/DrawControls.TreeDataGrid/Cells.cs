using System.ComponentModel;
using System.Globalization;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>A styleable occurrence. No brushes, geometry, editor chrome or drawing primitives are imposed here.</summary>
[DrawingPseudoClasses("selected", "editing", "invalid", "expanded", "leaf", "readonly")]
public partial class DrawingTreeDataGridCell : DrawingContentControl
{
    static DrawingTreeDataGridCell() => FocusableProperty.OverrideMetadata<DrawingTreeDataGridCell, bool>(true);
    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, bool> IsEditingKey = BindableProperty<DrawingTreeDataGridCell, bool>.CreateReadOnly(nameof(IsEditing), false);
    public static readonly BindableProperty<DrawingTreeDataGridCell, bool> IsEditingProperty = IsEditingKey.BindableProperty;
    public bool IsEditing => GetValue(IsEditingProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, bool> IsSelectedKey = BindableProperty<DrawingTreeDataGridCell, bool>.CreateReadOnly(nameof(IsSelected), false);
    public static readonly BindableProperty<DrawingTreeDataGridCell, bool> IsSelectedProperty = IsSelectedKey.BindableProperty;
    public bool IsSelected => GetValue(IsSelectedProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, bool> IsEffectivelySelectedKey = BindableProperty<DrawingTreeDataGridCell, bool>.CreateReadOnly(nameof(IsEffectivelySelected), false);
    public static readonly BindableProperty<DrawingTreeDataGridCell, bool> IsEffectivelySelectedProperty = IsEffectivelySelectedKey.BindableProperty;
    public bool IsEffectivelySelected => GetValue(IsEffectivelySelectedProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, string?> ValidationErrorKey = BindableProperty<DrawingTreeDataGridCell, string?>.CreateReadOnly(nameof(ValidationError), null);
    public static readonly BindableProperty<DrawingTreeDataGridCell, string?> ValidationErrorProperty = ValidationErrorKey.BindableProperty;
    public string? ValidationError => GetValue(ValidationErrorProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, IDrawingTreeDataGridCellModel?> ModelKey = BindableProperty<DrawingTreeDataGridCell, IDrawingTreeDataGridCellModel?>.CreateReadOnly(nameof(Model), null);
    public static readonly BindableProperty<DrawingTreeDataGridCell, IDrawingTreeDataGridCellModel?> ModelProperty = ModelKey.BindableProperty;
    public IDrawingTreeDataGridCellModel? Model => GetValue(ModelProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, int> RowIndexKey = BindableProperty<DrawingTreeDataGridCell, int>.CreateReadOnly(nameof(RowIndex), -1);
    public static readonly BindableProperty<DrawingTreeDataGridCell, int> RowIndexProperty = RowIndexKey.BindableProperty;
    public int RowIndex => GetValue(RowIndexProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, int> ColumnIndexKey = BindableProperty<DrawingTreeDataGridCell, int>.CreateReadOnly(nameof(ColumnIndex), -1);
    public static readonly BindableProperty<DrawingTreeDataGridCell, int> ColumnIndexProperty = ColumnIndexKey.BindableProperty;
    public int ColumnIndex => GetValue(ColumnIndexProperty);

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, DrawingTreeDataGridGridLinesVisibility> GridLinesVisibilityKey = BindableProperty<DrawingTreeDataGridCell, DrawingTreeDataGridGridLinesVisibility>.CreateReadOnly(nameof(GridLinesVisibility), DrawingTreeDataGridGridLinesVisibility.None);
    public static readonly BindableProperty<DrawingTreeDataGridCell, DrawingTreeDataGridGridLinesVisibility> GridLinesVisibilityProperty = GridLinesVisibilityKey.BindableProperty;
    public DrawingTreeDataGridGridLinesVisibility GridLinesVisibility => GetValue(GridLinesVisibilityProperty);

    public static readonly BindableProperty<DrawingTreeDataGridCell, string> EditTextProperty = BindableProperty<DrawingTreeDataGridCell, string>.Create(nameof(EditText), string.Empty, defaultBindingMode: BindingMode.TwoWay);
    public string EditText { get => GetValue(EditTextProperty); set => SetValue(EditTextProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCell, IDrawingDataTemplate?> DisplayTemplateProperty = BindableProperty<DrawingTreeDataGridCell, IDrawingDataTemplate?>.Create(nameof(DisplayTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? DisplayTemplate { get => GetValue(DisplayTemplateProperty); set => SetValue(DisplayTemplateProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCell, IDrawingDataTemplate?> EditingTemplateProperty = BindableProperty<DrawingTreeDataGridCell, IDrawingDataTemplate?>.Create(nameof(EditingTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? EditingTemplate { get => GetValue(EditingTemplateProperty); set => SetValue(EditingTemplateProperty, value); }
    internal DrawingTreeDataGrid? Owner { get; private set; }
    internal DrawingTreeDataGridColumn? Column { get; private set; }
    internal IDrawingTreeDataGridRowModel? Row { get; private set; }

    private static readonly BindablePropertyKey<DrawingTreeDataGridCell, DrawingControl?> EditingControlKey = BindableProperty<DrawingTreeDataGridCell, DrawingControl?>.CreateReadOnly(nameof(EditingControl), null);
    public static readonly BindableProperty<DrawingTreeDataGridCell, DrawingControl?> EditingControlProperty = EditingControlKey.BindableProperty;
    public DrawingControl? EditingControl => GetValue(EditingControlProperty);

    internal void SetEditingControl(DrawingControl? value) => SetValue(EditingControlKey, value);
    private IDisposable? _observation;
    private bool _clearing;
    public ICommand BeginEditCommand => Owner?.BeginEditCommand ?? DisabledCommand;
    public ICommand CommitEditCommand => Owner?.CommitEditCommand ?? DisabledCommand;
    public ICommand CancelEditCommand => Owner?.CancelEditCommand ?? DisabledCommand;
    public DrawingTreeDataGridCellIndex Index => new(ColumnIndex, Row?.ModelIndexPath ?? default);
    internal static ICommand DisabledCommand { get; } = new TreeGridCommand(_ =>
    {
    }, _ => false);
    public DrawingTreeDataGridCellContext PresentationContext { get; }

    public DrawingTreeDataGridCell()
    {
        PresentationContext = new(this);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (Owner is not { } owner || Row is null || !IsInputEnabled || !DrawingInputOwnership.BelongsTo(args.OriginalSource, this))
                return;
            if (args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left)
                return;
            var selected = IsEffectivelySelected;
            if (owner.Selection is IDrawingTreeDataGridSelectionInteraction interaction)
                interaction.OnPointerPressed(owner, args);
            if (owner.Selection?.CellSelected(ColumnIndex, Row.ModelIndexPath) == true)
            {
                owner.Focus();
                owner.CellPressed(this, args.Pointer, selected);
            }
        }, handledEventsToo: true);
    }

    internal virtual void Prepare(DrawingTreeDataGrid owner, DrawingTreeDataGridColumn column, IDrawingTreeDataGridRowModel row, int columnIndex, int rowIndex, bool alreadyCleared = false)
    {
        if (!alreadyCleared)
            Clear();
        Owner = owner;
        Column = column;
        Row = row;
        SetValue(GridLinesVisibilityKey, owner.GridLinesVisibility);
        SetValue(ColumnIndexKey, columnIndex);
        SetValue(RowIndexKey, rowIndex);
        SetValue(ModelKey, new CellModel(column, row));
        DataContext = row.Model;
        if (owner.CellTheme is { } theme)
            SetValueFromProvider(ThemeProperty, theme, BindableValuePriority.Localization, _columnDefaults);
        else
            ClearValueFromProvider(ThemeProperty, _columnDefaults);
        if (column.ValueBinding is { } binding)
        {
            var weak = new WeakReference<DrawingTreeDataGridCell>(this);
            var path = row.ModelIndexPath;
            var source = owner.ActiveSource;
            _observation = binding.Observe(row.Model, () =>
            {
                if (weak.TryGetTarget(out var cell) && ReferenceEquals(cell.Owner, owner) && cell.Row?.ModelIndexPath == path && ReferenceEquals(owner.ActiveSource, source))
                {
                    cell.RefreshValue();
                    owner.ValueChanged(cell);
                }
            });
        }

        RefreshPreparedValue(alreadyCleared);
        SynchronizeSelection();
        owner.Prepared(this);
    }

    internal virtual void Clear() => ClearCore(retainContent: false);

    internal virtual void ClearForViewportReuse()
    {
        var type = GetType();
        if (type == typeof(DrawingTreeDataGridTextCell) || type == typeof(DrawingTreeDataGridCheckBoxCell) ||
            type == typeof(DrawingTreeDataGridTemplateCell) || type == typeof(DrawingTreeDataGridRowHeaderCell))
            ClearCore(retainContent: true);
        else
            Clear();
    }

    private protected void ClearCore(bool retainContent)
    {
        if (_clearing)
            return;
        _clearing = true;
        try
        {
            var owner = Owner;
            var observation = _observation;
            _observation = null;
            var cleanup = new TreeGridCleanup();
            if (owner is not null)
                cleanup.Run(() => owner.Clearing(this));
            Owner = null;
            Column = null;
            Row = null;
            cleanup.Dispose(observation);
            // A mounted slot is either prepared for its replacement row or fully
            // cleared before retirement. Avoid publishing empty data between rows.
            if (!retainContent || IsDisposed || cleanup.HasErrors)
            {
                DataContext = null;
                ClearDisplayContent();
                ClearValueFromProvider(EditingTemplateProperty, _columnDefaults);
                ClearValueFromProvider(ThemeProperty, _columnDefaults);
                SetValue(ModelKey, null);
                SetValue(ColumnIndexKey, -1);
                SetValue(RowIndexKey, -1);
            }
            SetViewportClip(null);
            if (IsEditing || EditText.Length != 0)
                SetEditing(false);
            if (ValidationError is not null)
                SetError(null);
            SetValue(IsSelectedKey, false);
            SetValue(IsEffectivelySelectedKey, false);
            cleanup.ThrowIfAny();
        }
        finally
        {
            _clearing = false;
        }
    }

    private protected virtual void ClearDisplayContent()
    {
        Content = null;
        ClearValueFromProvider(ContentTemplateProperty, _columnDefaults);
    }

    internal virtual void Reindex(int index)
    {
        SetValue(ColumnIndexKey, index);
        SynchronizeSelection();
    }

    internal virtual void RefreshRow(IDrawingTreeDataGridRowModel row, int index)
    {
        Row = row;
        SetValue(RowIndexKey, index);
        SetValue(GridLinesVisibilityKey, Owner?.GridLinesVisibility ?? DrawingTreeDataGridGridLinesVisibility.None);
        RefreshValue();
    }

    protected readonly object _columnDefaults = new();
    private protected virtual void RefreshPreparedValue(bool reusingSlot) => RefreshValue();

    internal virtual void RefreshValue()
    {
        ApplyColumnDefaults();
        Content = Column?.Read(Row?.Model);
    }

    protected void ApplyColumnDefaults()
    {
        if (Column is not { } column)
            return;
        SetValueFromProvider(HorizontalContentAlignmentProperty, column.HorizontalContentAlignment, BindableValuePriority.Localization, _columnDefaults);
        SetValueFromProvider(VerticalContentAlignmentProperty, column.VerticalContentAlignment, BindableValuePriority.Localization, _columnDefaults);
    }

    internal virtual void SetGridLines(DrawingTreeDataGridGridLinesVisibility value) => SetValue(GridLinesVisibilityKey, value);
    internal void SynchronizeSelection()
    {
        var selected = Owner?.Selection?.CellSelected(ColumnIndex, Row?.ModelIndexPath ?? default) == true;
        if (IsSelected == selected && IsEffectivelySelected == selected)
            return;
        SetValue(IsSelectedKey, selected);
        SetValue(IsEffectivelySelectedKey, selected);
        InvalidateVisual();
    }

    internal void SetEditing(bool value)
    {
        SetValue(IsEditingKey, value);
        if (!value)
            EditText = string.Empty;
        InvalidateVisual();
    }

    internal void SetError(string? value)
    {
        SetValue(ValidationErrorKey, value);
        InvalidateVisual();
    }

    internal virtual void FocusEditor()
    {
        ApplyTemplate();
        if (FindEditor(this)is { } editor)
            editor.Focus();
        else
            FirstFocusable(EditingControl ?? TemplateRoot)?.Focus();
    }

    private static IDrawingElement? FirstFocusable(IDrawingElement? root)
    {
        if (root is null)
            return null;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                if (FirstFocusable(child)is { } result)
                    return result;
        return root.Focusable && root.IsInputEnabled && root.IsVisible ? root : null;
    }

    internal static IDrawingTextEditorPart? FindEditor(IDrawingElement root)
    {
        if (root is IDrawingTextEditorPart editor)
            return editor;
        if (root is IDrawingContainer container)
            foreach (var child in container.Children)
                if (FindEditor(child)is { } found)
                    return found;
        return null;
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates())
            yield return state;
        if (IsEffectivelySelected)
            yield return "selected";
        if (IsEditing)
            yield return "editing";
        if (ValidationError is not null)
            yield return "invalid";
        if (Column?.CanEdit != true)
            yield return "readonly";
    }

    protected override void OnDispose()
    {
        try
        {
            Clear();
            PresentationContext.Dispose();
        }
        finally
        {
            base.OnDispose();
        }
    }

    private sealed class CellModel(DrawingTreeDataGridColumn column, IDrawingTreeDataGridRowModel row) : IDrawingTreeDataGridCellModel
    {
        public bool CanEdit => column.CanEdit;
        public DrawingTreeDataGridBeginEditGestures EditGestures => column.BeginEditGestures;
        public object? Value => column.Read(row.Model);
        public HorizontalAlignment HorizontalContentAlignment => column.HorizontalContentAlignment;
        public VerticalAlignment VerticalContentAlignment => column.VerticalContentAlignment;
    }
}

public class DrawingTreeDataGridTextCell : DrawingTreeDataGridCell
{
    public static readonly BindableProperty<DrawingTreeDataGridTextCell, string> ValueProperty = BindableProperty<DrawingTreeDataGridTextCell, string>.Create(nameof(Value), string.Empty);
    public string Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextCell, TextLayoutAlignment> TextAlignmentProperty = BindableProperty<DrawingTreeDataGridTextCell, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Start);
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextCell, TextLayoutTrimming> TextTrimmingProperty = BindableProperty<DrawingTreeDataGridTextCell, TextLayoutTrimming>.Create(nameof(TextTrimming), TextLayoutTrimming.None);
    public TextLayoutTrimming TextTrimming { get => GetValue(TextTrimmingProperty); set => SetValue(TextTrimmingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridTextCell, TextLayoutWrapping> TextWrappingProperty = BindableProperty<DrawingTreeDataGridTextCell, TextLayoutWrapping>.Create(nameof(TextWrapping), TextLayoutWrapping.NoWrap);
    public TextLayoutWrapping TextWrapping { get => GetValue(TextWrappingProperty); set => SetValue(TextWrappingProperty, value); }

    internal override void RefreshValue()
    {
        var column = Column?.ValueColumn as DrawingTreeDataGridTextColumn;
        var value = Column?.Read(Row?.Model);
        ApplyColumnDefaults();
        Value = column?.StringFormat is { } format ? string.Format(column.Culture, format, value) : Convert.ToString(value, column?.Culture ?? CultureInfo.CurrentCulture) ?? string.Empty;
        Content = Value;
        if (column is not null)
        {
            SetValueFromProvider(TextAlignmentProperty, column.TextAlignment, BindableValuePriority.Localization, _columnDefaults);
            SetValueFromProvider(TextTrimmingProperty, column.TextTrimming, BindableValuePriority.Localization, _columnDefaults);
            SetValueFromProvider(TextWrappingProperty, column.TextWrapping, BindableValuePriority.Localization, _columnDefaults);
        }
    }
}

public class DrawingTreeDataGridCheckBoxCell : DrawingTreeDataGridCell
{
    private bool _updating;
    public static readonly BindableProperty<DrawingTreeDataGridCheckBoxCell, bool?> ValueProperty = BindableProperty<DrawingTreeDataGridCheckBoxCell, bool?>.Create(nameof(Value), null, propertyChanged: static (cell, oldValue, value) => cell.WriteValue(oldValue, value), defaultBindingMode: BindingMode.TwoWay);
    public bool? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCheckBoxCell, bool> IsReadOnlyProperty = BindableProperty<DrawingTreeDataGridCheckBoxCell, bool>.Create(nameof(IsReadOnly), false);
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridCheckBoxCell, bool> IsThreeStateProperty = BindableProperty<DrawingTreeDataGridCheckBoxCell, bool>.Create(nameof(IsThreeState), false);
    public bool IsThreeState { get => GetValue(IsThreeStateProperty); set => SetValue(IsThreeStateProperty, value); }
    public ICommand ToggleCommand { get; }

    public DrawingTreeDataGridCheckBoxCell() => ToggleCommand = new TreeGridCommand(_ => Value = Value == false ? true : Value == true && IsThreeState ? null : false, _ => IsInputEnabled && !IsReadOnly && Column?.CanEdit == true);
    private void WriteValue(bool? previous, bool? value)
    {
        if (_updating || Column is null || Row is null)
            return;
        if (IsReadOnly || !Column.CanEdit)
        {
            _updating = true;
            try
            {
                Value = previous;
            }
            finally
            {
                _updating = false;
            }

            return;
        }

        try
        {
            Column.ValueBinding!.Write(Row.Model, value);
            SetError(null);
        }
        catch (Exception error)
        {
            _updating = true;
            try
            {
                Value = previous;
            }
            finally
            {
                _updating = false;
            }

            SetError(error.Message);
        }
    }

    internal override void RefreshValue()
    {
        ApplyColumnDefaults();
        _updating = true;
        try
        {
            Value = Column?.Read(Row?.Model) as bool? ;
            IsReadOnly = Column?.CanEdit != true;
            IsThreeState = (Column?.ValueColumn as DrawingTreeDataGridCheckBoxColumn)?.IsThreeState == true;
        }
        finally
        {
            _updating = false;
        }
    }
}

public class DrawingTreeDataGridTemplateCell : DrawingTreeDataGridCell
{
    private int _displayUpdateDepth;
    internal bool IsUpdatingDisplay => _displayUpdateDepth > 0;
    internal event Action<bool>? DisplayUpdated;

    internal override void RefreshValue() => RefreshPreparedValue(false);

    private protected override void RefreshPreparedValue(bool reusingSlot)
    {
        ApplyColumnDefaults();
        if (Column?.ValueColumn is not DrawingTreeDataGridTemplateColumn column)
            return;
        SetDisplayContent(Row?.Model, column.CellTemplate ?? Resolve(column.CellTemplateResourceKey),
            clearTemplate: false, rebindGeneratedDataContext: reusingSlot);
        SetValueFromProvider(EditingTemplateProperty, column.CellEditingTemplate ?? Resolve(column.CellEditingTemplateResourceKey), BindableValuePriority.Localization, _columnDefaults);
    }

    private protected override void ClearDisplayContent() => SetDisplayContent(null, null, clearTemplate: true);

    private void SetDisplayContent(object? content, IDrawingDataTemplate? template, bool clearTemplate, bool rebindGeneratedDataContext = false)
    {
        // Publish the model and its template together. Otherwise a presenter can
        // build a null-data template on clear and a fallback text element on bind.
        using var presentation = ContentPresenter?.DeferContentRefresh(rebindGeneratedDataContext);
        _displayUpdateDepth++;
        try
        {
            Content = content;
            if (clearTemplate)
                ClearValueFromProvider(ContentTemplateProperty, _columnDefaults);
            else
                SetValueFromProvider(ContentTemplateProperty, template, BindableValuePriority.Localization, _columnDefaults);
        }
        finally
        {
            if (--_displayUpdateDepth == 0)
                DisplayUpdated?.Invoke(rebindGeneratedDataContext);
        }
    }

    private IDrawingDataTemplate? Resolve(object? key) => key is null ? null : TryFindResource(key, out var value) ? value as IDrawingDataTemplate : null;
}

public class DrawingTreeDataGridRowHeaderCell : DrawingTreeDataGridCell
{
    public static readonly BindableProperty<DrawingTreeDataGridRowHeaderCell, string> ValueProperty = BindableProperty<DrawingTreeDataGridRowHeaderCell, string>.Create(nameof(Value), string.Empty);
    public string Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGridRowHeaderCell, TextLayoutAlignment> TextAlignmentProperty = BindableProperty<DrawingTreeDataGridRowHeaderCell, TextLayoutAlignment>.Create(nameof(TextAlignment), TextLayoutAlignment.Center);
    public TextLayoutAlignment TextAlignment { get => GetValue(TextAlignmentProperty); set => SetValue(TextAlignmentProperty, value); }

    internal override void RefreshValue()
    {
        ApplyColumnDefaults();
        Value = Convert.ToString(Row?.Header, CultureInfo.CurrentCulture) ?? string.Empty;
        Content = Value;
    }
}

/// <summary>The template decides the indentation geometry and expander glyph. This cell exposes only logical depth and commands.</summary>
[DrawingPseudoClasses("expanded", "leaf")]
public class DrawingTreeDataGridExpanderCell : DrawingTreeDataGridCell, IDrawingTreeDataGridExpander
{
    private static readonly BindablePropertyKey<DrawingTreeDataGridExpanderCell, int> IndentKey = BindableProperty<DrawingTreeDataGridExpanderCell, int>.CreateReadOnly(nameof(Indent), 0);
    public static readonly BindableProperty<DrawingTreeDataGridExpanderCell, int> IndentProperty = IndentKey.BindableProperty;
    public int Indent { get => GetValue(IndentProperty); private set => SetValue(IndentKey, value); }

    public static readonly BindableProperty<DrawingTreeDataGridExpanderCell, bool> IsExpandedProperty = BindableProperty<DrawingTreeDataGridExpanderCell, bool>.Create(nameof(IsExpanded), false, propertyChanged: static (cell, _, value) => cell.ChangeExpansion(value), defaultBindingMode: BindingMode.TwoWay);
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }

    private static readonly BindablePropertyKey<DrawingTreeDataGridExpanderCell, bool> ShowExpanderKey = BindableProperty<DrawingTreeDataGridExpanderCell, bool>.CreateReadOnly(nameof(ShowExpander), false);
    public static readonly BindableProperty<DrawingTreeDataGridExpanderCell, bool> ShowExpanderProperty = ShowExpanderKey.BindableProperty;
    public bool ShowExpander { get => GetValue(ShowExpanderProperty); private set => SetValue(ShowExpanderKey, value); }
    public ICommand ToggleCommand { get; }

    private DrawingTreeDataGridCell? _inner;
    private DrawingTreeDataGridCell? _recycledInner;
    private DrawingTreeDataGridElementFactory? _innerFactory;
    private bool _clearingInner;
    private bool _updating;
    public DrawingTreeDataGridExpanderCell() => ToggleCommand = new TreeGridCommand(_ => IsExpanded = !IsExpanded, _ => IsInputEnabled && ShowExpander);
    private void ChangeExpansion(bool value)
    {
        if (_updating || Row is null)
            return;
        var source = Owner?.ActiveSource;
        if (value)
            Owner?.ExpandFromInput(Row.ModelIndexPath);
        else
            source?.Collapse(Row.ModelIndexPath);
    }

    internal override void RefreshValue()
    {
        if (Owner is not { } owner || Column is not DrawingTreeDataGridHierarchicalExpanderColumn column || Row is not { } row)
            return;
        ApplyColumnDefaults();
        _updating = true;
        try
        {
            Indent = Math.Max(0, row.ModelIndexPath.Count - 1);
            ShowExpander = row is TreeGridRowModel tree ? tree.HasChildren : column.HasChildren(row.Model);
            IsExpanded = owner.ActiveSource?.IsExpanded(row.ModelIndexPath) == true;
        }
        finally
        {
            _updating = false;
        }

        var inner = column.Inner;
        var factory = owner.ElementFactory;
        if (_inner is { Owner: null } parked &&
            (inner is null || !ReferenceEquals(_innerFactory, factory) || factory.GetKnownCellType(inner) != parked.GetType()))
        {
            _inner = null;
            Content = null;
            parked.Dispose();
        }

        if (_inner is null && inner is not null)
        {
            var recycled = _recycledInner;
            _recycledInner = null;
            var compatible = recycled is { IsDisposed: false } && ReferenceEquals(_innerFactory, factory) &&
                factory.GetKnownCellType(inner) == recycled.GetType();
            _innerFactory = factory;
            if (!compatible)
                recycled?.Dispose();
            _inner = compatible ? recycled! : factory.CreateCell(inner);
            _inner.Prepare(owner, inner, row, ColumnIndex, RowIndex);
            Content = _inner;
        }
        else if (_inner is { Owner: null } retained && inner is not null)
        {
            retained.Prepare(owner, inner, row, ColumnIndex, RowIndex, alreadyCleared: true);
            Content = retained;
        }
        else
            _inner?.RefreshValue();
        InvalidateVisual();
    }

    internal override void RefreshRow(IDrawingTreeDataGridRowModel row, int index)
    {
        base.RefreshRow(row, index);
        _inner?.RefreshRow(row, index);
    }

    internal override void Reindex(int index)
    {
        base.Reindex(index);
        _inner?.Reindex(index);
    }

    internal override void SetGridLines(DrawingTreeDataGridGridLinesVisibility value)
    {
        base.SetGridLines(value);
        _inner?.SetGridLines(value);
    }

    internal DrawingTreeDataGridCell? InnerCell => _inner;

    internal override void ClearForViewportReuse()
    {
        if (_inner is not { IsDisposed: false } inner || !ReferenceEquals(Content, inner) ||
            _innerFactory?.GetType() != typeof(DrawingTreeDataGridElementFactory))
        {
            Clear();
            return;
        }

        // Clear both model leases without withdrawing the borrowed inner visual
        // from its template presenter. It can rebind in the same mounted slot.
        ClearCore(retainContent: true);
        if (!IsDisposed && !inner.IsDisposed && ReferenceEquals(_inner, inner))
            inner.ClearForViewportReuse();
    }

    internal override void Clear()
    {
        if (_clearingInner)
            return;
        _clearingInner = true;
        var inner = _inner;
        var recycled = _recycledInner;
        var factory = _innerFactory;
        _inner = _recycledInner = null;
        _innerFactory = null;
        var cleanup = new TreeGridCleanup();
        try
        {
            var cleared = false;
            cleanup.Run(() => { base.Clear(); cleared = true; });
            if (inner is not null)
            {
                cleanup.Dispose(recycled);
                recycled = null;
                if (cleared && !IsDisposed && factory?.GetType() == typeof(DrawingTreeDataGridElementFactory))
                {
                    var innerCleared = false;
                    cleanup.Run(() => { inner.Clear(); innerCleared = true; });
                    if (innerCleared && !IsDisposed && !inner.IsDisposed)
                        recycled = inner;
                }
                if (!ReferenceEquals(recycled, inner))
                    cleanup.Dispose(inner);
            }
            if (IsDisposed || !cleared)
                cleanup.Dispose(recycled);
            else
            {
                // A single cleared container belongs to this outer cell's bounded
                // pool; it holds no source, row, column, editor or model subscription.
                _recycledInner = recycled;
                _innerFactory = recycled is null ? null : factory;
            }
            cleanup.ThrowIfAny();
        }
        finally
        {
            _clearingInner = false;
        }
    }

    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates())
            yield return state;
        if (IsExpanded)
            yield return "expanded";
        if (!ShowExpander)
            yield return "leaf";
    }
}
