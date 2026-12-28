using System.Collections;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless list selection. The optional template owns the viewport; data and selection outlive its containers.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingListBoxPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_ScrollViewer", typeof(DrawingScrollViewer), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingListBox : DrawingTemplatedControl, IDrawingListBox
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingListBox);
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingListBox));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingListBox));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingListBox));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingListBox));
    public static readonly RoutedCommand MoveFirstCommand = new("MoveFirst", typeof(DrawingListBox));
    public static readonly RoutedCommand MoveLastCommand = new("MoveLast", typeof(DrawingListBox));
    public static readonly RoutedCommand PageUpCommand = new("PageUp", typeof(DrawingListBox));
    public static readonly RoutedCommand PageDownCommand = new("PageDown", typeof(DrawingListBox));
    public static readonly RoutedCommand SelectCurrentCommand = new("SelectCurrent", typeof(DrawingListBox));
    public static readonly RoutedCommand SelectAllCommand = ApplicationCommands.SelectAll;
    public static readonly RoutedCommand AcceptCommand = new("Accept", typeof(DrawingListBox));

    static DrawingListBox()
    {
        DrawingScrollViewer.HorizontalScrollBarVisibilityProperty.OverrideMetadata<DrawingListBox, ScrollBarVisibility>(ScrollBarVisibility.Auto);
        SelectionKeyBindings.Register<DrawingListBox>(new SelectionKeyBindings.Entry[]
        {
            new(Key.Left, MoveLeftCommand, SelectionKeyBindings.Any),
            new(Key.Right, MoveRightCommand, SelectionKeyBindings.Any),
            new(Key.Down, MoveDownCommand, SelectionKeyBindings.Any),
            new(Key.Up, MoveUpCommand, SelectionKeyBindings.Any),
            new(Key.Home, MoveFirstCommand, SelectionKeyBindings.Any),
            new(Key.End, MoveLastCommand, SelectionKeyBindings.Any),
            new(Key.PageUp, PageUpCommand, SelectionKeyBindings.Any),
            new(Key.PageDown, PageDownCommand, SelectionKeyBindings.Any),
            new(Key.Space, SelectCurrentCommand),
            new(Key.A, SelectAllCommand, GestureModifiers.Shift, GestureModifiers.Primary),
            new(Key.Enter, AcceptCommand, SelectionKeyBindings.Any),
        }, static (list, input, _) => list.HandleKey(input),
            static (list, target, key, input) => ReferenceEquals(list, target) && list.AcceptsSelectionKey(key, input));
        FocusableProperty.OverrideMetadata<DrawingListBox, bool>(true);
        ClipToBoundsProperty.OverrideMetadata<DrawingListBox, bool>(true);
    }
    public static readonly BindableProperty<DrawingListBox, Func<object?, bool>?> ItemEnabledSelectorProperty = BindableProperty<DrawingListBox, Func<object?, bool>?>.Create(nameof(ItemEnabledSelector), null,
        propertyChanged: static (list, _, _) => list.SynchronizeContainers());
    public Func<object?, bool>? ItemEnabledSelector { get => GetValue(ItemEnabledSelectorProperty); set => SetValue(ItemEnabledSelectorProperty, value); }
    public virtual bool IsItemEnabled(int index) => index >= 0 && index < _items.Count && _items[index] is not IDrawingElement { IsInputEnabled: false } &&
        DeclaredEntry(index) is not DrawingListBoxItem { IsEnabled: false } && ItemEnabledSelector?.Invoke(_items[index]) != false;
    public static readonly BindableProperty<DrawingListBox, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingListBox, IEnumerable?>.Create(nameof(ItemsSource), null,
            validateValue: ValidateItemsSource, propertyChanged: static (list, _, _) => list.ChangeSource());
    public static readonly BindableProperty<DrawingListBox, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingListBox, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
            propertyChanging: static (owner, _, value) => DrawingItemsControl.CheckProjection(value, owner.DisplayMemberBinding),
            propertyChanged: static (list, _, _) => list._presenter?.Synchronize());
    public static readonly BindableProperty<DrawingListBox, IDrawingItemsPanelTemplate?> ItemsPanelProperty =
        BindableProperty<DrawingListBox, IDrawingItemsPanelTemplate?>.Create(nameof(ItemsPanel), null,
            propertyChanged: static (list, _, _) => list._presenter?.Synchronize(),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingListBox, SelectionMode> SelectionModeProperty =
        BindableProperty<DrawingListBox, SelectionMode>.Create(nameof(SelectionMode), SelectionMode.Single,
            validateValue: static (_, mode) => ((int)mode & ~7) == 0,
            propertyChanged: static (list, _, _) => list.NormalizeSelection());
    public static readonly BindableProperty<DrawingListBox, int> SelectedIndexProperty =
        BindableProperty<DrawingListBox, int>.Create(nameof(SelectedIndex), -1,
            coerceValue: static (list, index) => list.CoerceIndex(index),
            validateValue: static (_, index) => index >= -1,
            propertyChanged: static (list, _, index) => { if (!list._publishing) list.SetIndex(index); },
            defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingListBox, object?> SelectedItemProperty =
        BindableProperty<DrawingListBox, object?>.Create(nameof(SelectedItem), null,
            coerceValue: static (list, item) => list._publishing ? item : list.CoerceItem(item),
            propertyChanged: static (list, _, item) => { if (!list._publishing) list.RequestSelectedItem(item); },
            defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingListBox, double> ItemExtentProperty =
        BindableProperty<DrawingListBox, double>.Create(nameof(ItemExtent), 32d,
            validateValue: static (_, value) => value > 0 && !double.IsNaN(value) && !double.IsInfinity(value),
            propertyChanged: static (list, _, _) => list._presenter?.Synchronize(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingListBox, bool> AutoEstimateItemExtentProperty =
        BindableProperty<DrawingListBox, bool>.Create(nameof(AutoEstimateItemExtent), false,
            propertyChanged: static (list, _, _) => list._presenter?.Synchronize(),
            options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Measure realized vertical rows. Unseen rows use <see cref="ItemExtent"/> as their estimate.</summary>
    public bool AutoEstimateItemExtent { get => GetValue(AutoEstimateItemExtentProperty); set => SetValue(AutoEstimateItemExtentProperty, value); }
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public IDrawingItemsPanelTemplate? ItemsPanel { get => GetValue(ItemsPanelProperty); set => SetValue(ItemsPanelProperty, value); }
    public SelectionMode SelectionMode { get => GetValue(SelectionModeProperty); set => SetValue(SelectionModeProperty, value); }
    public int SelectedIndex { get => GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }
    public double ItemExtent { get => GetValue(ItemExtentProperty); set => SetValue(ItemExtentProperty, value); }
    public IReadOnlyList<int> SelectedIndexes { get; private set; } = Array.Empty<int>();
    /// <summary>The selected items in item order: one writable collection for the control's lifetime (WPF
    /// <c>ListBox.SelectedItems</c>). Adding a second item requires <see cref="SelectionMode.Multiple"/>.</summary>
    public DrawingSelectedItemCollection SelectedItems => _selectedItems ??= new(this);
    IReadOnlyList<object?> IDrawingListBox.SelectedItems => SelectedItems;
    private DrawingSelectedItemCollection? _selectedItems;
    public event EventHandler<SelectionChangedEventArgs>? SelectionChanged;
    private readonly SortedSet<int> _selected = new();
    private IList _items = Array.Empty<object?>();
    internal IEnumerable IndexedItems => _items;
    private INotifyCollectionChanged? _observed;
    private IDisposable? _sourceSubscription;
    private IDrawingListBoxPresenter? _presenter;
    private static readonly BindablePropertyKey<DrawingListBox, IDrawingScrollViewer?> ScrollKey =
        BindableProperty<DrawingListBox, IDrawingScrollViewer?>.CreateReadOnly(nameof(Scroll), null);
    public static readonly BindableProperty<DrawingListBox, IDrawingScrollViewer?> ScrollProperty = ScrollKey.BindableProperty;
    /// <summary>The scrolling viewport of the applied template (standard XAML <c>ListBox.Scroll</c>). Two template shapes
    /// are supported: the standard <c>PART_ScrollViewer</c> (<see cref="DrawingScrollViewer"/>) containing
    /// <c>PART_ItemsPresenter</c> (<see cref="DrawingItemsPresenter"/>), or the single
    /// <see cref="DrawingListBoxPresenter"/> that is both. Null before a template applies or when a custom
    /// presenter does not scroll.</summary>
    public IDrawingScrollViewer? Scroll => GetValue(ScrollProperty);
    private int _anchor = -1, _current = -1;
    protected int CurrentSelectionIndex => _current;
    protected void MoveSelectionCursor(int index) { _current = index; SynchronizeContainers(); }
    /// <summary>Publish a restored occurrence selection once, rather than once per selected row.</summary>
    protected void RestoreSelectionIndexes(IEnumerable<int> indexes)
    {
        Check(); _selected.Clear();
        foreach (var index in indexes) if (index >= 0 && index < _items.Count) _selected.Add(index);
        _anchor = _current = _selected.Count == 0 ? -1 : _selected.Max; NormalizeSelection();
    }
    private object? _pendingSelectedItem;
    private bool _publishing;
    private bool _mutatingItems;
    private readonly IDisposable _pointerHandler, _contactHandler;
    internal static readonly IDrawingDataTemplate DefaultItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = item?.ToString() });
    public DrawingListBox()
    {
        _pointerHandler = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (sender, args) =>
        {
            if (!DrawingInputRoutedEvents.IsContactPointer(args.Pointer.Device)) PointerSelect(sender, args);
        });
        _contactHandler = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.ContactTapped, PointerSelect);
    }
    internal override bool ShouldInvalidateOnPropertyChanged(BindableProperty property)
        => (!HasFrameworkStatePolicy || property != SelectedIndexProperty && property != SelectedItemProperty)
           && base.ShouldInvalidateOnPropertyChanged(property);
    private static bool SameItem(object? left, object? right) => ReferenceEquals(left, right) ||
        (left is not null && right is not null && left.GetType().IsValueType && left.Equals(right));
    private int FindItem(object? item)
    {
        for (var i = 0; i < _items.Count; i++) if (ReferenceEquals(_items[i], item)) return i;
        for (var i = 0; i < _items.Count; i++) if (Equals(_items[i], item)) return i;
        return -1;
    }
    private int CoerceIndex(int index)
    {
        if (_publishing) return index;
        if (index >= 0 && index < _items.Count) return index;
        return (SelectionMode & SelectionMode.AlwaysSelected) != 0 && _items.Count > 0 ? 0 : -1;
    }
    private object? CoerceItem(object? item)
    {
        if (_publishing || _items.Count == 0) return item;
        var index = FindItem(item);
        if (index >= 0) return _items[index];
        return (SelectionMode & SelectionMode.AlwaysSelected) != 0 && _items.Count > 0 ? _items[0] : null;
    }
    private void RequestSelectedItem(object? item)
    {
        if (item is not null && _items.Count == 0)
        {
            _pendingSelectedItem = item;
            return;
        }
        SetIndex(item is null ? -1 : FindItem(item));
    }
    private void CommitPendingSelection()
    {
        if (_pendingSelectedItem is null) return;
        var index = FindItem(_pendingSelectedItem);
        if (index < 0) return;
        _selected.Add(index);
        _anchor = _current = index;
        _pendingSelectedItem = null;
    }
    private void ChangeSource()
    {
        _semanticItemsVersion++;
        var source = EffectiveSource;
        var next = source as IList ?? source?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _items = next;
        _observed = source as INotifyCollectionChanged;
        if (_observed is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingListBox>(_observed, this, static (owner, sender, args) => owner.SourceChanged(sender, args));
        _selected.Clear(); _anchor = _current = -1;
        CommitPendingSelection();
        NormalizeSelection();
        _presenter?.Synchronize();
        OnItemsChanged();
    }
    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed || !ReferenceEquals(sender, _observed)) return;
        _semanticItemsVersion++;
        if (ActiveRows is DrawingVirtualizingItemsControl rows)
            rows.PrepareSelectorCollectionChange(sender, e);
        OnItemsSourceNotification(e);
        if (_mutatingItems) return; // The selector commits the final source and selection together.
        if (EffectiveSource is not IList) _items = EffectiveSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        int Map(int index) => DrawingCollectionChangedIndex.Map(e, index);
        var selected = _selected.Select(Map).Where(index => index >= 0 && index < _items.Count).ToArray();
        _selected.Clear(); foreach (var index in selected) _selected.Add(index);
        _anchor = Map(_anchor); _current = Map(_current);
        CommitPendingSelection();
        NormalizeSelection();
        _presenter?.Synchronize();
        OnItemsChanged();
    }
    public virtual void RefreshItems()
    {
        Check();
        _semanticItemsVersion++;
        if (EffectiveSource is not IList) _items = EffectiveSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        // Silent collection changes cannot be mapped reliably; withdraw stale occurrence selection.
        _selected.Clear(); _anchor = _current = -1;
        CommitPendingSelection();
        NormalizeSelection();
        _presenter?.Synchronize();
        _presenter?.RefreshItems();
        OnItemsChanged();
    }
    /// <summary>Selection and the indexed source have committed. Derived selectors can refresh their presentation.</summary>
    protected virtual void OnItemsChanged() { }
    /// <summary>Record occurrence changes before selection and visual presentation are reconciled.</summary>
    protected virtual void OnItemsSourceNotification(NotifyCollectionChangedEventArgs change) { }
    /// <summary>Mutate a selector's source without publishing intermediate selection/presentation.
    /// Collection notifications remain synchronous for other observers. On failure, reconcile the
    /// actual remaining source as well; this does not promise rollback of external collections.</summary>
    protected void MutateItems(Action mutation, Func<int> finalSelection)
    {
        Check();
        if (_mutatingItems) throw new InvalidOperationException("An item mutation is already in progress.");
        using var update = DrawingUpdates.Begin(this);
        var source = EffectiveSource;
        _mutatingItems = true;
        try { mutation(); }
        finally
        {
            _mutatingItems = false;
            // A collection callback may dispose the selector or replace its source.
            // ChangeSource already commits a replacement; never restore an old source's index.
            if (!IsDisposed && ReferenceEquals(source, EffectiveSource))
            {
                _semanticItemsVersion++;
                if (source is not IList) _items = source?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
                var index = finalSelection();
                _selected.Clear();
                if (index >= 0 && index < _items.Count) _selected.Add(index);
                _anchor = _current = _selected.Count == 0 ? -1 : index;
                NormalizeSelection();
                if (!IsDisposed) { _presenter?.Synchronize(); OnItemsChanged(); }
            }
        }
    }
    /// <summary>Both SelectedIndex and SelectedItem have committed, before SelectionChanged is raised.</summary>
    protected virtual void OnSelectionCommitted() { }
    private void SetIndex(int index)
    {
        Check();
        _pendingSelectedItem = null;
        _selected.Clear();
        if (index >= 0 && index < _items.Count) _selected.Add(index);
        _anchor = _current = _selected.Count == 0 ? -1 : index;
        NormalizeSelection();
    }
    /// <summary>Raised before applying a user selection. Programmatic Select and SelectAll do not raise this request.</summary>
    public event EventHandler<DrawingSelectionRequestedEventArgs>? SelectionRequested;

    internal bool RequestSelection(int index, ModifierKeys modifiers, DrawingSelectionAction? proposed = null, int column = -1)
    {
        if (IsDisposed || index < 0 || index >= _items.Count) return false;
        var action = proposed ?? DrawingSelectionRequestedEventArgs.FromModifiers(modifiers);
        if (action == DrawingSelectionAction.Replace && (SelectionMode & SelectionMode.Toggle) != 0)
            action = DrawingSelectionAction.Toggle;
        var accepted = ResolveSelection(index, modifiers, action, _anchor, column);
        if (accepted is null) return false;
        if (column >= 0) SetSelectionColumn(column);
        switch (accepted)
        {
            case DrawingSelectionAction.SelectAll: SelectAll(); break;
            case DrawingSelectionAction.MoveCurrent: _current = index; break;
            case DrawingSelectionAction.Replace: SelectCore(index, false, false, false); break;
            case DrawingSelectionAction.Toggle: Select(index, false, true); break;
            case DrawingSelectionAction.Extend: Select(index, true, false); break;
            case DrawingSelectionAction.AppendRange: Select(index, true, true); break;
            default: return false;
        }
        return !IsDisposed && index < _items.Count;
    }

    internal virtual void SetSelectionColumn(int column) { }

    internal DrawingSelectionAction? ResolveSelection(int index, ModifierKeys modifiers, DrawingSelectionAction action, int anchor, int column)
    {
        if (SelectionRequested is { } handlers)
        {
            var version = _semanticItemsVersion;
            var request = new DrawingSelectionRequestedEventArgs(action, modifiers, _items[index], index, anchor, column);
            handlers(this, request);
            if (request.Cancel || request.Handled || IsDisposed || version != _semanticItemsVersion || !IsInputEnabled) return null;
            action = request.Action;
        }
        return action;
    }

    public void Select(int index, bool extend = false, bool toggle = false)
        => SelectCore(index, extend, toggle, true);

    private void SelectCore(int index, bool extend, bool toggle, bool useMode)
    {
        Check();
        if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (!IsItemEnabled(index)) return;
        var multiple = (SelectionMode & SelectionMode.Multiple) != 0;
        if (extend && multiple)
        {
            if (_anchor < 0) _anchor = _current >= 0 ? _current : index;
            if (!toggle) _selected.Clear();
            for (var i = Math.Min(_anchor, index); i <= Math.Max(_anchor, index); i++) if (IsItemEnabled(i)) _selected.Add(i);
        }
        else
        {
            var shouldToggle = toggle || useMode && (SelectionMode & SelectionMode.Toggle) != 0;
            var wasSelected = _selected.Contains(index);
            if (!multiple || !shouldToggle) _selected.Clear();
            if (shouldToggle && wasSelected) _selected.Remove(index); else _selected.Add(index);
            _anchor = index;
        }
        _current = index;
        NormalizeSelection();
    }
    internal void SetItemSelected(int index, bool selected)
    {
        if (index < 0 || index >= _items.Count || IsDisposed) return;
        if (selected) { if ((SelectionMode & SelectionMode.Multiple) == 0) _selected.Clear(); _selected.Add(index); }
        else _selected.Remove(index);
        NormalizeSelection();
    }
    public void SelectAll()
    {
        Check();
        if ((SelectionMode & SelectionMode.Multiple) == 0) return;
        if (_selected.Count == _items.Count) return;
        for (var i = 0; i < _items.Count; i++) if (IsItemEnabled(i)) _selected.Add(i);
        NormalizeSelection();
    }
    public void ClearSelection() { Check(); _pendingSelectedItem = null; _selected.Clear(); NormalizeSelection(); }
    internal static bool SameSelectionItem(object? left, object? right) => SameItem(left, right);
    internal int LastAddedSelectionPosition { get; private set; } = -1;
    private int FindUnselectedItem(object? item)
    {
        for (var i = 0; i < _items.Count; i++) if (!_selected.Contains(i) && ReferenceEquals(_items[i], item)) return i;
        for (var i = 0; i < _items.Count; i++) if (!_selected.Contains(i) && Equals(_items[i], item)) return i;
        return -1;
    }
    private int SelectedIndexAt(int position)
    {
        foreach (var index in _selected) if (position-- == 0) return index;
        throw new ArgumentOutOfRangeException(nameof(position));
    }
    internal void AddSelectedItem(object? item)
    {
        Check();
        LastAddedSelectionPosition = -1;
        var index = FindUnselectedItem(item);
        if (index < 0) return;
        if ((SelectionMode & SelectionMode.Multiple) == 0 && _selected.Count > 0)
            throw new InvalidOperationException("SelectedItems can hold more than one item only when SelectionMode includes Multiple. Assign SelectedItem in single selection.");
        _pendingSelectedItem = null;
        _selected.Add(index); _anchor = _current = index;
        NormalizeSelection();
        if (_selected.Contains(index)) LastAddedSelectionPosition = _selected.Count(selected => selected < index);
    }
    internal bool RemoveSelectedItem(object? item)
    {
        Check();
        var found = -1;
        foreach (var index in _selected) if (ReferenceEquals(_items[index], item)) { found = index; break; }
        if (found < 0) foreach (var index in _selected) if (Equals(_items[index], item)) { found = index; break; }
        if (found < 0) return false;
        _selected.Remove(found);
        NormalizeSelection();
        return true;
    }
    internal void RemoveSelectedAt(int position)
    {
        Check();
        _selected.Remove(SelectedIndexAt(position));
        NormalizeSelection();
    }
    /// <summary>Replace one member as a single selection change: unselect it, then select the first unselected occurrence.</summary>
    internal void ReplaceSelectedItem(int position, object? item)
    {
        Check();
        var old = SelectedIndexAt(position);
        if (SameItem(_items[old], item)) return;
        _selected.Remove(old);
        var index = FindUnselectedItem(item);
        if (index >= 0) { _selected.Add(index); _anchor = _current = index; }
        NormalizeSelection();
    }
    /// <summary>Resolve the required selection after its occurrence was removed or the source reset.
    /// The preferred index is valid in the current source; the default preserves list behavior.</summary>
    protected virtual int ResolveFallbackSelectionIndex(int preferredIndex) => preferredIndex;
    private void NormalizeSelection()
    {
        _selected.RemoveWhere(index => index < 0 || index >= _items.Count);
        if ((SelectionMode & SelectionMode.Multiple) == 0 && _selected.Count > 1)
        { var first = _selected.Min; _selected.Clear(); _selected.Add(first); }
        if (_selected.Count == 0 && _items.Count > 0 && (SelectionMode & SelectionMode.AlwaysSelected) != 0)
        {
            var preferred = _current >= 0 && _current < _items.Count ? _current : 0;
            var fallback = ResolveFallbackSelectionIndex(preferred);
            _selected.Add(fallback >= 0 && fallback < _items.Count ? fallback : preferred);
        }
        PublishSelection();
    }
    private void PublishSelection()
    {
        if (_selected.Count != 0) _pendingSelectedItem = null;
        var indexes = _selected.ToArray(); var values = indexes.Select(index => _items[index]).ToArray();
        var removed = new List<object?>(); var added = new List<object?>();
        var previous = SelectedItems.Snapshot;
        if (previous.Length <= 16 && values.Length <= 16)
        {
            removed.AddRange(previous);
            foreach (var value in values)
            { var found = removed.FindIndex(old => SameItem(old, value)); if (found >= 0) removed.RemoveAt(found); else added.Add(value); }
        }
        else
        {
            var counts = new Dictionary<object, int>(SelectionItemComparer.Instance);
            foreach (var value in previous) { var key = value ?? NullSelectionKey; counts.TryGetValue(key, out var count); counts[key] = count + 1; }
            foreach (var value in values)
            {
                var key = value ?? NullSelectionKey;
                if (counts.TryGetValue(key, out var count) && count > 0) counts[key] = count - 1; else added.Add(value);
            }
            for (var i = previous.Length - 1; i >= 0; i--)
            {
                var value = previous[i]; var key = value ?? NullSelectionKey;
                if (counts.TryGetValue(key, out var count) && count > 0) { removed.Add(value); counts[key] = count - 1; }
            }
            removed.Reverse();
        }
        var indexesChanged = !SelectedIndexes.SequenceEqual(indexes);
        var valuesChanged = removed.Count != 0 || added.Count != 0;
        SelectedIndexes = Array.AsReadOnly(indexes); SelectedItems.Update(values);
        _publishing = true;
        try
        {
            SelectedIndex = indexes.Length == 0 ? -1 : indexes[0];
            SelectedItem = values.Length == 0 ? _pendingSelectedItem : values[0];
        }
        finally { _publishing = false; }
        SynchronizeContainers();
        OnSelectionCommitted();
        // A virtual selection can change without changing any realized row.
        if (indexesChanged && VisualRoot is DrawingScene scene) scene.InvalidateSemanticSnapshot();
        if (indexesChanged) RaisePropertyChanged(nameof(SelectedIndexes));
        SelectedItems.RaiseChanged();
        if (indexesChanged || valuesChanged) RaisePropertyChanged(nameof(SelectedItems));
        if (valuesChanged) SelectionChanged?.Invoke(this, new(removed, added));
    }
    private static readonly object NullSelectionKey = new();
    private sealed class SelectionItemComparer : IEqualityComparer<object>
    {
        internal static readonly SelectionItemComparer Instance = new();
        public new bool Equals(object? left, object? right) => SameItem(left, right);
        public int GetHashCode(object value) => value.GetType().IsValueType ? value.GetHashCode() : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
    internal virtual void SynchronizeContainers() => _presenter?.SynchronizeContainers();
    /// <summary>The row container for generated items; derived selectors (TabStrip) return their own item type.</summary>
    protected internal virtual DrawingListBoxItem CreateItemContainer() => new();
    internal bool IsIndexSelected(int index) => _selected.Contains(index);
    protected virtual void PointerSelect(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || args.Pointer.Button != MouseButton.Left && args.Pointer.Device == PointerDeviceType.Mouse) return;
        for (var element = args.OriginalSource as IDrawingElement; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
        {
            if (element is not IDrawingListBoxItem && (element is IDrawingPointerInputOwner || element.Focusable)) return;
            if (element is IDrawingListBoxItem item && item.ItemIndex >= 0 && item.ItemIndex < _items.Count && item.IsInputEnabled)
            {
                // Nested controls get their own input; clicking a passive item presentation selects the row.
                if (RequestSelection(item.ItemIndex, args.Pointer.Modifiers)) Focus();
                args.Handled = true; return;
            }
        }
    }
    internal virtual bool AcceptsSelectionKey(Key key, KeyEventArgs? input) => IsFocused;
    protected virtual bool IsKeyboardNavigationHorizontal => false;
    protected virtual void HandleKey(KeyEventArgs e)
    {
        if (_items.Count == 0 || (e.Modifiers & ModifierKeys.Alt) != 0) return;
        var command = e.Modifiers.HasPrimary();
        var shift = (e.Modifiers & ModifierKeys.Shift) != 0;
        if (SelectionKeyBindings.ActionKey(e) == Key.A)
        {
            if ((SelectionMode & SelectionMode.Multiple) == 0) return;
            RequestSelection(_current >= 0 ? _current : 0, e.Modifiers, DrawingSelectionAction.SelectAll);
            e.Handled = true; return;
        }
        if (SelectionKeyBindings.ActionKey(e) == Key.Space)
        { if (!e.IsRepeat) RequestSelection(_current >= 0 ? _current : SelectedIndex >= 0 ? SelectedIndex : 0, e.Modifiers); e.Handled = true; return; }
        var current = _current >= 0 ? _current : SelectedIndex;
        // A horizontal list moves with Left/Right (mirrored right to left) and leaves Up/Down to its surroundings.
        var horizontal = _presenter is DrawingListBoxPresenter { Items: DrawingVirtualizingItemsControl { IsHorizontal: true } } horizontalPresenter
            ? horizontalPresenter : null;
        var horizontalKeys = IsKeyboardNavigationHorizontal || horizontal is not null;
        var rtl = FlowDirection == DrawingFlowDirection.RightToLeft;
        var next = !horizontalKeys ? Key.Down : rtl ? Key.Left : Key.Right;
        var previous = !horizontalKeys ? Key.Up : rtl ? Key.Right : Key.Left;
        var page = horizontal is not null
            ? Math.Max(1, (int)(horizontal.ViewportWidth / Math.Max(1, horizontal.ExtentWidth / Math.Max(1, _items.Count))))
            : Math.Max(1, (int)((_presenter?.ViewportHeight ?? LayoutRect.Height) / ItemExtent));
        var key = SelectionKeyBindings.ActionKey(e) == next ? Key.Down : SelectionKeyBindings.ActionKey(e) == previous ? Key.Up : horizontalKeys && SelectionKeyBindings.ActionKey(e) is Key.Up or Key.Down ? Key.None : SelectionKeyBindings.ActionKey(e);
        var index = key switch
        {
            Key.Down => current < 0 ? 0 : Math.Min(_items.Count - 1, current + 1),
            Key.Up => current < 0 ? _items.Count - 1 : Math.Max(0, current - 1),
            Key.Home => 0, Key.End => _items.Count - 1,
            Key.PageDown => current < 0 ? 0 : Math.Min(_items.Count - 1, current + page),
            Key.PageUp => current < 0 ? 0 : Math.Max(0, current - page),
            _ => -1
        };
        if (index < 0) return;
        var direction = key is Key.Up or Key.End or Key.PageUp ? -1 : 1;
        while (index >= 0 && index < _items.Count && !IsItemEnabled(index)) index += direction;
        if (index < 0 || index >= _items.Count) { e.Handled = true; return; }
        if (RequestSelection(index, e.Modifiers, command && !shift ? DrawingSelectionAction.MoveCurrent : null))
            ScrollIntoView(index);
        e.Handled = true;
    }
    public virtual void ScrollIntoView(int index)
    {
        Check();
        if (index < 0 || index >= _items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        _presenter?.ScrollIntoView(index);
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _presenter = e.NameScope.Find<IDrawingListBoxPresenter>("PART_ItemsPresenter");
        SetValue(ScrollKey, e.NameScope.Find<DrawingScrollViewer>("PART_ScrollViewer") ?? _presenter as IDrawingScrollViewer ??
            (_presenter as DrawingItemsPresenter)?.ScrollOwner);
        if (_presenter is { } presenter)
        {
            var context = new PresentationContext(this);
            _presentation = DrawingPresenterAttachment.Attach(this, presenter, () =>
            { if (ReferenceEquals(_presenter, presenter)) _presenter = null; context.Dispose(); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        _presenter = null;
        SetValue(ScrollKey, null);
        var presentation = _presentation; _presentation = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Dispose(presentation); cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    private void Check() { if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingListBox)); }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (IsDisposed || _publishing || property != SelectedIndexProperty && property != SelectedItemProperty) return;
        // A SelectionChanged handler can select again while the initiating property's setter is guarded against reentry.
        var index = _selected.Count == 0 ? -1 : _selected.Min;
        var item = index < 0 ? _pendingSelectedItem : _items[index];
        if (SelectedIndex != index || !SameItem(SelectedItem, item)) PublishSelection();
    }
    protected override void OnDispose()
    {
        _pointerHandler.Dispose(); _contactHandler.Dispose(); DisposeDeclaredItems();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _observed = null; _items = Array.Empty<object?>(); _selected.Clear(); _pendingSelectedItem = null;
        SelectedIndexes = Array.Empty<int>(); _selectedItems?.Detach();
        base.OnDispose();
    }
}
