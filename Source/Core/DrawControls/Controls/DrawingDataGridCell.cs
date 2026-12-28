using System.Globalization;
using System.ComponentModel;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Reusable lookless cell. Its optional generated DataTemplate tree is retained and retargeted.</summary>
[DrawingPseudoClasses("current", "edited", "editing", "error", "invalid", "selected", "frozen", "frozen-edge", "merged", "grid-lines")]
public class DrawingDataGridCell : DrawingContentControl, IDrawingDataGridCell, IDrawingDataGridCellEditHost, IDrawingSemanticTraversalBoundary, IDrawingSemanticSpannedCell, IDrawingSemanticVisibility
{
    static DrawingDataGridCell()
    {
        VerticalContentAlignmentProperty.OverrideMetadata<DrawingDataGridCell, VerticalAlignment>(VerticalAlignment.Center);
    }
    public override Type? ChildClipStateOwner => typeof(DrawingDataGridCell);
    public bool IsSemanticVisible { get; internal set; } = true;
    public virtual bool HasSemanticDescendants => IsSemanticVisible && ( GetType() != typeof(DrawingDataGridCell) || IsEditing ||
        _generated is not null || TemplateRoot is not DrawingDataGridCellPresenter presenter ||
        presenter.GetType() != typeof(DrawingDataGridCellPresenter) || presenter.Children.Count != 0);
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.Cell;
    private string? _semanticHeader, _semanticText, _semanticName;
    public string? SemanticName
    {
        get
        {
            var header = Column?.Header ?? ""; var text = SemanticValue;
            if (_semanticName is null || _semanticHeader != header || _semanticText != text)
            { _semanticHeader = header; _semanticText = text; _semanticName = header + ": " + text; }
            return HasValidationErrors ? _semanticName + "; " + ValidationMessage : _semanticName;
        }
    }
    public bool IsSemanticEnabled => IsInputEnabled && _owner?.IsRowLoaded(RowIndex) == true;
    public IDrawingSemanticTableElement? SemanticTable => _owner;
    public int SemanticRowIndex => RowIndex;
    public int SemanticColumnIndex => ColumnIndex;
    public int SemanticRowSpan => _owner?.GetMerge(RowIndex,ColumnIndex)?.RowSpan ?? 1;
    public int SemanticColumnSpan => _owner?.GetMerge(RowIndex,ColumnIndex)?.ColumnSpan ?? 1;
    public bool SemanticIsSelected => _owner?.IsCellSelected(RowIndex, ColumnIndex) == true;
    public static readonly BindableProperty<DrawingDataGridCell, bool> IsCellSelectedProperty = BindableProperty<DrawingDataGridCell, bool>.Create(nameof(IsCellSelected), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsCellSelected { get => GetValue(IsCellSelectedProperty); internal set => SetValue(IsCellSelectedProperty, value); }
    public bool SemanticIsReadOnly => _owner is null || !_owner.IsRowLoaded(RowIndex) || _owner.IsReadOnly || Column?.IsReadOnly != false || Column.Binding?.CanWrite != true || Column.CellTemplate is not null && Column.CellEditingTemplate is null;
    public bool SemanticIsCurrent => IsCurrent;
    public string SemanticValue => _owner?.SemanticEditValue(this) ?? DisplayText;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => !IsDisposed && PresentationIdentity is { } identity &&
        _owner?.Presenter?.PresentationContext?.SelectSemantic(identity, selected, addToSelection) == true;
    public bool InvokeSemantic() => SelectSemantic(true);
    public bool SetSemanticValue(string value) => !IsDisposed && IsSemanticEnabled && !SemanticIsReadOnly && _owner?.SetSemanticCellValue(this, value) == true;
    public static readonly BindableProperty<DrawingDataGridCell, bool> IsCurrentProperty = BindableProperty<DrawingDataGridCell, bool>.Create(nameof(IsCurrent), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingDataGridCell, bool> HasErrorProperty = BindableProperty<DrawingDataGridCell, bool>.Create(nameof(HasError), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsCurrent { get => GetValue(IsCurrentProperty); internal set { if (IsCurrent == value) return; SetValue(IsCurrentProperty, value); OwningRow()?.RowHeader?.InvalidateVisual(); } }
    public bool HasError
    {
        get => GetValue(HasErrorProperty);
        internal set { if (HasError == value) return; SetValue(HasErrorProperty, value); SetValue(IsValidKey, !value); NotifyEditState(); OwningRow()?.RefreshValidity(); }
    }
    private static readonly BindablePropertyKey<DrawingDataGridCell, bool> IsValidKey = BindableProperty<DrawingDataGridCell, bool>.CreateReadOnly(nameof(IsValid), true);
    /// <summary>False while the cell shows an edit/validation error (standard IsValid).</summary>
    public static readonly BindableProperty<DrawingDataGridCell, bool> IsValidProperty = IsValidKey.BindableProperty;
    public bool IsValid => GetValue(IsValidProperty);
    private DrawingDataGridRow? OwningRow()
    {
        for (var node = VisualParent; node is not null; node = node.VisualParent) if (node is DrawingDataGridRow row) return row;
        return null;
    }
    public bool IsEditing { get; private set; }
    public int RowIndex { get; internal set; }
    public int ColumnIndex { get; internal set; }
    public DrawingDataGridColumn? Column { get; private set; }
    public DrawingDataGridCellIdentity? PresentationIdentity { get; private set; }
    object? IDrawingDataGridCellPresentation.ValidationSource => ValidationSource;
    string? IDrawingDataGridCellPresentation.ValidationProperty => ValidationProperty;
    void IDrawingDataGridCellEditHost.ShowEditor(IDrawingElement visual) => ShowEditor(visual);
    void IDrawingDataGridCellEditHost.HideEditor() => HideEditor();
    public void PresentValidation(object source, string? error)
    {
        if (IsDisposed) return;
        HasError = error is not null;
        if (error is null) ClearValidationErrors(HasErrorProperty, source);
        else SetValidationErrors(HasErrorProperty, source, [new(error)]);
    }
    public string DisplayText { get; private set; } = "";
    private IDrawingDataTemplate? _dataTemplate;
    private IDrawingElement? _generated;
    private DrawingDataGrid? _owner;
    /// <summary>The grid supplying this realized cell's data and editing context.</summary>
    public DrawingDataGrid? OwnerGrid => _owner;
    private IReadOnlyList<DrawingDataGridBindingPathSegment>? _path;
    private object?[]? _pathSources;
    private IDisposable?[]? _pathSubscriptions;
    private DrawingBindingValidation? _validation;
    internal object? ValidationSource { get; private set; }
    internal string? ValidationProperty { get; private set; }
    private void ObserveValidation(object? source, string? property)
    {
        ValidationSource = source; ValidationProperty = property;
        if (source is IDataErrorInfo or INotifyDataErrorInfo)
            (_validation ??= new(this, ContentProperty)).Observe(source, property);
        else _validation?.Observe(null, null);
    }
    private string? _autoText;
    private FontDescriptor? _autoFont;
    private double _autoWidth;
    internal bool MeasuresAutoHeight => _owner?.AutoRowHeight == true && !IsEditing;
    internal void ReportNaturalHeight(double height) => _owner?.AcceptMeasuredHeight(RowIndex, height);
    private DrawingDataGridPartAppearance _appearance;
    private bool _frozen, _frozenEdge, _merged, _gridLines;
    /// <summary>Layout states from the presenter: <c>:frozen</c> (in the frozen pane), <c>:frozen-edge</c> (its last
    /// column, e.g. for a divider shadow), <c>:merged</c> (a merged-cell visual) and <c>:grid-lines</c> (the grid
    /// draws grid lines, so a theme can drop its own cell borders).</summary>
    internal void SetLayoutState(bool frozen, bool frozenEdge, bool merged, bool gridLines)
    {
        if (_frozen == frozen && _frozenEdge == frozenEdge && _merged == merged && _gridLines == gridLines) return;
        _frozen = frozen; _frozenEdge = frozenEdge; _merged = merged; _gridLines = gridLines; InvalidateVisual();
    }
    internal void Bind(DrawingDataGrid owner, object? item, int row, int columnIndex, DrawingDataGridColumn column)
    {
        if (IsEditing && (!ReferenceEquals(DataContext, item) || !ReferenceEquals(Column, column) || RowIndex != row || ColumnIndex != columnIndex)) _owner?.CancelEditForRecycle(this);
        if (!ReferenceEquals(_owner, owner)) { _owner = owner; RaisePropertyChanged(nameof(OwnerGrid)); }
        if (IsDisposed || owner.IsDisposed || !ReferenceEquals(_owner, owner)) return;
        RowIndex = row; ColumnIndex = columnIndex; Column = column;
        _appearance.ApplyTheme(this, column.CellTheme ?? owner.CellTheme);
        if (IsDisposed || owner.IsDisposed) return;
        _appearance.ApplyClasses(this, column.CellStyleClassesOrEmpty);
        if (!ReferenceEquals(DataContext, item)) DataContext = item;
        if (IsDisposed || owner.IsDisposed) return;
        RefreshPresentationIdentity();
        ApplyForeground(owner.Foreground);
        ApplyColumnFont(column as DrawingDataGridTextColumn);
        ApplyAlignment(owner);
        RefreshValue();
    }
    internal void RefreshPresentationIdentity()
    {
        if (IsDisposed || _owner is not { IsDisposed: false } owner || Column is not { } column ||
            RowIndex < 0 || RowIndex >= owner.Rows.Count || ColumnIndex < 0 || ColumnIndex >= owner.Columns.Count ||
            !ReferenceEquals(owner.Columns[ColumnIndex], column)) { PresentationIdentity = null; return; }
        if (owner.Presenter?.PresentationContext is { IsActive: true } context &&
            (PresentationIdentity is null || !context.IsCurrent(PresentationIdentity) || PresentationIdentity.RowIndex != RowIndex || PresentationIdentity.ColumnIndex != ColumnIndex))
            PresentationIdentity = owner.CreatePresentedCellIdentity(RowIndex, ColumnIndex, DataContext);
    }
    private static readonly object GridForegroundProvider = new();
    internal void ApplyForeground(Brush? value)
    {
        if (IsDisposed) return;
        // The grid supplies a default for its generated cells, not an application local value.
        // Column/page styles and local cell values must remain free to override it.
        if (value is null) ClearValueFromProvider(ForegroundProperty, GridForegroundProvider);
        else SetValueFromProvider(ForegroundProperty, value, BindableValuePriority.Localization, GridForegroundProvider);
    }
    private static readonly object ColumnFontProvider = new();
    // A text column's explicit font and foreground beat the cell theme; local cell values and style triggers still win.
    private bool _hasColumnFont;
    private void ApplyColumnFont(DrawingDataGridTextColumn? column)
    {
        if (IsDisposed) return;
        var wanted = column is not null && (column.FontFamily is not null || column.FontSize is not null || column.FontWeight is not null ||
            column.FontStyle is not null || column.FontStretch is not null || column.Foreground is not null);
        // Recycled cells pay nothing unless a column font was or is in effect.
        if (!wanted && !_hasColumnFont) return;
        _hasColumnFont = wanted;
        void Apply<T>(BindableProperty property, T? value) where T : struct
        { if (value is { } v) SetValueFromProvider(property, v, BindableValuePriority.Template, ColumnFontProvider); else ClearValueFromProvider(property, ColumnFontProvider); }
        if (column?.FontFamily is { } family) SetValueFromProvider(FontFamilyProperty, family, BindableValuePriority.Template, ColumnFontProvider);
        else ClearValueFromProvider(FontFamilyProperty, ColumnFontProvider);
        Apply(FontSizeProperty, column?.FontSize); Apply(FontWeightProperty, column?.FontWeight);
        Apply(FontStyleProperty, column?.FontStyle); Apply(FontStretchProperty, column?.FontStretch);
        if (column?.Foreground is { } foreground) SetValueFromProvider(ForegroundProperty, foreground, BindableValuePriority.Template, ColumnFontProvider);
        else ClearValueFromProvider(ForegroundProperty, ColumnFontProvider);
    }
    internal void ApplyAlignment(DrawingDataGrid owner)
    {
        if (IsDisposed) return;
        SetValueFromProvider(HorizontalContentAlignmentProperty, Column?.HorizontalContentAlignment ?? owner.HorizontalContentAlignment,
            BindableValuePriority.Localization, GridForegroundProvider);
        SetValueFromProvider(VerticalContentAlignmentProperty, Column?.VerticalContentAlignment ?? owner.VerticalContentAlignment,
            BindableValuePriority.Localization, GridForegroundProvider);
    }
    internal void RefreshValue()
    {
        if (IsDisposed || IsEditing || Column is not { } column) return;
        if (_owner?.IsRowLoaded(RowIndex) != true)
        {
            ClearPath(); ObserveValidation(null, null); ReleaseGenerated();
            DisplayText = ""; Content = ""; return;
        }
        ObservePath(column.Binding);
        if (!ReferenceEquals(_dataTemplate, column.CellTemplate))
        { ReleaseGenerated(); _dataTemplate = column.CellTemplate; }
        if (_dataTemplate is not null)
        {
            if (_generated is null)
            {
                var next = DrawingTree.CreateDataTemplate(_dataTemplate, DataContext, this);
                if (next is not null && (next.IsDisposed || next is IDrawingRoot || next.VisualParent is not null || next.LogicalParent is not null || next.TemplatedParent is not null || ReferenceEquals(next, DataContext) || ReferenceEquals(next, this)))
                    throw new InvalidOperationException("A cell template must create a fresh, detached non-root element.");
                if (IsDisposed)
                { if (next is not null) DrawingTemplatedControl.DisposeGeneratedContent(next); return; }
                _generated = next; Content = next;
            }
            if (_generated is DrawingElement element) element.DataContext = DataContext;
        }
        else
        {
            var binding = column.Binding;
            var value = binding?.Read(DataContext);
            DisplayText = binding?.Format(value, column.StringFormat, CultureInfo.CurrentCulture) ?? "";
            if (!Equals(Content, DisplayText)) Content = DisplayText;
        }
    }
    internal void ShowEditor(IDrawingElement editor) { IsEditing = true; NotifyEditState(); Content = editor; InvalidateVisual(); }
    internal void HideEditor() { IsEditing = false; HasError = false; NotifyEditState(); if (_owner is { } owner) ApplyAlignment(owner); Content = null; RefreshValue(); InvalidateVisual(); }
    internal void ClearData()
    {
        _owner?.CancelEditForRecycle(this); ClearPath(); ObserveValidation(null, null); _owner = null; RaisePropertyChanged(nameof(OwnerGrid));
        ClearValueFromProvider(ForegroundProperty, GridForegroundProvider);
        ClearValueFromProvider(HorizontalContentAlignmentProperty, GridForegroundProvider);
        ClearValueFromProvider(VerticalContentAlignmentProperty, GridForegroundProvider);
        Column = null; PresentationIdentity = null; IsCurrent = false; IsCellSelected = false; HasError = false; DataContext = null;
        if (_generated is DrawingElement element) element.DataContext = null;
        DisplayText = ""; if (_generated is null) Content = "";
    }
    private void ObservePath(IDrawingDataGridValueAccessor? binding)
    {
        var path = (binding as IDrawingDataGridValuePathAccessor)?.Path;
        if (!ReferenceEquals(_path, path))
        {
            ClearPath(); _path = path;
            if (path is { Count: > 1 })
            {
                _pathSources = new object?[path.Count]; _pathSubscriptions = new IDisposable?[path.Count];
            }
        }
        if (_pathSources is null || _pathSubscriptions is null || path is null)
        { ObserveValidation(DataContext, binding?.PropertyName); return; }
        var current = DataContext;
        for (var i = 0; i < path.Count; i++)
        {
            if (i > 0)
            {
                if (current is null) { DrawingBindingPathSubscriptions.ClearFrom(_pathSources, _pathSubscriptions, i); break; }
                DrawingBindingPathSubscriptions.Update(_pathSources, _pathSubscriptions, i, current, true, this,
                    static (cell, sender, args, index) =>
                    { if (!cell.IsDisposed && ReferenceEquals(sender, cell._pathSources?[index]) &&
                        (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == cell._path?[index].PropertyName ||
                         cell._path?[index].PropertyName == "Item[]" && args.PropertyName == "Item")) cell.RefreshValue(); }, path[i].PropertyName == "Item[]");
            }
            // Only intermediate objects are needed to establish observers. The
            // accessor reads the leaf once below; avoid invoking a user getter twice.
            if (i + 1 < path.Count)
                try { current = current is null ? null : path[i].Read(current); }
                catch (Exception error) when (path[i].PropertyName == "Item[]" && error is IndexOutOfRangeException or ArgumentOutOfRangeException or KeyNotFoundException)
                { current = null; }
            if (IsDisposed) return;
        }
        ObserveValidation(current, path[path.Count - 1].PropertyName);
    }
    private void ClearPath()
    {
        if (_pathSubscriptions is not null)
            foreach (var subscription in _pathSubscriptions) subscription?.Dispose();
        _path = null; _pathSources = null; _pathSubscriptions = null;
    }
    internal double MeasureAutoWidth(ITextLayoutContext context)
    {
        if (_generated is not null) { _generated.Measure(double.PositiveInfinity, double.PositiveInfinity); return _generated.DesiredSize.Width + Padding.Left + Padding.Right; }
        var font = EffectiveFont;
        if (_autoText != DisplayText || !Equals(_autoFont, font))
        {
            using var layout = context.CreateTextLayout(new(DisplayText, font, new Size(double.PositiveInfinity, double.PositiveInfinity)));
            _autoWidth = layout.Metrics.Size.Width; _autoText = DisplayText; _autoFont = font;
        }
        return _autoWidth + Padding.Left + Padding.Right + BorderThickness.Horizontal;
    }
    private void ReleaseGenerated()
    {
        if (_generated is not { } generated) return;
        _generated = null;
        // Retire owned data content while its resource ancestry is intact. A
        // nested templated control must remove its own live parts, not see parts
        // already disposed by a flat reverse traversal. Do not clear an editor
        // or content installed reentrantly by a cleanup callback.
        try { DrawingTemplatedControl.DisposeGeneratedContent(generated); }
        finally { if (ReferenceEquals(Content, generated)) Content = null; }
    }
    /// <summary>Row :editing/:invalid and grid :invalid depend on this cell's edit/error state.</summary>
    private void NotifyEditState()
    {
        for (var element = VisualParent; element is not null; element = element.VisualParent)
            if (element is DrawingDataGridRow row) { row.InvalidateVisual(); row.RowHeader?.InvalidateVisual(); break; }
        _owner?.EditingCellStateChanged();
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsCurrent) yield return "current"; if (IsCellSelected) yield return "selected";
        if (IsEditing) { yield return "editing"; yield return "edited"; } if (HasError) { yield return "error"; yield return "invalid"; }
        if (_frozen) yield return "frozen"; if (_frozenEdge) yield return "frozen-edge"; if (_merged) yield return "merged"; if (_gridLines) yield return "grid-lines";
    }
    protected override void OnDispose()
    {
        PresentationIdentity = null;
        _validation?.Dispose(); _validation = null; ValidationSource = null;
        // Ordinary text cells have no factory-owned content, path subscriptions
        // or editor to release. Keep this dominant page-exit path as cheap as it
        // was before adding failure aggregation for custom generated content.
        if (_generated is null && _pathSubscriptions is null && !IsEditing)
        {
            _path = null; _pathSources = null; _owner = null; Column = null;
            base.OnDispose(); return;
        }
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(this, static cell => cell._owner?.CancelEditForRecycle(cell));
        cleanup.Run(this, static cell => cell.ClearPath()); _owner = null;
        cleanup.Run(this, static cell => cell.ReleaseGenerated()); Column = null;
        cleanup.Run(this, static cell => cell.DisposeBase());
        cleanup.ThrowIfAny();
    }
    private void DisposeBase() => base.OnDispose();
    protected override void OnReleaseDrawingResources() { _autoText = null; _autoFont = null; _autoWidth = 0; base.OnReleaseDrawingResources(); }
}
