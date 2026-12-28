using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Replaceable template container for one realized tree header; no hierarchy state lives in the row.</summary>
[DrawingPseudoClasses("expanded", "pressed", "selected", "tree-select-label")]
public partial class DrawingTreeViewRow : DrawingContentControl, IDrawingDragCaptureElement, IDrawingTreeRowElement
{
    private IDrawingTreeViewPresentationContext? _context;
    private readonly DrawingTreeRow? _row;
    public DrawingTreeRow? Row => _row;
    internal bool IsTreeSelectRow =>
        SemanticSelectionOwner is DrawingTreeView tree && DrawingTreeSelect.IsPopupTree(tree);
    public override bool IsInputEnabled => base.IsInputEnabled && (_row is null || _context?.IsEnabled(_row) == true);
    private static readonly BindablePropertyKey<DrawingTreeViewRow, bool> HasChildrenKey =
        BindableProperty<DrawingTreeViewRow, bool>.CreateReadOnly(nameof(HasChildren), false);
    public static readonly BindableProperty<DrawingTreeViewRow, bool> HasChildrenProperty = HasChildrenKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingTreeViewRow, Thickness> IndentKey =
        BindableProperty<DrawingTreeViewRow, Thickness>.CreateReadOnly(nameof(Indent), Thickness.Zero);
    public static readonly BindableProperty<DrawingTreeViewRow, Thickness> IndentProperty = IndentKey.BindableProperty;
    public static readonly BindableProperty<DrawingTreeViewRow, bool> IsExpandedProperty =
        BindableProperty<DrawingTreeViewRow, bool>.Create(nameof(IsExpanded), false,
            propertyChanged: static (row, _, value) => { if (row._row is { } item) row._context?.SetExpanded(item, value); }, defaultBindingMode: BindingMode.TwoWay);
    public bool HasChildren => GetValue(HasChildrenProperty);
    public Thickness Indent => GetValue(IndentProperty);
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    private int? _dragPointer;
    private Point _dragStart;
    public bool IsPointerDragging { get; private set; }
    public DrawingTreeViewRow()
    {
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            var pointer = args.Pointer;
            if (IsInputEnabled && (pointer.Button == MouseButton.Left || pointer.Device != PointerDeviceType.Mouse && pointer.Button == MouseButton.None))
                SetPressed(true);
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) => { if (args.Pointer.IsPrimaryPress) SetPressed(false); }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => SetPressed(false), handledEventsToo: true);
        Unloaded += (_, _) => SetPressed(false);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (_context?.IsReorderEnabled != true || args.Pointer.Device != PointerDeviceType.Mouse || args.Pointer.Button != MouseButton.Left || args.GetPosition(_context.Scope) is not Point p) return;
            if (!DrawingInputOwnership.BelongsTo(args.OriginalSource, this)) return;
            _dragPointer = args.Pointer.PointerId ?? 0; _dragStart = p;
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerMoved, (_, args) =>
        {
            if (_dragPointer != (args.Pointer.PointerId ?? 0) || _context is not { IsActive: true } || args.GetPosition(_context.Scope) is not Point p) return;
            if (Math.Abs(p.X - _dragStart.X) + Math.Abs(p.Y - _dragStart.Y) >= 8) IsPointerDragging = true;
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) =>
        {
            if (!args.Pointer.IsPrimaryPress || _dragPointer != (args.Pointer.PointerId ?? 0)) return;
            var dragging = IsPointerDragging; _dragPointer = null;
            try { if (dragging && _row is { } item) args.Handled |= _context?.Drop(item, args) == true; }
            finally { IsPointerDragging = false; }
        }, handledEventsToo: true);
        DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => { _dragPointer = null; IsPointerDragging = false; }, handledEventsToo: true);
        Unloaded += (_, _) => { _dragPointer = null; IsPointerDragging = false; };
    }
    /// <summary>Creates a default header for a borrowed row occurrence. The active template owns this visual.</summary>
    public DrawingTreeViewRow(IDrawingTreeViewPresentationContext context, DrawingTreeRow row) : this()
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (row is null) throw new ArgumentNullException(nameof(row));
        if (!context.IsCurrent(row)) throw new ArgumentException("Row is not in the active projection.", nameof(row));
        _context = context;
        SetValue(HasChildrenKey, row.HasChildren); SetValue(IndentKey, new Thickness(row.Depth * 20, 0, 0, 0));
        IsExpanded = context.IsExpanded(row);
        _row = row;
        if (context.Scope is DrawingTreeView { AlternationCount: > 0 } tree)
            DrawingItemsControl.UpdateAlternation(this, row.PositionInSet - 1, tree.AlternationCount);
        // Owner input enablement is inherited live, not copied into a permanent local false.
        if (row.Item is DrawingTreeViewItem node) IsEnabled = node.IsEnabled;
        context.Changed += SelectionChanged;
    }
    internal override object? PresentationContent => _row is null ? base.PresentationContent : _row.Header;
    internal override IDrawingDataTemplate? PresentationTemplate => _row is null ? base.PresentationTemplate : _row.HeaderTemplate;
    internal override bool IsPresentationBorrowedData => _row?.Item is not DrawingTreeViewItem;
    private void SelectionChanged(object? sender, EventArgs e) => InvalidateVisual();
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (_row is { } row && SemanticSelectionOwner is DrawingTreeView tree && DrawingTreeSelect.UsesDefaultPopupLabel(tree, row))
            yield return "tree-select-label";
        if (_row is not null && _context?.IsSelected(_row) == true) yield return "selected";
        if (_pressed) yield return "pressed";
        if (IsExpanded) yield return "expanded";
    }
    private bool _pressed;
    private void SetPressed(bool pressed)
    {
        if (_pressed == pressed || pressed && IsDisposed) return;
        _pressed = pressed;
        if (!IsDisposed) InvalidateVisual();
    }
    protected override void OnEffectiveInputStateChanged()
    {
        if (!IsInputEnabled) _pressed = false;
        base.OnEffectiveInputStateChanged();
    }
    protected override void OnDispose()
    { var context = _context; _context = null; if (context is not null) context.Changed -= SelectionChanged; base.OnDispose(); }
}
