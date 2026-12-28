using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Dedicated lightweight header appearance, sortable and thumb-resizable.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ResizeThumb", typeof(DrawingThumb), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_ContentPresenter", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_FilterButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("sortascending", "sortdescending", "frozen", "frozen-edge", "filtered", "dragging")]
public partial class DrawingDataGridColumnHeader : DrawingButton, IDrawingSemanticTablePartElement, IDrawingDragCaptureElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingDataGridColumnHeader);
    private static readonly BindablePropertyKey<DrawingDataGridColumnHeader, bool> CanResizeKey =
        BindableProperty<DrawingDataGridColumnHeader, bool>.CreateReadOnly(nameof(CanResize), false);
    public static readonly BindableProperty<DrawingDataGridColumnHeader, bool> CanResizeProperty = CanResizeKey.BindableProperty;
    public bool CanResize => GetValue(CanResizeProperty);
    private static readonly BindablePropertyKey<DrawingDataGridColumnHeader, bool> CanFilterKey = BindableProperty<DrawingDataGridColumnHeader, bool>.CreateReadOnly(nameof(CanFilter), false);
    public static readonly BindableProperty<DrawingDataGridColumnHeader, bool> CanFilterProperty = CanFilterKey.BindableProperty;
    public bool CanFilter => GetValue(CanFilterProperty);
    private static readonly BindablePropertyKey<DrawingDataGridColumnHeader, bool> IsFilteredKey = BindableProperty<DrawingDataGridColumnHeader, bool>.CreateReadOnly(nameof(IsFiltered), false);
    public static readonly BindableProperty<DrawingDataGridColumnHeader, bool> IsFilteredProperty = IsFilteredKey.BindableProperty;
    public bool IsFiltered => GetValue(IsFilteredProperty);
    public DrawingDataGrid? OwnerGrid => _owner;
    public DrawingDataGridColumn? Column => _column;
    private DrawingButton? _filterButton;
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.ColumnHeader;
    public IDrawingSemanticTableElement? SemanticTable => _owner;
    public int SemanticRowIndex => -1;
    public int SemanticColumnIndex => _columnIndex;
    public bool SemanticIsSelected => false;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => false;
    private DrawingDataGrid? _owner;
    private DrawingDataGridColumn? _column;
    private int _columnIndex = -1;
    private DrawingThumb? _thumb;
    private double _resizeWidth;
    private ModifierKeys _sortModifiers;

    public static readonly RoutedCommand OpenFilterCommand = new("OpenFilter", typeof(DrawingDataGridColumnHeader));
    public event EventHandler<DrawingColumnSortRequestedEventArgs>? SortRequested;

    static DrawingDataGridColumnHeader()
    {
        DrawingControlDrag.Register<DrawingDataGridColumnHeader>();
        CommandManager.RegisterClassCommandBinding(typeof(DrawingDataGridColumnHeader),
            new CommandBinding(OpenFilterCommand,
                static (_, e) => ((DrawingDataGridColumnHeader)e.Source)._filterButton?.OnClick(),
                static (_, e) => e.CanExecute = ReferenceEquals(e.Source, e.Target) &&
                    e.Source is DrawingDataGridColumnHeader { CanFilter: true, _filterButton: not null, IsInputEnabled: true }));
        InputDefaults.Register(typeof(DrawingDataGridColumnHeader), FilterBindings);
    }

    private static IEnumerable<InputBinding> FilterBindings()
    {
        // Alt was required, while Shift and either primary modifier were permitted.
        foreach (var extra in new[] { GestureModifiers.None, GestureModifiers.Shift, GestureModifiers.Primary,
            GestureModifiers.Primary | GestureModifiers.Shift })
            yield return new KeyBinding { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt | extra),
                Command = OpenFilterCommand, AllowRepeat = true };
    }
    private int? _dragPointer;
    private Point _dragStart;
    private bool _dragging;
    public bool IsPointerDragging => _dragging;
    /// <summary>Standard XAML DataGridColumnHeader :sortascending / :sortdescending for the grid's primary sort column.</summary>
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_owner is { SortColumn: { } sorted } owner && _column is not null && ReferenceEquals(sorted, _column))
            yield return owner.SortDirection == ListSortDirection.Ascending ? "sortascending" : "sortdescending";
        if (_frozen) yield return "frozen"; if (_frozenEdge) yield return "frozen-edge";
        if (IsFiltered) yield return "filtered"; if (_dragging) yield return "dragging";
    }
    private DrawingDataGridPartAppearance _appearance;
    private (uint Revision, double Height, double Width, double Chrome)? _autoMeasure;
    private bool _frozen, _frozenEdge, _templatedHeader;
    /// <summary><c>:frozen</c> in the frozen pane, <c>:frozen-edge</c> on its last column.</summary>
    internal void SetLayoutState(bool frozen, bool frozenEdge)
    {
        if (_frozen == frozen && _frozenEdge == frozenEdge) return;
        _frozen = frozen; _frozenEdge = frozenEdge; InvalidateVisual();
    }
    private void SetDragging(bool dragging) { if (_dragging == dragging) return; _dragging = dragging; InvalidateVisual(); }
    private DrawingControlDrag? _dragGesture;
    public DrawingDataGridColumnHeader()
    {
        Unloaded += (_, _) => RetireFilterEditor();
        PointerPressed += (_, args) => { if (!args.IsSecondaryMouseButton) _sortModifiers = args.Modifiers; };
        PointerPressed += (_, args) => _column?.RaiseHeaderPointer(this, args, true);
        PointerReleased += (_, args) => _column?.RaiseHeaderPointer(this, args, false);
        // The base button's activation handlers run first. A canceled/nonactivating
        // press must not lend its modifiers to a later automation invocation.
        PointerReleased += (_, args) => { if (!args.IsSecondaryMouseButton) _sortModifiers = ModifierKeys.None; };
        PointerCancelled += (_, _) => _sortModifiers = ModifierKeys.None;
        KeyUp += (_, _) => _sortModifiers = ModifierKeys.None;
        PointerPressed += (_, args) =>
        {
            if (_dragPointer is not null || _owner?.CanUserReorderColumns != true || _column?.CanUserReorder != true || !IsInputEnabled || args.X is not double x || args.Y is not double y ||
                (_dragGesture = DrawingControlDrag.Begin(this, args)) is null) return;
            _dragPointer = args.PointerId ?? 0; _dragStart = new(x, y);
        };
        PointerMoved += (_, args) =>
        {
            if (_dragPointer != (args.PointerId ?? 0) || args.X is not double x || args.Y is not double y || _owner?.Presenter is not { } presenter || _column is null) return;
            if (!_owner.CanUserReorderColumns || !_column.CanUserReorder || !IsInputEnabled) { CancelInteraction(); CancelColumnDrag(); return; }
            if (!_dragging && Math.Abs(x - _dragStart.X) + Math.Abs(y - _dragStart.Y) < 8) return;
            SetDragging(true); CancelInteraction();
            presenter.PreviewColumnDrop(_column, this, new(x, y));
        };
        PointerReleased += (_, args) =>
        {
            if (_dragGesture?.End(args) != true) return;
            if (_dragging && _owner is { } owner && _column is { } column) owner.Presenter?.CompleteColumnDrop(column);
            CancelColumnDrag();
        };
        PointerCancelled += (_, _) => CancelColumnDrag();
        Interactions.Changed += (_, _) => CancelColumnDrag();
    }
    /// <summary>
    /// The header's desired width on one line (WPF DataGridLength.Auto), with the width of everything around a plain
    /// text header's text (padding, separator, filter button) and the text block presenting it. A text block whose
    /// backend metrics are not prepared yet measures empty, so the caller sizes that text from its actual font.
    /// </summary>
    internal (double Width, double Chrome, DrawingTextBlock? Text) MeasureAutoWidth(Rect slot)
    {
        var revision = MeasureRevision;
        if (_autoMeasure is { } cached && cached.Revision == revision && cached.Height == slot.Height)
            return (cached.Width, cached.Chrome, PresentedText);

        Measure(double.PositiveInfinity, slot.Height);
        var width = DesiredSize.Width;
        var text = PresentedText;
        var chrome = text is null ? width : Math.Max(0, width - text.DesiredSize.Width);

        // The intrinsic probe uses the live header. Restore the slot's finite
        // text and child layout before the drawing traversal reaches it.
        Measure(slot.Width, slot.Height);
        Arrange(slot);
        _autoMeasure = (revision, slot.Height, width, chrome);
        return (width, chrome, text);
    }
    /// <summary>The header's desired height at its laid-out width (wrapped text grows it), restoring its layout.</summary>
    internal double MeasureAutoHeight()
    {
        var slot = LayoutRect;
        if (!IsVisible || slot.Width <= 0) return 0;
        var revision = MeasureRevision;
        if (_autoHeight is { } cached && cached.Revision == revision && cached.Width == slot.Width) return cached.Height;
        Measure(slot.Width, double.PositiveInfinity);
        var height = DesiredSize.Height;
        Measure(slot.Width, slot.Height);
        Arrange(slot);
        _autoHeight = (revision, slot.Width, height);
        return height;
    }
    private (uint Revision, double Width, double Height)? _autoHeight;
    private DrawingTextBlock? PresentedText => _templatedHeader ? null :
        TemplateNameScope?.Get<DrawingContentPresenter>("PART_ContentPresenter")?.PresentedContent as DrawingTextBlock;

    protected override void OnReleaseDrawingResources()
    {
        _autoMeasure = null; _autoHeight = null;
        base.OnReleaseDrawingResources();
    }

    internal void ClearForReuse()
    {
        _autoMeasure = null; _autoHeight = null;
        CancelColumnDrag(); _owner = null; _column = null; _columnIndex = -1; _sortModifiers = ModifierKeys.None; SetValue(CanResizeKey, false); SetValue(CanFilterKey, false); SetValue(IsFilteredKey, false);
        RaisePropertyChanged(nameof(Column)); RaisePropertyChanged(nameof(OwnerGrid)); ApplyHeaderTemplate(null); Content = null; InvalidateVisual();
    }
    internal void BindGroup(DrawingDataGrid owner, string label, int columnIndex)
    {
        ClearForReuse(); _owner = owner; _columnIndex = columnIndex; Content = label;
        _appearance.ApplyTheme(this, owner.ColumnHeaderTheme);
        Focusable = false;
    }
    private void ApplyHeaderTemplate(IDrawingDataTemplate? template)
    {
        if (template is not null) { if (!ReferenceEquals(ContentTemplate, template)) ContentTemplate = template; _templatedHeader = true; }
        else if (_templatedHeader) { ClearValue(ContentTemplateProperty); _templatedHeader = false; }
    }
    internal void Bind(DrawingDataGrid owner, DrawingDataGridColumn column, int columnIndex)
    {
        var identityChanged = !ReferenceEquals(_owner, owner) || !ReferenceEquals(_column, column);
        _owner = owner; _column = column; _columnIndex = columnIndex;
        if (identityChanged) { RaisePropertyChanged(nameof(Column)); RaisePropertyChanged(nameof(OwnerGrid)); }
        _appearance.ApplyTheme(this, column.HeaderTheme ?? owner.ColumnHeaderTheme);
        if (IsDisposed || owner.IsDisposed) return;
        SetValue(CanFilterKey, owner.CanUserFilterColumns && column.CanUserFilter && column.Binding is not null && owner.CanRequestFilter);
        var filtered = owner.ColumnFilters.Any(rule => ReferenceEquals(rule.Column, column));
        if (filtered != IsFiltered) { SetValue(IsFilteredKey, filtered); InvalidateVisual(); }
        var sortIndex = -1;
        for (var i = 0; i < owner.SortDescriptions.Count; i++) if (ReferenceEquals(owner.SortDescriptions[i].Column, column)) { sortIndex = i; break; }
        ApplyHeaderTemplate(column.HeaderTemplate);
        // A templated header receives the header data and shows sort state through :sortascending/:sortdescending.
        Content = column.HeaderTemplate is not null ? column.Header :
            (column.Header ?? "") + (sortIndex < 0 ? "" : (owner.SortDescriptions[sortIndex].Direction == ListSortDirection.Ascending ? " ↑" : " ↓") + (owner.SortDescriptions.Count > 1 ? " " + (sortIndex + 1) : ""));
        if (identityChanged) InvalidateVisual();
        Cursor = owner.CanUserSortColumns && column.CanUserSort && column.SortAccessor is not null ? CursorShape.Hand : CursorShape.Arrow;
        SetValue(CanResizeKey, column.CanUserEffectivelyResize);
    }
    /// <summary>Show the column separator the theme draws at the header's trailing edge (default false).</summary>
    public static readonly BindableProperty<DrawingDataGridColumnHeader, bool> AreSeparatorsVisibleProperty =
        BindableProperty<DrawingDataGridColumnHeader, bool>.Create(nameof(AreSeparatorsVisible), false);
    public static readonly BindableProperty<DrawingDataGridColumnHeader, Media.Brush?> SeparatorBrushProperty =
        BindableProperty<DrawingDataGridColumnHeader, Media.Brush?>.Create(nameof(SeparatorBrush), null, options: BindablePropertyOptions.AffectsRender);
    public bool AreSeparatorsVisible { get => GetValue(AreSeparatorsVisibleProperty); set => SetValue(AreSeparatorsVisibleProperty, value); }
    public Media.Brush? SeparatorBrush { get => GetValue(SeparatorBrushProperty); set => SetValue(SeparatorBrushProperty, value); }
    /// <summary>The header was clicked (left button or keyboard activation); raised before the column sorts.</summary>
    public event EventHandler<DrawingRoutedEventArgs>? LeftClick;
    public override void OnClick(ClickEventArgs? e = null)
    {
        var modifiers = _sortModifiers;
        try
        {
            base.OnClick(e);
            LeftClick?.Invoke(this, new DrawingRoutedEventArgs());
            if (!IsInputEnabled || _owner is not { IsDisposed: false } owner || _column is not { } column) return;
            var request = new DrawingColumnSortRequestedEventArgs(column, modifiers);
            SortRequested?.Invoke(this, request);
            if (!request.Handled && !request.Cancel && !IsDisposed && IsInputEnabled && !owner.IsDisposed &&
                ReferenceEquals(_owner, owner) && ReferenceEquals(_column, column))
                owner.SortHeader(column, request.Append);
        }
        finally { _sortModifiers = ModifierKeys.None; }
    }
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter) _sortModifiers = e.Modifiers; base.OnKeyDown(e);
    }
    private void CancelColumnDrag() { _owner?.Presenter?.CancelColumnDrop(); _dragPointer = null; SetDragging(false); }
    public override void OnLostFocus(EventArgs e) { CancelColumnDrag(); _sortModifiers = ModifierKeys.None; base.OnLostFocus(e); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _filterButton = e.NameScope.Find<DrawingButton>("PART_FilterButton"); if (_filterButton is not null) _filterButton.Click += FilterButtonClicked; _thumb = e.NameScope.Find<DrawingThumb>("PART_ResizeThumb");
        if (_thumb is null) return;
        _thumb.DragStarted += Started; _thumb.DragDelta += Delta;
    }
    private void Started(object? sender, DragStartedEventArgs e) => _resizeWidth = LayoutRect.Width;
    private void Delta(object? sender, DragDeltaEventArgs e)
    {
        if (IsDisposed || !IsInputEnabled || _owner?.CanUserResizeColumns != true || _column is not { CanUserResize: true } column) return;
        _resizeWidth = Math.Max(column.MinWidth, Math.Min(Math.Max(column.MinWidth, column.MaxWidth), _resizeWidth + e.HorizontalChange));
        column.Width = GridLength.Pixels(_resizeWidth);
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { RetireFilterEditor(); if (_filterButton is not null) _filterButton.Click -= FilterButtonClicked; _filterButton = null; if (_thumb is not null) { _thumb.DragStarted -= Started; _thumb.DragDelta -= Delta; } _thumb = null; base.OnTemplateRemoving(e); }
    protected override void OnDispose() { CancelColumnDrag(); RetireFilterEditor(); _owner = null; _column = null; _columnIndex = -1; _sortModifiers = ModifierKeys.None; base.OnDispose(); }
}

/// <summary>Allows an application to replace or append the proposed column sort, or handle it itself.</summary>
public sealed class DrawingColumnSortRequestedEventArgs : InteractionRequestEventArgs
{
    internal DrawingColumnSortRequestedEventArgs(DrawingDataGridColumn column, ModifierKeys modifiers) : base(modifiers)
    {
        Column = column;
        Append = (modifiers & ModifierKeys.Shift) != 0;
    }
    public DrawingDataGridColumn Column { get; }
    public bool Append { get; set; }
}
