using System.ComponentModel;
using System.Collections.Specialized;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Single-selection tab navigation with lazy selected-content presentation.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_TabStrip", typeof(IDrawingTabStripPresenter), DrawingTemplatePartRequirement.Required)]
public partial class DrawingTabControl : DrawingListBox, IDrawingTabControl, IDrawingTabInteraction, IDrawingTabStop
{
    public static readonly RoutedCommand CycleTabCommand = new("CycleTab", typeof(DrawingTabControl));
    public static readonly RoutedCommand CloseTabCommand = new("CloseTab", typeof(DrawingTabControl));
    static DrawingTabControl()
    {
        SelectionModeProperty.OverrideMetadata<DrawingTabControl, SelectionMode>(SelectionMode.AlwaysSelected,
            coerceValue: static (_, _) => SelectionMode.AlwaysSelected);
        SelectionKeyBindings.Register<DrawingTabControl>(new SelectionKeyBindings.Entry[]
        {
            new(Key.Tab, CycleTabCommand, GestureModifiers.Shift, GestureModifiers.Primary),
            new(Key.W, CloseTabCommand, GestureModifiers.None, GestureModifiers.Primary)
        }, static (tabs, key, target) => tabs.Shortcut(key, target),
            static (tabs, _, key, input) => (key != Key.W || tabs.IsTabCloseEnabled) &&
                (input is null || input.Key != key || IsTabShortcut(input)));
    }
    bool IDrawingTabStop.IsTabStop => IsTabStop && _strip?.GetSemanticItem(SelectedIndex) is not { Focusable: true, IsInputEnabled: true, IsVisible: true };
    public static readonly BindableProperty<DrawingTabControl, Dock> TabStripPlacementProperty =
        BindableProperty<DrawingTabControl, Dock>.Create(nameof(TabStripPlacement), Dock.Top,
            validateValue: static (_, value) => value is Dock.Top or Dock.Bottom or Dock.Left or Dock.Right,
            propertyChanged: static (c, _, _) => { c.RefreshHeaderPlacement(); c.SynchronizeTabItems(); },
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTabControl, IDrawingDataTemplate?> ContentTemplateProperty =
        BindableProperty<DrawingTabControl, IDrawingDataTemplate?>.Create(nameof(ContentTemplate), null,
            propertyChanged: static (c, _, _) => c.RefreshSelectedContent());
    public static readonly BindableProperty<DrawingTabControl, IDrawingDataTemplate?> HeaderTemplateProperty =
        BindableProperty<DrawingTabControl, IDrawingDataTemplate?>.Create(nameof(HeaderTemplate), null,
            propertyChanged: static (c, _, _) => c._strip?.RefreshPresentation(), options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingTabControl, object?> SelectedContentKey =
        BindableProperty<DrawingTabControl, object?>.CreateReadOnly(nameof(SelectedContent), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTabControl, object?> SelectedContentProperty = SelectedContentKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingTabControl, IDrawingDataTemplate?> SelectedContentTemplateKey =
        BindableProperty<DrawingTabControl, IDrawingDataTemplate?>.CreateReadOnly(nameof(SelectedContentTemplate), null);
    public static readonly BindableProperty<DrawingTabControl, IDrawingDataTemplate?> SelectedContentTemplateProperty = SelectedContentTemplateKey.BindableProperty;
    private static readonly BindablePropertyKey<DrawingTabControl, ExpandDirection> HeaderPlacementKey =
        BindableProperty<DrawingTabControl, ExpandDirection>.CreateReadOnly(nameof(HeaderPlacement), ExpandDirection.Down);
    public static readonly BindableProperty<DrawingTabControl, ExpandDirection> HeaderPlacementProperty = HeaderPlacementKey.BindableProperty;
    public Dock TabStripPlacement { get => GetValue(TabStripPlacementProperty); set => SetValue(TabStripPlacementProperty, value); }
    public IDrawingDataTemplate? ContentTemplate { get => GetValue(ContentTemplateProperty); set => SetValue(ContentTemplateProperty, value); }
    /// <summary>Shared header presentation. A DrawingTabItem's explicit HeaderTemplate
    /// takes precedence; ItemTemplate remains the fallback for whole item data.</summary>
    public IDrawingDataTemplate? HeaderTemplate { get => GetValue(HeaderTemplateProperty); set => SetValue(HeaderTemplateProperty, value); }
    public object? SelectedContent => GetValue(SelectedContentProperty);
    public IDrawingDataTemplate? SelectedContentTemplate => GetValue(SelectedContentTemplateProperty);
    public ExpandDirection HeaderPlacement => GetValue(HeaderPlacementProperty);
    public override bool IsItemEnabled(int index) => base.IsItemEnabled(index) &&
        ((System.Collections.IList)IndexedItems)[index] is not IDrawingElement { IsVisible: false };
    protected override int ResolveFallbackSelectionIndex(int preferredIndex)
    {
        var next = FindEnabledTab(preferredIndex, 1, false);
        if (next >= 0) return next;
        var previous = FindEnabledTab(preferredIndex, -1, false);
        return previous >= 0 ? previous : preferredIndex;
    }
    private void RefreshHeaderPlacement() => SetValue(HeaderPlacementKey, TabStripPlacement switch
    { Dock.Bottom => ExpandDirection.Up, Dock.Left => ExpandDirection.Right, Dock.Right => ExpandDirection.Left, _ => ExpandDirection.Down });
    private IDrawingTabStripPresenter? _strip;
    private readonly List<DrawingTabItem> _tabs = new();
    private readonly HashSet<INotifyPropertyChanged> _tabModels = new();
    private void TabModelChanged(object? sender, PropertyChangedEventArgs e) { if (!IsDisposed) _strip?.RefreshPresentation(sender); }
    private bool _updatingTabs, _tabsPending;
    public DrawingTabControl()
    {
        SelectionMode = SelectionMode.AlwaysSelected;
    }
    private void Shortcut(KeyEventArgs input, IDrawingElement target)
    {
        if (SelectionKeyBindings.ActionKey(input) == Key.W)
        {
            if (!input.IsRepeat)
            {
                if (target is DrawingTabHeader header && ReferenceEquals(header.VisualParent, _strip))
                {
                    if (CloseTab(header.ItemIndex)) FocusTabSelection();
                }
                else CloseTab(SelectedIndex);
            }
            input.Handled = true;
            return;
        }
        var direction = (input.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1;
        var next = FindEnabledTab(SelectedIndex + direction, direction, true);
        if (next < 0) return;
        if (RequestSelection(next, input.Modifiers, DrawingSelectionAction.Replace)) FocusTabSelection();
        input.Handled = true;
    }
    // Tab items mirror their selection and the strip placement for bindings and styles.
    private void SynchronizeTabItems()
    {
        foreach (var item in IndexedItems.OfType<DrawingTabItem>()) item.SynchronizeOwner(this, ReferenceEquals(item, SelectedItem));
    }
    private void RefreshSelectedContent()
    {
        using var presentation = TemplateNameScope?.Find<DrawingContentPresenter>("PART_SelectedContentHost")?.DeferContentRefresh();
        SetValue(SelectedContentTemplateKey, SelectedIndex < 0 ? null : ContentTemplate ?? (SelectedItem as DrawingTabItem)?.ContentTemplate);
        SetValue(SelectedContentKey, SelectedItem is DrawingTabItem tab ? tab.Content : SelectedItem);
        SynchronizeTabItems();
    }
    private void TabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, SelectedItem) && e.PropertyName is nameof(DrawingTabItem.Content) or nameof(DrawingTabItem.ContentTemplate)) RefreshSelectedContent();
        if (e.PropertyName is nameof(DrawingTabItem.Header) or nameof(DrawingTabItem.HeaderTemplate) or nameof(DrawingTabItem.IsEnabled) or nameof(DrawingTabItem.IsVisible))
            _strip?.RefreshPresentation(sender);
    }
    protected override void OnItemsChanged()
    {
        base.OnItemsChanged();
        if (_tabs is null) return;
        if (_updatingTabs) { _tabsPending = true; return; }
        using var update = DrawingUpdates.Begin(this);
        _updatingTabs = true;
        try
        {
            var passes = 0;
            do
            {
                _tabsPending = false;
                var models = IndexedItems.OfType<INotifyPropertyChanged>().Where(item => item is not DrawingTabItem).ToArray();
                foreach (var old in _tabModels.ToArray()) if (!models.Contains(old)) { old.PropertyChanged -= TabModelChanged; _tabModels.Remove(old); }
                foreach (var model in models) if (_tabModels.Add(model)) model.PropertyChanged += TabModelChanged;
                SynchronizeTabs();
                if (!_tabsPending && !IsDisposed)
                {
                    RefreshSelectedContent(); _strip?.RefreshHeaders();
                    if (_restorePageFocus && (VisualRoot as IDrawingScene)?.FocusedElement is { } focus && ReferenceEquals(focus, this)) FocusTabSelection();
                    _restorePageFocus = false;
                }
                if (++passes > 16 && _tabsPending) throw new InvalidOperationException("Tab membership did not settle after 16 updates.");
            } while (_tabsPending && !IsDisposed);
        }
        finally { _updatingTabs = false; }
    }
    private void SynchronizeTabs()
    {
        var next = IndexedItems.Cast<object?>().OfType<DrawingTabItem>().Distinct().ToArray();
        var retained = new HashSet<DrawingTabItem>(_tabs);
        // Validate newcomers before withdrawing any existing logical membership.
        foreach (var tab in next)
        {
            if (tab.IsDisposed || tab.VisualParent is not null || ReferenceEquals(tab, this) ||
                (retained.Contains(tab) ? !ReferenceEquals(tab.LogicalParent, this) : tab.LogicalParent is not null))
                throw new InvalidOperationException("Tab items must be live, detached and belong to one tab control.");
        }
        var membership = new HashSet<DrawingTabItem>(next);
        foreach (var old in _tabs.ToArray())
        {
            if (!membership.Contains(old))
            { old.PropertyChanged -= TabChanged; _tabs.Remove(old); LogicalOnlyChildren.Remove(old); }
            if (_tabsPending || IsDisposed) return;
        }
        foreach (var tab in next)
        {
            if (!retained.Contains(tab))
            {
                _tabs.Add(tab); tab.PropertyChanged += TabChanged;
                try { LogicalOnlyChildren.Add(tab); }
                finally
                {
                    if (!ReferenceEquals(tab.LogicalParent, this)) { _tabs.Remove(tab); tab.PropertyChanged -= TabChanged; }
                }
            }
            if (_tabsPending || IsDisposed) return;
        }
        // Logical order is source order, but moving a retained tab must not detach its scope.
        for (var i = 0; i < next.Length; i++)
        {
            if (!ReferenceEquals(LogicalOnlyChildren[i], next[i])) DrawingTree.MoveLogical(next[i], LogicalOnlyChildren, i);
            if (_tabsPending || IsDisposed) return;
        }
        _tabs.Clear(); _tabs.AddRange(next);
    }
    protected override void OnSelectionCommitted()
    {
        var scene = VisualRoot as IDrawingScene;
        var focused = scene?.FocusedElement;
        var contentFocus = focused is not null && !ReferenceEquals(focused, this) &&
            DrawingInputOwnership.IsWithin(focused, this) && (_strip is null || !DrawingInputOwnership.IsWithin(focused, _strip));
        base.OnSelectionCommitted(); RefreshSelectedContent(); _strip?.SynchronizeSelection(); AnimateSelectedContent();
        if (contentFocus && !IsDisposed && scene is { IsDisposed: false } &&
            (scene.FocusedElement is null || ReferenceEquals(scene.FocusedElement, focused) && !ReferenceEquals(DrawingTree.GetVisualRoot(focused!), scene)))
        { _restorePageFocus = !FocusTabSelection(); }
    }
    private bool _restorePageFocus;
    private bool FocusTabSelection()
    { if (_strip?.GetSemanticItem(SelectedIndex)?.Focus() == true) return true; Focus(); return false; }
    protected override void OnItemsSourceNotification(NotifyCollectionChangedEventArgs change)
    { base.OnItemsSourceNotification(change); _strip?.RecordSourceChange(change); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ItemTemplateProperty) _strip?.RefreshPresentation();
        if (property == TabStripPlacementProperty) _strip?.SynchronizeLayout();
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _strip = e.NameScope.Find<IDrawingTabStripPresenter>("PART_TabStrip");
        if (_strip is { } presenter)
        {
            var context = new TabPresentationContext(this);
            _stripSession = DrawingPresenterAttachment.Attach(this, presenter, () =>
            { if (ReferenceEquals(_strip, presenter)) _strip = null; context.Dispose(); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        _strip = null; var session = _stripSession; _stripSession = null;
        var cleanup = new DrawingNotificationBatch(); cleanup.Dispose(session);
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    internal override bool AcceptsSelectionKey(Key key, KeyEventArgs? input) => true;
    protected override void HandleKey(KeyEventArgs e)
    {
        if (e.Handled || e.IsComposing || !IsInputEnabled || e.Modifiers != ModifierKeys.None) return;
        var count = ((System.Collections.IList)IndexedItems).Count;
        if (count == 0) return;
        var key = TabStripPlacement is Dock.Top or Dock.Bottom ? DrawingFlowLayout.LogicalKey(this, SelectionKeyBindings.ActionKey(e)) : SelectionKeyBindings.ActionKey(e);
        var next = key switch
        {
            Key.Left when TabStripPlacement is Dock.Top or Dock.Bottom => FindEnabledTab(SelectedIndex - 1, -1, true),
            Key.Right when TabStripPlacement is Dock.Top or Dock.Bottom => FindEnabledTab(SelectedIndex + 1, 1, true),
            Key.Up when TabStripPlacement is Dock.Left or Dock.Right => FindEnabledTab(SelectedIndex - 1, -1, true),
            Key.Down when TabStripPlacement is Dock.Left or Dock.Right => FindEnabledTab(SelectedIndex + 1, 1, true),
            Key.Home => FindEnabledTab(0, 1, false), Key.End => FindEnabledTab(count - 1, -1, false),
            _ => -1
        };
        if (next < 0) return;
        if (RequestSelection(next, e.Modifiers, DrawingSelectionAction.Replace) && IsFocused) FocusTabSelection();
        e.Handled = true;
    }
    internal static bool IsTabShortcut(KeyEventArgs e) =>
        (e.Key is Key.Tab or Key.W) && (e.Modifiers & ~ModifierKeys.Shift) is ModifierKeys.Ctrl or ModifierKeys.Cmd &&
        (e.Key != Key.W || (e.Modifiers & ModifierKeys.Shift) == 0);
    private int FindEnabledTab(int start, int direction, bool wrap)
    {
        var items = (System.Collections.IList)IndexedItems;
        for (var offset = 0; offset < items.Count; offset++)
        {
            var index = start + direction * offset;
            if (wrap) index = (index % items.Count + items.Count) % items.Count;
            else if (index < 0 || index >= items.Count) return -1;
            if (IsItemEnabled(index)) return index;
        }
        return -1;
    }
    protected override void OnDispose()
    { StopContentTransition(); foreach (var model in _tabModels) model.PropertyChanged -= TabModelChanged; _tabModels.Clear(); foreach (var tab in _tabs) tab.PropertyChanged -= TabChanged; _tabs.Clear(); base.OnDispose(); }
}
