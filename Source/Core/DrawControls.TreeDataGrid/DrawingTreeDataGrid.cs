using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;
/// <summary>Lookless hierarchical table. Appearance belongs exclusively to control themes and templates.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Columns))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_RowsPresenter", typeof(DrawingTreeDataGridRowsPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_ColumnHeadersPresenter", typeof(DrawingTreeDataGridColumnHeadersPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ScrollViewer", typeof(DrawingScrollViewer), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingTreeDataGrid : DrawingTemplatedControl, ITextInputTarget
{
    private static readonly IReadOnlyList<DrawingTemplatePart> Parts = Array.AsReadOnly(new[] { DrawingTemplatePart.Create<DrawingTreeDataGridRowsPresenter>("PART_RowsPresenter", DrawingTemplatePartRequirement.Required), DrawingTemplatePart.Create<DrawingTreeDataGridColumnHeadersPresenter>("PART_ColumnHeadersPresenter", DrawingTemplatePartRequirement.Optional), DrawingTemplatePart.Create<DrawingScrollViewer>("PART_ScrollViewer", DrawingTemplatePartRequirement.Optional) });
    public override IReadOnlyList<DrawingTemplatePart> TemplateParts => Parts;
    protected override bool DrawOwnBackground => false;

    static DrawingTreeDataGrid()
    {
        FocusableProperty.OverrideMetadata<DrawingTreeDataGrid, bool>(true);
        RegisterNavigation();
    }
    public static readonly BindableProperty<DrawingTreeDataGrid, bool> AutoDragDropRowsProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(AutoDragDropRows), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool AutoDragDropRows { get => GetValue(AutoDragDropRowsProperty); set => SetValue(AutoDragDropRowsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> CanUserReorderColumnsProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(CanUserReorderColumns), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool CanUserReorderColumns { get => GetValue(CanUserReorderColumnsProperty); set => SetValue(CanUserReorderColumnsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> CanUserResizeColumnsProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(CanUserResizeColumns), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool CanUserResizeColumns { get => GetValue(CanUserResizeColumnsProperty); set => SetValue(CanUserResizeColumnsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> CanUserSortColumnsProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(CanUserSortColumns), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool CanUserSortColumns { get => GetValue(CanUserSortColumnsProperty); set => SetValue(CanUserSortColumnsProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> AllowTriStateSortingProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(AllowTriStateSorting), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool AllowTriStateSorting { get => GetValue(AllowTriStateSortingProperty); set => SetValue(AllowTriStateSortingProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, int> FrozenColumnCountProperty = BindableProperty<DrawingTreeDataGrid, int>.Create(nameof(FrozenColumnCount), 0, validateValue: static (owner, value) => value >= 0, options: BindablePropertyOptions.AffectsMeasure);
    public int FrozenColumnCount { get => GetValue(FrozenColumnCountProperty); set => SetValue(FrozenColumnCountProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridGridLinesVisibility> GridLinesVisibilityProperty = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridGridLinesVisibility>.Create(nameof(GridLinesVisibility), DrawingTreeDataGridGridLinesVisibility.None, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingTreeDataGridGridLinesVisibility GridLinesVisibility { get => GetValue(GridLinesVisibilityProperty); set => SetValue(GridLinesVisibilityProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingTreeDataGrid, IEnumerable?>.Create(nameof(ItemsSource), null, validateValue: static (owner, value) => value is null || owner.Source is null, options: BindablePropertyOptions.AffectsMeasure);
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?> RowThemeProperty = BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?>.Create(nameof(RowTheme), null, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingControlTheme? RowTheme { get => GetValue(RowThemeProperty); set => SetValue(RowThemeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?> ColumnHeaderThemeProperty = BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?>.Create(nameof(ColumnHeaderTheme), null, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingControlTheme? ColumnHeaderTheme { get => GetValue(ColumnHeaderThemeProperty); set => SetValue(ColumnHeaderThemeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?> CellThemeProperty = BindableProperty<DrawingTreeDataGrid, DrawingControlTheme?>.Create(nameof(CellTheme), null, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingControlTheme? CellTheme { get => GetValue(CellThemeProperty); set => SetValue(CellThemeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridSelectionMode> SelectionModeProperty = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridSelectionMode>.Create(nameof(SelectionMode), DrawingTreeDataGridSelectionMode.Row, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingTreeDataGridSelectionMode SelectionMode { get => GetValue(SelectionModeProperty); set => SetValue(SelectionModeProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> ShowColumnHeadersProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(ShowColumnHeaders), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool ShowColumnHeaders { get => GetValue(ShowColumnHeadersProperty); set => SetValue(ShowColumnHeadersProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridSource?> SourceProperty = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridSource?>.Create(nameof(Source), null, validateValue: static (owner, value) => value is null || owner.ItemsSource is null, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingTreeDataGridSource? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridIndexPath> SelectedIndexProperty = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridIndexPath>.Create(nameof(SelectedIndex), default, defaultBindingMode: BindingMode.TwoWay);
    public DrawingTreeDataGridIndexPath SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, object?> SelectedItemProperty = BindableProperty<DrawingTreeDataGrid, object?>.Create(nameof(SelectedItem), null, defaultBindingMode: BindingMode.TwoWay);
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }

    public static readonly BindableProperty<DrawingTreeDataGrid, bool> PreferCellTemplatesProperty = BindableProperty<DrawingTreeDataGrid, bool>.Create(nameof(PreferCellTemplates), false, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Theme switch for fully templated cells, including columns that allow direct rendering.</summary>
    public bool PreferCellTemplates { get => GetValue(PreferCellTemplatesProperty); set => SetValue(PreferCellTemplatesProperty, value); }
    internal int ConfiguredFrozenColumnCount => GetValueSource(FrozenColumnCountProperty) == ValueSource.Default ? ActiveSource?.FrozenColumnCount ?? 0 : FrozenColumnCount;
    internal int EffectiveFrozenColumnCount => ColumnLayout.ResolveFrozenCount(ConfiguredFrozenColumnCount);

    private readonly DrawingTreeDataGridColumns _declarations = new();
    private DrawingTreeDataGridSource? _active;
    private UntypedSource? _automatic;
    private DrawingTreeDataGridSelectionModel? _observedSelection;
    private bool _synchronizing;
    internal override bool CoalesceStylePresentation => true;
    private DrawingStylePresentationUpdate? _appearanceUpdate;
    private bool _invalidateAppearanceContainers;
    private IDisposable? _selectionLease;
    private CancellationTokenSource _loadLifetime = new();
    private IDisposable? _sourceLease;
    private static readonly BindablePropertyKey<DrawingTreeDataGrid, DrawingTreeDataGridColumns?> ColumnsKey = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridColumns?>.CreateReadOnly(nameof(Columns), null);
    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridColumns?> ColumnsProperty = ColumnsKey.BindableProperty;
    public DrawingTreeDataGridColumns Columns => GetValue(ColumnsProperty) ?? _declarations;

    private static readonly BindablePropertyKey<DrawingTreeDataGrid, DrawingTreeDataGridRows?> RowsKey = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridRows?>.CreateReadOnly(nameof(Rows), null);
    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridRows?> RowsProperty = RowsKey.BindableProperty;
    public DrawingTreeDataGridRows? Rows => GetValue(RowsProperty);
    public DrawingTreeDataGridSelectionModel? Selection => _active?.Selection;

    private static readonly BindablePropertyKey<DrawingTreeDataGrid, DrawingTreeDataGridElementFactory> ElementFactoryKey = BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridElementFactory>.CreateReadOnly(nameof(ElementFactory), new DrawingTreeDataGridElementFactory());
    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingTreeDataGridElementFactory> ElementFactoryProperty = ElementFactoryKey.BindableProperty;
    public DrawingTreeDataGridElementFactory ElementFactory => GetValue(ElementFactoryProperty);
    public DrawingTreeDataGridRowsPresenter? RowsPresenter { get; private set; }
    public DrawingTreeDataGridColumnHeadersPresenter? ColumnHeadersPresenter { get; private set; }

    private static readonly BindablePropertyKey<DrawingTreeDataGrid, DrawingScrollViewer?> ScrollKey = BindableProperty<DrawingTreeDataGrid, DrawingScrollViewer?>.CreateReadOnly(nameof(Scroll), null);
    public static readonly BindableProperty<DrawingTreeDataGrid, DrawingScrollViewer?> ScrollProperty = ScrollKey.BindableProperty;
    public DrawingScrollViewer? Scroll { get => GetValue(ScrollProperty); private set => SetValue(ScrollKey, value); }
    public ICommand SortCommand { get; }
    public ICommand ToggleExpansionCommand { get; }
    public ICommand ExpandAllCommand { get; }
    public ICommand CollapseAllCommand { get; }
    public ICommand BeginEditCommand { get; }
    public ICommand CommitEditCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand SelectCommand { get; }

    public event EventHandler<DrawingTreeDataGridCellEventArgs>? CellClearing;
    public event EventHandler<DrawingTreeDataGridCellEventArgs>? CellPrepared;
    public event EventHandler<DrawingTreeDataGridCellEventArgs>? CellValueChanged;
    public event EventHandler<DrawingTreeDataGridRowEventArgs>? RowClearing;
    public event EventHandler<DrawingTreeDataGridRowEventArgs>? RowPrepared;
    public event EventHandler<DrawingTreeDataGridColumnReorderingEventArgs>? ColumnReordering;
    public event EventHandler<DrawingTreeDataGridColumnReorderedEventArgs>? ColumnReordered;
    public event EventHandler<DrawingTreeDataGridRowDragStartedEventArgs>? RowDragStarted;
    public event EventHandler<DrawingTreeDataGridRowDragEventArgs>? RowDragOver;
    public event EventHandler<DrawingTreeDataGridRowDragEventArgs>? RowDrop;
    public event EventHandler<DrawingTreeDataGridSelectionChangedEventArgs>? SelectionChanged;
    public event CancelEventHandler? SelectionChanging;
    public DrawingTreeDataGrid()
    {
        SetValue(ColumnsKey, _declarations);
        _declarations.CollectionChanged += DeclarationsChanged;
        InitializeInteraction();
        SortCommand = new TreeGridCommand(parameter =>
        {
            if (parameter is DrawingTreeDataGridColumn column)
                CycleSort(column);
        }, parameter => IsInputEnabled && parameter is DrawingTreeDataGridColumn column && CanSort(column));
        ToggleExpansionCommand = new TreeGridCommand(parameter =>
        {
            if (parameter is DrawingTreeDataGridIndexPath path && _active is { } source)
            {
                if (source.IsExpanded(path))
                    source.Collapse(path);
                else
                    _ = source.ExpandAsync(path, _loadLifetime.Token);
            }
        }, parameter => IsInputEnabled && parameter is DrawingTreeDataGridIndexPath path && _active?.TryModel(path, out _) == true);
        ExpandAllCommand = new TreeGridCommand(_ => _active?.ExpandAll(), _ => IsInputEnabled && _active is { IsDisposed: false, IsHierarchical: true });
        CollapseAllCommand = new TreeGridCommand(_ => _active?.CollapseAll(), _ => IsInputEnabled && _active is { IsDisposed: false, IsHierarchical: true });
        BeginEditCommand = new TreeGridCommand(parameter =>
        {
            if (parameter is DrawingTreeDataGridCellIndex cell)
                BeginEdit(cell.ColumnIndex, _active?.ModelIndexToRowIndex(cell.RowIndex) ?? -1);
        }, parameter => IsInputEnabled && parameter is DrawingTreeDataGridCellIndex cell && CanEdit(cell.ColumnIndex, _active?.ModelIndexToRowIndex(cell.RowIndex) ?? -1));
        CommitEditCommand = new TreeGridCommand(_ =>
        {
        }, _ => _editing is not null, _ => CommitEdit());
        CancelEditCommand = new TreeGridCommand(_ => CancelEdit(), _ => _editing is not null);
        SelectCommand = new TreeGridCommand(parameter =>
        {
            if (parameter is DrawingTreeDataGridCellIndex cell)
                Select(cell.ColumnIndex, cell.RowIndex, false, false);
        }, parameter => IsInputEnabled && parameter is DrawingTreeDataGridCellIndex);
        Loaded += (_, _) =>
        {
            if (_loadLifetime.IsCancellationRequested)
            {
                _loadLifetime.Dispose();
                _loadLifetime = new();
            }

            EnsureSource();
            AttachSource();
            Synchronize();
        };
        Unloaded += (_, _) =>
        {
            var cleanup = new TreeGridCleanup();
            cleanup.Run(() => _loadLifetime.Cancel());
            cleanup.Run(CancelRowDrag);
            cleanup.Run(() => CancelEdit());
            cleanup.Dispose(_sourceLease);
            _sourceLease = null;
            cleanup.Run(DetachSelection);
            cleanup.Run(() => RowsPresenter?.ClearRealization());
            cleanup.Run(() => ColumnHeadersPresenter?.ClearRealization());
            cleanup.ThrowIfAny();
        };
    }

    internal void ExpandFromInput(DrawingTreeDataGridIndexPath path)
    {
        if (_active is { IsDisposed: false } source)
            _ = source.ExpandAsync(path, _loadLifetime.Token);
    }

    private sealed class UntypedSource : DrawingTreeDataGridSource<object?>
    {
        public UntypedSource(IEnumerable items, bool hierarchical)
        {
            Initialize(items, hierarchical);
            Selection = CreateSelection(false);
        }

        public void ReplaceItems(IEnumerable items) => SetItems(items);
    }

    private void DeclarationsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Source is not null)
            return;
        var hierarchical = _declarations.Any(c => c is DrawingTreeDataGridHierarchicalExpanderColumn);
        if (_automatic is null || _automatic.IsHierarchical != hierarchical)
        {
            EnsureSource(true);
            return;
        }

        if (e.Action == NotifyCollectionChangedAction.Move)
            _automatic.Columns.Move(e.OldStartingIndex, e.NewStartingIndex);
        else if (e.Action == NotifyCollectionChangedAction.Add)
        {
            for (var i = 0; i < e.NewItems!.Count; i++)
                _automatic.Columns.Insert(e.NewStartingIndex + i, (DrawingTreeDataGridColumn)e.NewItems[i]!);
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove)
        {
            for (var i = 0; i < e.OldItems!.Count; i++)
                _automatic.Columns.RemoveAt(e.OldStartingIndex);
        }
        else if (e.Action == NotifyCollectionChangedAction.Replace)
        {
            for (var i = 0; i < e.NewItems!.Count; i++)
                _automatic.Columns[e.NewStartingIndex + i] = (DrawingTreeDataGridColumn)e.NewItems[i]!;
        }
        else
        {
            _automatic.Columns.Clear();
            _automatic.Columns.AddRange(_declarations);
        }

        Synchronize();
    }

    private void EnsureSource(bool rebuild = false)
    {
        if (IsDisposed)
            return;
        if (Source is { } source)
        {
            SetActive(source);
            return;
        }

        if (_automatic is null || rebuild)
        {
            var next = new UntypedSource(ItemsSource ?? Array.Empty<object>(), _declarations.Any(c => c is DrawingTreeDataGridHierarchicalExpanderColumn));
            try
            {
                next.Columns.AddRange(_declarations);
            }
            catch
            {
                next.Dispose();
                throw;
            }

            var old = _automatic;
            _automatic = next;
            SetActive(next);
            old?.Dispose();
        }
        else if (!ReferenceEquals(_active, _automatic))
            SetActive(_automatic);
    }

    private void SetActive(DrawingTreeDataGridSource source)
    {
        if (ReferenceEquals(_active, source))
            return;
        CancelEdit();
        CancelRowDrag();
        if (ColumnHeadersPresenter is { } headers)
            foreach (var header in headers.GetRealizedElements().OfType<DrawingTreeDataGridColumnHeader>())
                header.CancelHeaderDrag();
        _sourceLease?.Dispose();
        _sourceLease = null;
        DetachSelection();
        _active = source;
        SetValue(ColumnsKey, Source?.Columns ?? _declarations);
        SetValue(RowsKey, source.Rows);
        AttachSource();
        ConfigureSelection();
        RaisePropertyChanged(nameof(Rows));
        RaisePropertyChanged(nameof(Columns));
        RaisePropertyChanged(nameof(Selection));
        Synchronize();
    }

    private void AttachSource()
    {
        if (_sourceLease is not null || _active is null)
            return;
        var source = _active;
        var weak = new WeakReference<DrawingTreeDataGrid>(this);
        EventHandler? changed = null;
        PropertyChangedEventHandler? property = null;
        changed = (_, _) =>
        {
            if (weak.TryGetTarget(out var owner))
            {
                owner.ValidateEdit();
                owner.Synchronize();
            }
            else
                source.ViewChanged -= changed;
        };
        property = (_, args) =>
        {
            if (weak.TryGetTarget(out var owner))
            {
                if (args.PropertyName == nameof(DrawingTreeDataGridSource.Selection))
                    owner.ConfigureSelection();
                owner.Synchronize();
            }
            else
                source.PropertyChanged -= property;
        };
        source.ViewChanged += changed;
        source.PropertyChanged += property;
        _sourceLease = new TreeGridLease(() =>
        {
            source.ViewChanged -= changed;
            source.PropertyChanged -= property;
        });
        ConfigureSelection();
    }

    private void ConfigureSelection()
    {
        if (_active is null || _synchronizing)
            return;
        _synchronizing = true;
        try
        {
            var cell = (EffectiveSelectionMode & DrawingTreeDataGridSelectionMode.Cell) != 0;
            if (_active.Selection is null || _active.Selection.IsCellSelectionModel != cell)
                _active.Selection = _active.CreateSelection(cell);
            var selection = _active.Selection!;
            selection.SingleSelect = (EffectiveSelectionMode & DrawingTreeDataGridSelectionMode.Multiple) == 0;
            if (!ReferenceEquals(_observedSelection, selection))
            {
                DetachSelection();
                _observedSelection = selection;
                AttachSelection(selection);
            }

            if (EffectiveSelectionMode == DrawingTreeDataGridSelectionMode.None)
                selection.Clear();
        }
        finally
        {
            _synchronizing = false;
        }

        SynchronizeSelection();
    }

    private void AttachSelection(DrawingTreeDataGridSelectionModel selection)
    {
        var weak = new WeakReference<DrawingTreeDataGrid>(this);
        EventHandler<DrawingTreeDataGridSelectionChangedEventArgs>? changed = null;
        PropertyChangedEventHandler? property = null;
        CancelEventHandler? changing = null;
        changed = (sender, args) =>
        {
            if (weak.TryGetTarget(out var owner))
                owner.OnSelectionChanged(sender, args);
            else
                selection.SelectionChanged -= changed;
        };
        property = (sender, args) =>
        {
            if (weak.TryGetTarget(out var owner))
                owner.OnSelectionPropertyChanged(sender, args);
            else
                selection.PropertyChanged -= property;
        };
        changing = (sender, args) =>
        {
            if (weak.TryGetTarget(out var owner))
                owner.OnSelectionChanging(sender, args);
            else
                selection.Changing -= changing;
        };
        selection.SelectionChanged += changed;
        selection.PropertyChanged += property;
        selection.Changing += changing;
        _selectionLease = new TreeGridLease(() =>
        {
            selection.SelectionChanged -= changed;
            selection.PropertyChanged -= property;
            selection.Changing -= changing;
        });
    }

    private void DetachSelection()
    {
        _observedSelection = null;
        _selectionLease?.Dispose();
        _selectionLease = null;
    }

    private void OnSelectionChanging(object? sender, CancelEventArgs e)
    {
        if (!CommitEdit())
            e.Cancel = true;
        SelectionChanging?.Invoke(this, e);
    }

    private void OnSelectionChanged(object? sender, DrawingTreeDataGridSelectionChangedEventArgs e)
    {
        SynchronizeSelection();
        SelectionChanged?.Invoke(this, e);
    }

    private void OnSelectionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_synchronizing && (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName is nameof(DrawingTreeDataGridSelectionModel.SelectedRowIndex) or nameof(DrawingTreeDataGridSelectionModel.SelectedRowItem)))
            SynchronizeSelection(false);
    }

    private void SynchronizeSelection(bool refreshVisuals = true)
    {
        if (_synchronizing)
            return;
        _synchronizing = true;
        try
        {
            SetValue(SelectedIndexProperty, Selection?.SelectedRowIndex ?? default);
            SetValue(SelectedItemProperty, Selection?.SelectedRowItem);
        }
        finally
        {
            _synchronizing = false;
        }

        if (refreshVisuals)
            RowsPresenter?.SynchronizeSelection();
    }

    internal void Select(int column, DrawingTreeDataGridIndexPath path, bool extend, bool toggle)
    {
        if (IsInputEnabled && EffectiveSelectionMode != DrawingTreeDataGridSelectionMode.None)
            Selection?.SelectPosition(column, path, extend, toggle);
    }

    internal bool TryGetTableScrollState(DrawingTreeDataGridRowsPresenter rows, DrawingScrollViewer viewer, out DrawingTableScrollState state)
    {
        state = default;
        if (IsDisposed || !IsVisible || !IsInputEnabled || !ReferenceEquals(Scroll, viewer) ||
            !ReferenceEquals(RowsPresenter, rows) || _active is not { IsDisposed: false } source) return false;
        state = new(source, source.Version, EditingCell is null);
        return true;
    }

    internal DrawingTreeDataGridSource? ActiveSource
    {
        get
        {
            EnsureSource();
            return _active;
        }
    }

    internal void Synchronize()
    {
        RowsPresenter?.Synchronize();
        ColumnHeadersPresenter?.Synchronize();
        InvalidateMeasure();
        RefreshCommands();
    }

    private void RefreshCommands()
    {
        foreach (var command in new[]
        {
            SortCommand,
            ToggleExpansionCommand,
            ExpandAllCommand,
            CollapseAllCommand,
            BeginEditCommand,
            CommitEditCommand,
            CancelEditCommand,
            SelectCommand
        }

        )
            ((TreeGridCommand)command).Invalidate();
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        // The new presenters realize against the current appearance values.
        // Any queued refresh belonged to the realization being replaced.
        _appearanceUpdate?.Cancel();
        _invalidateAppearanceContainers = false;
        EnsureSource();
        RowsPresenter = e.NameScope.Find<DrawingTreeDataGridRowsPresenter>("PART_RowsPresenter");
        ColumnHeadersPresenter = e.NameScope.Find<DrawingTreeDataGridColumnHeadersPresenter>("PART_ColumnHeadersPresenter");
        Scroll = e.NameScope.Find<DrawingScrollViewer>("PART_ScrollViewer");
        RowsPresenter?.Attach(this);
        ColumnHeadersPresenter?.Attach(this);
        Synchronize();
    }

    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        CancelEdit();
        RowsPresenter?.Detach();
        ColumnHeadersPresenter?.Detach();
        RowsPresenter = null;
        ColumnHeadersPresenter = null;
        Scroll = null;
        base.OnTemplateRemoving(e);
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (_synchronizing || IsDisposed)
            return;
        if (property == SourceProperty)
            EnsureSource();
        else if (property == ItemsSourceProperty)
        {
            EnsureSource();
            _automatic?.ReplaceItems(ItemsSource ?? Array.Empty<object>());
        }
        else if (property == SelectionModeProperty)
            ConfigureSelection();
        else if (property == SelectedIndexProperty)
        {
            EnsureSource();
            if (Selection is { } selection)
                selection.SelectedRowIndex = SelectedIndex;
            SynchronizeSelection();
        }
        else if (property == SelectedItemProperty)
        {
            EnsureSource();
            if (SelectedItem is null)
                Selection?.Clear();
            else if (Rows is { } rows)
            {
                for (var i = 0; i < rows.Count; i++)
                    if (ReferenceEquals(rows[i].Model, SelectedItem) || Equals(rows[i].Model, SelectedItem))
                    {
                        Selection!.SelectedRowIndex = rows[i].ModelIndexPath;
                        break;
                    }
            }

            SynchronizeSelection();
        }
        else if (property == RowThemeProperty || property == CellThemeProperty || property == ColumnHeaderThemeProperty)
        {
            RequestAppearanceUpdate(invalidateContainers: true);
        }
        else if (property == IsEnabledProperty)
            RefreshCommands();
        else if (property == AutoDragDropRowsProperty || property == CanUserReorderColumnsProperty || property == CanUserResizeColumnsProperty || property == CanUserSortColumnsProperty || property == AllowTriStateSortingProperty)
            Synchronize();
        else if (property == PreferCellTemplatesProperty)
            RequestAppearanceUpdate(invalidateContainers: false);
        else if (property == FrozenColumnCountProperty || property == ShowColumnHeadersProperty || property == GridLinesVisibilityProperty)
            Synchronize();
    }

    private void RequestAppearanceUpdate(bool invalidateContainers)
    {
        _invalidateAppearanceContainers |= invalidateContainers;
        // Style setters publish their values synchronously. Let the current
        // style transaction finish before rebuilding its presenter containers.
        if (DrawingStyleUpdateBatch.IsActive &&
            (_appearanceUpdate ??= new DrawingStylePresentationUpdate(UpdateAppearance)).Defer())
            return;
        UpdateAppearance();
    }

    private void UpdateAppearance()
    {
        var invalidateContainers = _invalidateAppearanceContainers;
        _invalidateAppearanceContainers = false;
        if (IsDisposed) return;
        if (invalidateContainers)
        {
            CancelEdit();
            RowsPresenter?.ClearRealization();
            ColumnHeadersPresenter?.ClearRealization();
        }
        Synchronize();
    }

    internal void Prepared(DrawingTreeDataGridRow row) => RowPrepared?.Invoke(this, new(row, row.RowIndex));
    internal void Clearing(DrawingTreeDataGridRow row) => RowClearing?.Invoke(this, new(row, row.RowIndex));
    internal void Prepared(DrawingTreeDataGridCell cell) => CellPrepared?.Invoke(this, new(cell, cell.ColumnIndex, cell.RowIndex));
    internal void Clearing(DrawingTreeDataGridCell cell) => CellClearing?.Invoke(this, new(cell, cell.ColumnIndex, cell.RowIndex));
    internal void ValueChanged(DrawingTreeDataGridCell cell) => CellValueChanged?.Invoke(this, new(cell, cell.ColumnIndex, cell.RowIndex));
    protected override void OnDispose()
    {
        _appearanceUpdate?.Cancel();
        _invalidateAppearanceContainers = false;
        var cleanup = new TreeGridCleanup();
        cleanup.Run(() => _loadLifetime.Cancel());
        cleanup.Dispose(_loadLifetime);
        cleanup.Run(CancelRowDrag);
        cleanup.Run(() => CancelEdit());
        cleanup.Dispose(_sourceLease);
        _sourceLease = null;
        cleanup.Run(DetachSelection);
        cleanup.Run(() => _declarations.CollectionChanged -= DeclarationsChanged);
        cleanup.Dispose(_automatic);
        _automatic = null;
        _active = null;
        cleanup.Run(base.OnDispose);
        cleanup.ThrowIfAny();
    }
}

internal sealed class TreeGridLease(Action release) : IDisposable
{
    private Action? _release = release;
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
}

internal sealed class TreeGridCommand(Action<object?> execute, Predicate<object?> canExecute, Func<object?, bool>? result = null) : IDrawingTextInputReturnCommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => canExecute(parameter);
    public void Execute(object? parameter) => ExecuteReturn(parameter);
    public bool ExecuteReturn(object? parameter)
    {
        if (!CanExecute(parameter))
            return false;
        if (result is not null)
            return result(parameter);
        execute(parameter);
        return true;
    }

    public void Invalidate() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
