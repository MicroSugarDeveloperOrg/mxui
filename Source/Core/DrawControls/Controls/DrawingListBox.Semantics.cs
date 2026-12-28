using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingListBox : IDrawingSemanticVirtualSelection, IDrawingSemanticVisibility
{
    private long _semanticItemsVersion;
    public long SemanticItemsVersion => _semanticItemsVersion;
    public Func<object?, string?>? SemanticItemNameSelector { get; set; }
    public virtual bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        item = default;
        if (IsDisposed || index < 0 || index >= _items.Count) return false;
        var value = _items[index];
        item = new(SemanticItemNameSelector?.Invoke(value) ?? (value as DrawingTabItem)?.Header as string ?? (value as string) ??
            (value as IDrawingSemanticElement)?.SemanticName ?? string.Empty,
            IsInputEnabled && IsItemEnabled(index), IsSemanticItemSelected(index),
            SemanticRole == DrawingSemanticRole.Tab ? DrawingSemanticRole.TabItem : DrawingSemanticRole.ListItem);
        return true;
    }
    public bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection) => SelectSemanticIndex(index, selected, addToSelection, false);
    public bool RealizeSemanticVirtualItem(int index) => GetSemanticItem(index) is not null;
    public bool ExpandSemanticVirtualItem(int index, bool expanded) => false;
    public virtual bool SetSemanticSelectionAll(bool selected)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || selected && !SemanticCanSelectMultiple || !selected && SemanticIsSelectionRequired) return false;
        using var update = DrawingUpdates.Begin(this);
        RestoreSelectionIndexes(selected ? Enumerable.Range(0, _items.Count).Where(IsItemEnabled) : Array.Empty<int>());
        return !IsDisposed;
    }
    public static readonly BindableProperty<DrawingListBox, string?> AutomationNameProperty =
        BindableProperty<DrawingListBox, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public virtual DrawingSemanticRole SemanticRole => DrawingSemanticRole.List;
    public virtual string? SemanticName => AutomationName;
    public virtual bool IsSemanticEnabled => IsInputEnabled;
    public virtual bool IsSemanticVisible => TemplatedParent is not IDrawingSemanticTemplateItemsOwner { HidesTemplateItemSemantics: true };
    public virtual bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled && Focus();
    public virtual int SemanticItemCount => _items.Count;
    public virtual bool SemanticCanSelectMultiple => (SelectionMode & SelectionMode.Multiple) != 0;
    public virtual bool SemanticIsSelectionRequired => (SelectionMode & SelectionMode.AlwaysSelected) != 0;
    public virtual IReadOnlyList<int> SemanticSelectedIndexes => SelectedIndexes;
    public virtual int SemanticFocusedIndex => CurrentSelectionIndex;
    public virtual IDrawingSemanticSelectionItemElement? GetSemanticItem(int index)
    {
        if (IsDisposed || index < 0 || index >= _items.Count) return null;
        return _presenter?.GetSemanticItem(index);
    }
    internal virtual bool IsSemanticItemSelected(int index) => IsIndexSelected(index);
    internal virtual bool InvokeSemanticItem(int index) => SelectSemanticIndex(index, true, false);
    internal virtual bool SelectSemanticIndex(int index, bool selected, bool add, bool reveal = true)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || index < 0 || index >= _items.Count ||
            !IsItemEnabled(index) || add && !SemanticCanSelectMultiple && !IsIndexSelected(index) && _selected.Count > 0 ||
            !selected && SemanticIsSelectionRequired && IsIndexSelected(index) && _selected.Count == 1) return false;
        using var update = DrawingUpdates.Begin(this);
        if (selected && !add) RestoreSelectionIndexes(new[] { index }); else SetItemSelected(index, selected);
        if (IsDisposed) return false;
        if (selected && reveal) { MoveSelectionCursor(index); ScrollIntoView(index); Focus(); }
        var accepted = !IsDisposed && IsIndexSelected(index) == selected;
        if (accepted) OnSemanticSelectionApplied(index, selected);
        return accepted;
    }
    /// <summary>Runs after an accepted assistive-technology selection, including an already selected item.</summary>
    protected virtual void OnSemanticSelectionApplied(int index, bool selected) { }
}

public partial class DrawingListBoxItem : IDrawingSemanticSelectionItemElement, IDrawingSemanticVisibility
{
    public virtual DrawingSemanticRole SemanticRole => DrawingSemanticRole.ListItem;
    public static readonly BindableProperty<DrawingListBoxItem, string?> AutomationNameProperty =
        BindableProperty<DrawingListBoxItem, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public virtual string? SemanticName => AutomationName ??
        (((_context is { IsActive: true } context ? context.Scope as DrawingListBox : null) ?? _owner)?.SemanticItemNameSelector?.Invoke(Item)) ?? Item as string;
    public virtual bool IsSemanticEnabled => IsInputEnabled;
    public bool IsSemanticVisible => _context?.IsSemanticVisible ?? _owner?.IsSemanticVisible != false;
    public IDrawingSemanticSelectionElement? SemanticSelectionOwner => _context?.SelectionOwner ?? _owner;
    public int SemanticItemIndex => ItemIndex;
    public virtual bool SemanticIsSelected => SemanticSelectionOwner is DrawingListBox list
        ? list.IsSemanticItemSelected(ItemIndex) : _context?.IsSelected(ItemIndex) == true;
    public virtual bool SelectSemantic(bool selected, bool addToSelection = false) => !IsDisposed && IsVisible && IsInputEnabled &&
        (_context?.SelectSemantic(ItemIndex, selected, addToSelection) ?? _owner?.SelectSemanticIndex(ItemIndex, selected, addToSelection)) == true;
    public virtual bool InvokeSemantic() => !IsDisposed && IsVisible && IsInputEnabled &&
        (SemanticSelectionOwner is DrawingListBox list ? list.InvokeSemanticItem(ItemIndex) : SelectSemantic(true));
}

public partial class DrawingTabControl
{
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.Tab;
    public override bool SemanticCanSelectMultiple => false;
    public override IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) =>
        !IsDisposed && index >= 0 ? _strip?.GetSemanticItem(index) : null;
}
public partial class DrawingTabHeader : IDrawingSemanticSelectionItemElement
{
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.TabItem;
    public IDrawingSemanticSelectionElement? SemanticSelectionOwner => _owner?.SelectionOwner;
    public int SemanticItemIndex => ItemIndex;
    public bool SemanticIsSelected => _owner?.SelectedIndex == ItemIndex;
    public bool SelectSemantic(bool selected, bool addToSelection = false) => !IsDisposed && IsVisible && IsInputEnabled &&
        _owner?.SelectSemanticIndex(ItemIndex, selected, addToSelection) == true;
    public override bool InvokeSemantic() => SelectSemantic(true);
}
