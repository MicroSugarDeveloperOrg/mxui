using System.Collections;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless hierarchical selection, using retained scene-local popup and virtualized rows.
/// Hierarchy/labels are typed delegates or explicit nodes, never CLR reflection.</summary>
[MicroSugar.Mxui.Markup.ContentProperty(nameof(Items))]
[DrawingTemplateContract]
[DrawingTemplatePart("PART_DropDownButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("dropdown-open", "placeholder-shown")]
public class DrawingTreeSelect : DrawingTemplatedControl, IDrawingTreeSelect, IDrawingSemanticExpandCollapseElement, IDrawingSemanticValueElement, IDrawingSemanticSelectionProjection, IDrawingAsyncTree
{
    public static readonly BindableProperty<DrawingTreeSelect, IEnumerable?> ItemsSourceProperty = BindableProperty<DrawingTreeSelect, IEnumerable?>.Create(nameof(ItemsSource), null, propertyChanged: static (c, _, _) => c.SourceChanged());
    public static readonly BindableProperty<DrawingTreeSelect, IDrawingTreeDataTemplate?> ItemTemplateProperty = BindableProperty<DrawingTreeSelect, IDrawingTreeDataTemplate?>.Create(nameof(ItemTemplate), null, propertyChanged: static (c, _, _) => c.SourceChanged());
    public static readonly BindableProperty<DrawingTreeSelect, object?> SelectedItemProperty = BindableProperty<DrawingTreeSelect, object?>.Create(nameof(SelectedItem), null, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (c, _, _) => c.SelectedChanged());
    public static readonly BindableProperty<DrawingTreeSelect, bool> IsDropDownOpenProperty = BindableProperty<DrawingTreeSelect, bool>.Create(nameof(IsDropDownOpen), false, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (c, _, _) => c.SynchronizePopup());
    public static readonly BindableProperty<DrawingTreeSelect, string> SearchTextProperty = BindableProperty<DrawingTreeSelect, string>.Create(nameof(SearchText), "", validateValue: static (_, v) => v is not null, propertyChanged: static (c, _, _) => c.RefreshItems());
    public static readonly BindableProperty<DrawingTreeSelect, bool> IsLeafSelectionOnlyProperty = BindableProperty<DrawingTreeSelect, bool>.Create(nameof(IsLeafSelectionOnly), false);
    public static readonly BindableProperty<DrawingTreeSelect, string?> PlaceholderTextProperty = BindableProperty<DrawingTreeSelect, string?>.Create(nameof(PlaceholderText), null,
        propertyChanged: static (picker, _, _) => { picker.RefreshLabel(); picker.InvalidateStyleStates(); picker.RefreshPopupAccessibility(); });
    public static readonly BindableProperty<DrawingTreeSelect, string?> AutomationNameProperty =
        BindableProperty<DrawingTreeSelect, string?>.Create(nameof(AutomationName), null,
            propertyChanged: static (picker, _, _) => picker.RefreshPopupAccessibility(), options: BindablePropertyOptions.AffectsRender);
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingTreeSelect, double> MaxDropDownHeightProperty = BindableProperty<DrawingTreeSelect, double>.Create(nameof(MaxDropDownHeight), 280, validateValue: static (_, v) => DrawingRangeBase.Positive(v), propertyChanged: static (c, _, _) => c.RefreshItems());
    public static readonly BindableProperty<DrawingTreeSelect, IDrawingTemplate?> DropDownTemplateProperty =
        BindableProperty<DrawingTreeSelect, IDrawingTemplate?>.Create(nameof(DropDownTemplate), null,
            propertyChanged: static (c, _, value) => { if (value is null) c._body.ClearValue(TemplateProperty); else c._body.Template = value; });
    private static readonly BindablePropertyKey<DrawingTreeSelect, string> SelectionTextKey = BindableProperty<DrawingTreeSelect, string>.CreateReadOnly(nameof(SelectionText), "", options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTreeSelect, string> SelectionTextProperty = SelectionTextKey.BindableProperty;
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public IDrawingTreeDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public object? SelectedItem { get => GetValue(SelectedItemProperty); set => SetValue(SelectedItemProperty, value); }
    public bool IsDropDownOpen { get => GetValue(IsDropDownOpenProperty); set { SetValue(IsDropDownOpenProperty, value); if (!value) _popup.Close(); } }
    public string SearchText { get => GetValue(SearchTextProperty); set => SetValue(SearchTextProperty, value); }
    public bool IsLeafSelectionOnly { get => GetValue(IsLeafSelectionOnlyProperty); set => SetValue(IsLeafSelectionOnlyProperty, value); }
    public string? PlaceholderText { get => GetValue(PlaceholderTextProperty); set => SetValue(PlaceholderTextProperty, value); }
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public double MaxDropDownHeight { get => GetValue(MaxDropDownHeightProperty); set => SetValue(MaxDropDownHeightProperty, value); }
    /// <summary>Structure for a DrawingDropDownPresenter, also used by Cascader.</summary>
    public IDrawingTemplate? DropDownTemplate { get => GetValue(DropDownTemplateProperty); set => SetValue(DropDownTemplateProperty, value); }
    public string SelectionText => GetValue(SelectionTextProperty);
    public IReadOnlyList<object?> SelectedPath { get; private set; } = Array.Empty<object?>();
    public DrawingTreeViewItemCollection Items { get; }
    public Func<object?, string?>? DisplayMember { get; set; }
    public Func<object, bool>? HasUnloadedChildren { get; set; }
    public Func<object, CancellationToken, Task<IEnumerable?>>? LoadChildrenAsync { get; set; }
    public IMxuiDispatcher? Dispatcher { get; set; }
    public Exception? LoadError { get; private set; }
    public event EventHandler? SelectionChanged;
    public event EventHandler? LoadCompleted;
    private IDisposable? _sourceSubscription;
    private readonly DrawingPopup _popup;
    private readonly DrawingDropDownPresenter _body = new();
    private readonly DrawingTextBox _search = new();
    private DrawingElement? _presenter;
    private DrawingButton? _toggle;
    private DrawingTreeView? _tree;
    private (object? Selection, string Search, double Offset)? _popupScroll;
    private object? _pendingItem;
    private bool _syncing, _pendingClose;
    private long _sourceRevision;
    private readonly IDisposable _popupKeys, _released, _contact;
    private CancellationTokenSource _loads = new();
    private ConditionalWeakTable<object, LoadState> _loaded = new();
    private readonly SemaphoreSlim _loadBudget = new(2, 2);
    private DrawingTreeDataTemplate? _hierarchyTemplate;
    private sealed class LoadState { internal object?[]? Children; internal Task<bool>? Operation; }
    protected IEnumerable Source => ItemsSource ?? Items;
    public DrawingTreeSelect()
    {
        _search.SetControlText(DrawingTextBox.PlaceholderProperty,"Common.Search");
        _search.SetControlText(DrawingTextBox.AutomationNameProperty, "Common.Search");
        Focusable = true; Items = new(this); Items.CollectionChanged += ItemsChanged;
        _popup = new DrawingPopup { Content = _body, PlacementTarget = this };
        LogicalOnlyChildren.Add(_popup); _body.SetSearch(_search); _search.TextChanged += SearchChanged;
        _popup.Closed += PopupClosed;
        _popup.Closing += SavePopupScroll;
        _popupKeys = DrawingTree.AddHandler(_popup, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (args.Key.IsComposing || _search.EditingState?.Composition is not null) return;
            var search = DrawingInputOwnership.BelongsTo(args.OriginalSource, _search);
            var navigation = IsPopupNavigationSource(args.OriginalSource);
            if (!search && !navigation) return;
            args.Handled = ControlKeyMap.Forward(this, args.Key, TogglePopupCommand) ||
                ControlKeyMap.Forward(this, args.Key, search ? FocusTreeCommand : CommitTreeCommand);
        });
        _released = DrawingTree.AddHandler(_body, DrawingInputRoutedEvents.PointerReleased, (sender, args) =>
        {
            if (args.Pointer.IsPrimaryPress && !args.Pointer.IsOutsidePointerTarget &&
                !DrawingInputRoutedEvents.IsContactPointer(args.Pointer.Device)) ActivatePointerItem(sender, args);
        }, handledEventsToo: true);
        _contact = DrawingTree.AddHandler(_body, DrawingInputRoutedEvents.ContactTapped, ActivatePointerItem, handledEventsToo: true);
    }

    private void ActivatePointerItem(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (_pendingItem is not { } pending || args.Pointer.Device == PointerDeviceType.Mouse &&
            args.Pointer.Button != MouseButton.Left) return;
        for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, _body); node = node.VisualParent)
        {
            if (node is DrawingTreeViewRow or DrawingListBoxItem)
            {
                var item = node is DrawingTreeViewRow row ? row.Row?.Item : ((DrawingListBoxItem)node).Item;
                if (node.IsInputEnabled && ReferenceEquals(item, pending)) ActivatePopupItem(pending);
                return;
            }
            if (node.Focusable || node is IDrawingPointerInputOwner) return;
        }
    }

    protected string Label(object? item) => DisplayMember?.Invoke(item) ?? (item is DrawingTreeViewItem node ? node.Header?.ToString() : item?.ToString()) ?? "";
    protected IEnumerable? ChildrenOf(object? item) => item is not null && _loaded.TryGetValue(item, out var state) && state.Children is not null ? state.Children : item is DrawingTreeViewItem node ? node.Items : ItemTemplate?.GetChildren(item);
    private protected static bool ContainsChildren(IEnumerable? children)
    {
        if (children is null) return false;
        if (children is ICollection collection) return collection.Count > 0;
        var iterator = children.GetEnumerator();
        try { return iterator.MoveNext(); }
        finally { (iterator as IDisposable)?.Dispose(); }
    }
    protected bool HasChildren(object? item)
    {
        if (ContainsChildren(ChildrenOf(item))) return true;
        return item is not null && (!_loaded.TryGetValue(item, out var state) || state.Children is null) && HasUnloadedChildren?.Invoke(item) == true;
    }
    internal DrawingButton? DropDownButton => _toggle;
    internal DrawingPopup DropDownPopup => _popup;
    internal DrawingTextBox DropDownSearch => _search;
    internal bool OwnsPopupTree(DrawingTreeView tree) => ReferenceEquals(_tree, tree);
    internal static bool IsPopupTree(DrawingTreeView tree) => tree is SelectionTree;
    internal static bool UsesDefaultPopupLabel(DrawingTreeView tree, DrawingTreeRow row) =>
        tree is SelectionTree selection && selection.UsesDefaultLabel(row);
    protected object? PendingItem { get => _pendingItem; set => _pendingItem = value; }
    protected virtual DrawingElement CreatePopupPresenter()
    {
        _tree = new SelectionTree(this) { Height = MaxDropDownHeight, HasChildrenSelector = HasChildren,
            SemanticItemNameSelector = Label, ChildrenSelector = item => SearchText.Length == 0 ? ChildrenOf(item) : null };
        _tree.SelectionChanged += (_, _) => { if (!_syncing) _pendingItem = _tree.SelectedItem; };
        _tree.ItemExpanded += (_, args) => { if (HasUnloadedChildren?.Invoke(args.Item) == true) _ = ExpandAsync(args.Item); };
        return _tree;
    }
    private sealed class SelectionTree(DrawingTreeSelect owner) : DrawingTreeView
    {
        public override Type StyleKey => typeof(DrawingTreeView);
        internal bool UsesDefaultLabel(DrawingTreeRow row) => row.Item is DrawingTreeViewItem
            ? row.Header is string && row.HeaderTemplate is null
            : owner.ItemTemplate is null;
        protected override void OnNavigationKeyDown(KeyEventArgs key)
        {
            if (ControlKeyMap.Forward(owner, key, CommitTreeCommand)) return;
            base.OnNavigationKeyDown(key);
        }
        public override bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection)
        {
            if (!base.SelectSemanticVirtualItem(index, selected, addToSelection)) return false;
            if (selected) owner.CommitPendingSelection();
            return true;
        }
    }
    /// <summary>Commit a popup candidate; ordinary browsing never changes the bound selection.</summary>
    protected bool CommitPendingSelection()
    {
        if (!IsDropDownOpen || _pendingItem is null || !SelectItem(_pendingItem)) return false;
        _popup.Close(); return true;
    }
    private protected virtual void ActivatePopupItem(object item)
    {
        if (SelectItem(item)) _popup.Close();
    }
    protected virtual void RefreshPopupPresenter(IEnumerable items)
    {
        if (_tree is null) return;
        RefreshPopupAccessibility();
        _tree.ItemTemplate = _hierarchyTemplate ??= new DrawingTreeDataTemplate((item, host) => ItemTemplate is { } template ? DrawingTree.CreateDataTemplate(template, item, host ?? this)! : new DrawingTextBlock { Text = Label(item) },
            item => SearchText.Length == 0 ? ChildrenOf(item) : null);
        if (ReferenceEquals(_tree.ItemsSource, items)) _tree.RefreshItems(); else _tree.ItemsSource = items;
        _tree.Height = MaxDropDownHeight;
        _tree.SelectedItem = IsDropDownOpen ? _pendingItem : SelectedItem;
        if (IsDropDownOpen) _pendingItem = _tree.SelectedItem;
    }
    public void RefreshItems()
    {
        if (IsDisposed || _syncing) return;
        _syncing = true;
        try
        {
            _search.Text = SearchText; _popup.MaxPopupHeight = MaxDropDownHeight + 40;
            if (_presenter is not null) RefreshPopupPresenter(SearchText.Length == 0 ? Source : Search());
            RefreshLabel();
        }
        finally { _syncing = false; }
    }
    private IEnumerable Search()
    {
        var matches = new List<object?>(); var visited = new HashSet<object>(ReferenceIdentity.Instance);
        Walk(Source, new List<object?>(), (item, _) => { if (Label(item).IndexOf(SearchText, StringComparison.CurrentCultureIgnoreCase) >= 0) matches.Add(item); return false; }, visited);
        return matches;
    }
    private bool Walk(IEnumerable source, List<object?> path, Func<object?, IReadOnlyList<object?>, bool> visit, HashSet<object> visited)
    {
        if (path.Count >= 256) throw new InvalidOperationException("Tree selection exceeds 256 levels.");
        var enumerated = 0;
        foreach (var item in source)
        {
            if (++enumerated > 100000) throw new InvalidOperationException("Tree selection exceeds the enumeration budget.");
            if (item is not null && !visited.Add(item)) continue;
            if (visited.Count > 100000) throw new InvalidOperationException("Tree selection exceeds the 100000-node budget.");
            path.Add(item); if (visit(item, path)) return true;
            if (ChildrenOf(item) is { } children && Walk(children, path, visit, visited)) return true;
            path.RemoveAt(path.Count - 1);
        }
        return false;
    }
    public bool SelectItem(object? item)
    {
        if (IsDisposed || !IsInputEnabled || item is DrawingTreeViewItem { IsEnabled: false } || item is not null && IsLeafSelectionOnly && HasChildren(item)) return false;
        if (item is null) { SelectedItem = null; return true; }
        object?[]? path = null;
        Walk(Source, new List<object?>(), (current, candidate) => { if (!ReferenceEquals(current, item)) return false; path = candidate.ToArray(); return true; }, new(ReferenceIdentity.Instance));
        if (path is null || path.Any(node => node is DrawingTreeViewItem { IsEnabled: false })) return false;
        SelectedItem = item; return !IsDisposed;
    }
    private void SelectedChanged()
    {
        _semanticSelectionVersion++;
        object?[]? path = null;
        if (SelectedItem is { } selected) Walk(Source, new List<object?>(), (current, candidate) => { if (!ReferenceEquals(current, selected)) return false; path = candidate.ToArray(); return true; }, new(ReferenceIdentity.Instance));
        SelectedPath = path is null ? Array.Empty<object?>() : Array.AsReadOnly(path);
        if (IsDropDownOpen) SynchronizePopupSelection();
        RefreshLabel(); InvalidateStyleStates(); InvalidateVisual(); RaisePropertyChanged(nameof(SelectedPath)); SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
    protected virtual string FormatSelectionLabel() => SelectedItem is null ? PlaceholderText ?? "" : Label(SelectedItem);
    protected virtual void SynchronizePopupSelection()
    {
        if (_tree is null) return;
        if (SearchText.Length == 0)
            for (var index = 0; index < SelectedPath.Count - 1; index++)
                if (SelectedPath[index] is { } ancestor && !_tree.GetIsExpanded(ancestor))
                    _tree.SetIsExpanded(ancestor, true);
        _tree.SelectedItem = SelectedItem;
        _pendingItem = SelectedItem;
        _tree.ScrollSelectedItemIntoView();
    }
    private void RefreshLabel() => SetValue(SelectionTextKey, FormatSelectionLabel());
    private void SearchChanged(object? sender, EventArgs args) { if (!_syncing) SearchText = _search.Text; }
    private void ItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => SourceChanged();
    private void SourceChanged()
    {
        if (IsDisposed) return;
        _sourceRevision++; _loads.Cancel(); _loads.Dispose(); _loads = new(); _loaded = new();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        if (ItemsSource is System.Collections.Specialized.INotifyCollectionChanged observed)
            _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingTreeSelect>(observed, this,
                static (owner, _, _) => { owner.RefreshItems(); owner.ValidateSelection(); });
        OnSourceReset();
        _popupScroll = null;
        _pendingItem = null; RefreshItems(); ValidateSelection();
    }
    protected virtual void OnSourceReset() { }
    protected virtual void FocusPresenter()
    {
        _tree?.FocusSelectedOrFirstEnabledItem(preferViewport: true);
    }
    protected virtual void RefreshPopupAccessibility()
    { if (_tree is not null) _tree.AutomationName = AutomationName ?? PlaceholderText; }
    protected virtual void OnPopupOpening() { }
    internal virtual void OnPopupMounted() { }
    internal virtual void OnPopupClosing(bool cancelledByEscape) { }
    /// <summary>Single-column pickers follow their anchor; multi-column pickers may use content width.</summary>
    protected virtual bool MatchDropDownToControlWidth => true;
    private void ValidateSelection()
    {
        SelectedChanged();
        if (SelectedItem is not null && SelectedPath.Count == 0) SelectedItem = null;
    }
    private void CancelLoads()
    { _sourceRevision++; _loads.Cancel(); _loads.Dispose(); _loads = new(); }
    private DrawingScrollViewer? PopupTreeScroll =>
        _tree?.TemplateNameScope?.Find<DrawingListBox>("PART_ItemsPresenter")?.Scroll as DrawingScrollViewer;
    private void SavePopupScroll(object? sender, DrawingPopupClosingEventArgs args)
    {
        if (PopupTreeScroll is { } scroll)
            _popupScroll = (SelectedItem, SearchText, scroll.VerticalOffset);
        OnPopupClosing(_popup.IsDismissingFromEscape);
    }
    private void PopupClosed(object? sender, EventArgs args) { if (IsDisposed) return; CancelLoads(); IsDropDownOpen = false; _pendingClose = IsDropDownOpen; }
    private void SynchronizePopup()
    {
        if (_syncing || IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        if (IsDropDownOpen && IsInputEnabled)
        {
            var position = _popupScroll is { } saved && saved.Search == SearchText &&
                ReferenceEquals(saved.Selection, SelectedItem) ? saved.Offset : (double?)null;
            _popup.MatchTargetWidth = MatchDropDownToControlWidth;
            OnPopupOpening();
            _pendingItem = SelectedItem;
            if (_presenter is null) { _presenter = CreatePopupPresenter(); _body.SetItems(_presenter); }
            RefreshItems(); _popup.IsOpen = true;
            _popup.ApplyTemplate(); _body.ApplyTemplate();
            if (_popup.MountedHost is not null)
            {
                if (PopupTreeScroll is { } scroll)
                {
                    scroll.ScrollTo(position ?? 0);
                    if (position is null) SynchronizePopupSelection();
                }
                OnPopupMounted();
                _search.Focus();
            }
        }
        else _popup.Close();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    { base.OnBindablePropertySetCompleted(property); if (property == IsDropDownOpenProperty && _pendingClose) { _pendingClose = false; IsDropDownOpen = false; } }
    private void Toggle(object? sender, ClickEventArgs args) { Focus(); IsDropDownOpen = !IsDropDownOpen; }
    /// <summary>Only declared navigation parts can commit popup selection. Overrides
    /// with a custom presenter must identify its navigation owner explicitly.</summary>
    protected virtual bool IsPopupNavigationSource(IDrawingElement? source) => _tree is not null &&
        (DrawingInputOwnership.BelongsTo(source, _tree) ||
            _tree.TemplateNameScope?.Find<DrawingListBox>("PART_ItemsPresenter") is { } list && DrawingInputOwnership.BelongsTo(source, list));
    public static readonly RoutedCommand TogglePopupCommand = new("TogglePopup", typeof(DrawingTreeSelect));
    public static readonly RoutedCommand OpenTreeCommand = new("OpenTree", typeof(DrawingTreeSelect));

    public static readonly RoutedCommand FocusTreeCommand = new("FocusTree", typeof(DrawingTreeSelect));
    public static readonly RoutedCommand CommitTreeCommand = new("CommitTree", typeof(DrawingTreeSelect));

    static DrawingTreeSelect()
    {
        CommandManager.RegisterClassCommandBinding(typeof(DrawingTreeSelect), new CommandBinding(FocusTreeCommand,
            static (_, e) =>
            {
                var owner = (DrawingTreeSelect)e.Source;
                e.Handled = owner.IsDropDownOpen && owner._presenter is not null;
                if (e.Handled) owner.FocusPresenter();
            }));
        CommandManager.RegisterClassCommandBinding(typeof(DrawingTreeSelect), new CommandBinding(CommitTreeCommand,
            static (_, e) =>
            {
                var owner = (DrawingTreeSelect)e.Source;
                e.Handled = owner.IsDropDownOpen && (e.Key?.IsRepeat == true || owner.CommitPendingSelection());
            }));
        ControlKeyMap.RegisterWithBindings<DrawingTreeSelect>(
            static (owner, input, target, action) => owner.OpenTree(input, target, action),
            GestureModifiers.None,
            static () => new KeyBinding[]
            {
                new() { Gesture = new KeyGesture(Key.Down, GestureModifiers.Alt), Command = TogglePopupCommand, AllowRepeat = true },
                new() { Gesture = new KeyGesture(Key.Return), Command = OpenTreeCommand, AllowRepeat = true },
                new() { Gesture = new KeyGesture(Key.Space), Command = OpenTreeCommand, AllowRepeat = true },
                new() { Gesture = new KeyGesture(Key.Down), Command = FocusTreeCommand, AllowRepeat = true },
                new() { Gesture = new KeyGesture(Key.Return), Command = CommitTreeCommand, AllowRepeat = true }
            },
            (Key.F4, TogglePopupCommand),
            (Key.Down, OpenTreeCommand));
    }

    private void OpenTree(KeyEventArgs input, IDrawingElement target, Key action)
    {
        if (!DrawingInputOwnership.BelongsTo(target, this) &&
            !(_toggle is not null && DrawingInputOwnership.BelongsTo(target, _toggle))) return;
        if (input.Handled || input.IsComposing || !IsInputEnabled) return;
        if (action != Key.F4 && !ReferenceEquals(target, this)) return;
        if (!input.IsRepeat) IsDropDownOpen = action != Key.F4 || !IsDropDownOpen;
        input.Handled = true;
    }

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    { base.OnApplyTemplate(args); _toggle = args.NameScope.Find<DrawingButton>("PART_DropDownButton"); if (_toggle is not null) _toggle.Click += Toggle; }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs args)
    {
        var toggle = _toggle; _toggle = null;
        if (toggle is not null) toggle.Click -= Toggle;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => _popup.Close());
        cleanup.Run(() => base.OnTemplateRemoving(args));
        cleanup.ThrowIfAny();
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    { base.OnVisualRootChanged(args); if (IsDisposed) return; if (args.NewRoot is null) { _popup.Close(false); IsDropDownOpen = false; CancelLoads(); } else SynchronizePopup(); }
    protected override void OnEffectiveInputStateChanged()
    { if (!IsInputEnabled) _popup.Close(false); base.OnEffectiveInputStateChanged(); }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsDropDownOpen) yield return "dropdown-open";
        if (SelectedItem is null && !string.IsNullOrEmpty(PlaceholderText)) yield return "placeholder-shown";
    }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ComboBox;
    public DrawingSemanticExpansionState SemanticExpansionState => IsDropDownOpen ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) { if (IsDisposed || !IsVisible || !IsInputEnabled) return false; IsDropDownOpen = expanded; return !IsDisposed && IsDropDownOpen == expanded; }
    public string? SemanticName => AutomationName ?? PlaceholderText ?? SelectionText;
    public DrawingSemanticValueState SemanticValueState => new(SelectedItem is null ? "" : FormatSelectionLabel(), true);
    public bool SetSemanticValue(string value) => false;
    private long _semanticSelectionVersion;
    private static readonly IReadOnlyList<int> SelectedSemanticIndex = Array.AsReadOnly(new[] { 0 });
    public long SemanticItemsVersion => _semanticSelectionVersion;
    public int SemanticItemCount => SelectedItem is null ? 0 : 1;
    public bool SemanticCanSelectMultiple => false;
    public bool SemanticIsSelectionRequired => false;
    public IReadOnlyList<int> SemanticSelectedIndexes => SelectedItem is null ? Array.Empty<int>() : SelectedSemanticIndex;
    public int SemanticFocusedIndex => -1;
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => null;
    public bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        item = default;
        if (IsDisposed || index != 0 || SelectedItem is null) return false;
        item = new(FormatSelectionLabel(), IsInputEnabled && !SelectedPath.Any(node => node is DrawingTreeViewItem { IsEnabled: false }), true);
        return true;
    }
    public bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection)
    {
        if (!IsVisible || !TryGetSemanticVirtualItem(index, out var item) || !item.IsEnabled) return false;
        if (!selected) SelectedItem = null;
        return true;
    }
    public bool RealizeSemanticVirtualItem(int index) => false;
    public bool ExpandSemanticVirtualItem(int index, bool expanded) => false;
    public bool SetSemanticSelectionAll(bool selected) => !selected &&
        (SelectedItem is null ? !IsDisposed && IsVisible && IsInputEnabled : SelectSemanticVirtualItem(0, false, false));
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() { if (!IsInputEnabled) return false; Focus(); IsDropDownOpen = !IsDropDownOpen; return true; }
    public Task<bool> ExpandAsync(object item)
    {
        if (IsDisposed || item is null || LoadChildrenAsync is null) return Task.FromResult(false);
        var state = _loaded.GetValue(item, static _ => new());
        if (state.Children is not null) return Task.FromResult(true);
        if (state.Operation?.IsCompleted == true) state.Operation = null;
        return state.Operation ??= Load(item, state, _sourceRevision, _loads.Token);
    }
    private async Task<bool> Load(object item, LoadState state, long revision, CancellationToken token)
    {
        try
        {
            var context = SynchronizationContext.Current;
            var gate = _loadBudget.WaitAsync(token); var synchronous = gate.IsCompleted;
            await gate.ConfigureAwait(false);
            IEnumerable? result;
            try { var operation = LoadChildrenAsync!(item, token); synchronous &= operation.IsCompleted; result = await operation.ConfigureAwait(false); }
            finally { _loadBudget.Release(); }
            token.ThrowIfCancellationRequested();
            var children = result?.Cast<object?>().Take(100001).ToArray() ?? Array.Empty<object?>();
            if (children.Length > 100000) throw new InvalidOperationException("Lazy children exceed the node budget.");
            bool Apply()
            {
                if (IsDisposed || revision != _sourceRevision || token.IsCancellationRequested) return false;
                state.Children = children; state.Operation = null; LoadError = null; RefreshItems(); LoadCompleted?.Invoke(this, EventArgs.Empty); return true;
            }
            var dispatcher = Dispatcher ?? (MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication.Dispatcher : null);
            if (dispatcher is not null) return await dispatcher.InvokeAsync(Apply).ConfigureAwait(false);
            if (synchronous) return Apply();
            if (context is null) throw new InvalidOperationException("Asynchronous tree loading requires a UI dispatcher or SynchronizationContext.");
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(_ => { try { completion.TrySetResult(Apply()); } catch (Exception error) { completion.TrySetException(error); } }, null);
            return await completion.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return false; }
        catch (Exception error) { if (!IsDisposed && revision == _sourceRevision) LoadError = error; return false; }
        finally { state.Operation = null; }
    }
    protected override void OnDispose()
    {
        _loads.Cancel(); _loads.Dispose(); _popupKeys.Dispose(); _released.Dispose(); _contact.Dispose();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        Items.CollectionChanged -= ItemsChanged; _search.TextChanged -= SearchChanged;
        _popup.Closed -= PopupClosed; _popup.Closing -= SavePopupScroll;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(_popup); cleanup.Dispose(_presenter); cleanup.Dispose(_search); cleanup.Dispose(_body); cleanup.Run(Items, static items => items.Clear());
        cleanup.Run(this, static owner => owner.DisposeBase()); cleanup.ThrowIfAny();
    }
    private void DisposeBase() => base.OnDispose();
    private sealed class ReferenceIdentity : IEqualityComparer<object>
    { internal static readonly ReferenceIdentity Instance = new(); public new bool Equals(object? x, object? y) => ReferenceEquals(x, y); public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value); }
}
