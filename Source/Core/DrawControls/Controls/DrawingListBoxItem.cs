using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless generated selection container. Item remains borrowed even when it is a drawing element.</summary>
[DrawingPseudoClasses("pressed", "selected")]
public partial class DrawingListBoxItem : DrawingItemContainer, IDrawingListBoxItem
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingListBoxItem);
    public static readonly BindableProperty<DrawingListBoxItem, bool> IsSelectedProperty =
        BindableProperty<DrawingListBoxItem, bool>.Create(nameof(IsSelected), false,
            propertyChanged: static (item, _, value) => item.SelectionChanged(value),
            defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsRender);
    public bool IsSelected { get => GetValue(IsSelectedProperty); set => SetValue(IsSelectedProperty, value); }
    public int ItemIndex { get; internal set; } = -1;
    private DrawingListBox? _owner;
    private IDrawingListBoxPresentationContext? _context;
    private IDrawingDataTemplate? _itemTemplate;
    private bool _active, _synchronizing;
    internal override object? PresentationContent => _active ? Item : base.PresentationContent;
    internal override IDrawingDataTemplate? PresentationTemplate => _active ? _itemTemplate : base.PresentationTemplate;
    internal override bool IsPresentationBorrowedData => _active;
    // ListBoxItem :pressed — primary press not handled by inner content, until release/cancel.
    // Scene pointer capture routes the release back through this item even when it ends outside.
    private readonly IDisposable _pressHandler, _releaseHandler, _cancelHandler;
    private bool _pressed;
    public DrawingListBoxItem()
    {
        _pressHandler = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            var pointer = args.Pointer;
            if (IsInputEnabled && (pointer.Button == MicroSugar.Mxui.Input.MouseButton.Left ||
                pointer.Device != MicroSugar.Mxui.Input.PointerDeviceType.Mouse && pointer.Button == MicroSugar.Mxui.Input.MouseButton.None))
                SetPressed(true);
        });
        _releaseHandler = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerReleased, (_, args) => { if (args.Pointer.IsPrimaryPress) SetPressed(false); }, handledEventsToo: true);
        _cancelHandler = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerCancelled, (_, _) => SetPressed(false), handledEventsToo: true);
    }
    private void SetPressed(bool pressed)
    {
        if (_pressed == pressed || pressed && IsDisposed) return;
        _pressed = pressed;
        InvalidateItemState();
    }
    private void InvalidateItemState()
    {
        if (IsDisposed) return;
        // Built-in items paint the effective style. Custom painters can read
        // selection or press state directly and retain the full notification.
        if (HasFrameworkStatePolicy) InvalidateStyleStates();
        else InvalidateVisual();
    }
    protected override void OnEffectiveInputStateChanged()
    {
        if (!IsInputEnabled) _pressed = false;
        base.OnEffectiveInputStateChanged();
    }
    // A newly mounted row has no index until the presenter synchronizes its containers.
    // Keep the owner policy live; the snapshot is only for notifying descendants.
    private bool _publishedItemEnabled = true;
    private bool IsItemInputEnabled => ItemIndex < 0 ||
        (((_context is { IsActive: true } context ? context.Scope as DrawingListBox : null) ?? _owner)?.IsItemEnabled(ItemIndex) ?? true);
    public override bool IsInputEnabled => base.IsInputEnabled && IsItemInputEnabled;
    internal void SetOwner(DrawingListBox owner) => _owner = owner;
    internal void SetContext(IDrawingListBoxPresentationContext context) { _owner = null; _context = context; }
    internal void SynchronizeSelection(bool selected)
    {
        var enabled = IsItemInputEnabled;
        if (_publishedItemEnabled != enabled)
        {
            _publishedItemEnabled = enabled;
            NotifyDescendantInputStateChanged();
        }
        InvalidateItemState();
        if (IsSelected == selected && GetValueSource(IsSelectedProperty) == ValueSource.Local) return;
        _synchronizing = true;
        try { IsSelected = selected; }
        finally { _synchronizing = false; }
    }
    private void SelectionChanged(bool selected)
    {
        if (!_synchronizing && ItemIndex >= 0)
        { if (_context is not null) _context.SetSelected(ItemIndex, selected); else _owner?.SetItemSelected(ItemIndex, selected); }
        InvalidateVisual();
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsSelected) yield return "selected";
        if (_pressed) yield return "pressed";
    }
    internal override void Activate(object? item, IDrawingDataTemplate template)
    {
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingListBoxItem));
        if (_active) throw new InvalidOperationException("An active list item cannot be reused.");
        Item = item;
        DataContext = item;
        _itemTemplate = ReferenceEquals(template, DrawingListBox.DefaultItemTemplate) ? null : template;
        _active = true;
        RefreshPresentation();
    }
    internal override void Deactivate()
    {
        SetPressed(false);
        _owner = null; _context = null;
        ItemIndex = -1;
        SynchronizeSelection(false);
        _active = false;
        _itemTemplate = null;
        Item = null;
        DataContext = null;
        RefreshPresentation();
    }
    internal override bool CanRecycle => !IsDisposed && VisualParent is null && LogicalParent is null &&
        StyleClasses.Count == 0 && !HasPropertyStateOutside(DataContextProperty, TemplateProperty, IsSelectedProperty);
    protected override void OnDispose()
    {
        _pressed = false;
        _pressHandler.Dispose(); _releaseHandler.Dispose(); _cancelHandler.Dispose();
        _owner = null; _context = null;
        Item = null;
        _itemTemplate = null;
        _active = false;
        base.OnDispose();
    }
}
