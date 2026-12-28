using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Single-selection dropdown, optionally using the shared text editor and suggestion provider.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_EditableTextBox", typeof(IDrawingTextEditorPart), DrawingTemplatePartRequirement.Conditional, RequiredWhen = "IsEditable")]
[DrawingTemplatePart("PART_SelectionBox", typeof(IDrawingElement), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("dropdown-open", "dropdownopen", "editable", "pressed")]
public partial class DrawingComboBox : DrawingListBox, IDrawingEditableComboBox, IDrawingSemanticExpandCollapseElement
{
    public static readonly RoutedCommand ToggleDropDownCommand = new("ToggleDropDown", typeof(DrawingComboBox));
    public static readonly RoutedCommand OpenDropDownCommand = new("OpenDropDown", typeof(DrawingComboBox));
    public static readonly RoutedCommand AcceptSuggestionCommand = new("AcceptSuggestion", typeof(DrawingComboBox));
    public static readonly RoutedCommand CancelSuggestionCommand = new("CancelSuggestion", typeof(DrawingComboBox));
    public static readonly RoutedCommand NextSuggestionCommand = new("NextSuggestion", typeof(DrawingComboBox));
    public static readonly RoutedCommand PreviousSuggestionCommand = new("PreviousSuggestion", typeof(DrawingComboBox));

    private static IEnumerable<InputBinding> DropDownDefaults()
    {
        yield return Bind(Key.F4, ToggleDropDownCommand);
        yield return Bind(Key.Down, ToggleDropDownCommand, GestureModifiers.Alt);
        yield return Bind(Key.Down, NextSuggestionCommand);
        yield return Bind(Key.Up, PreviousSuggestionCommand);
        for (var flags = GestureModifiers.None; flags <= SelectionKeyBindings.Any; flags++)
        {
            yield return Bind(Key.Space, OpenDropDownCommand, flags);
            yield return Bind(Key.Return, AcceptSuggestionCommand, flags);
            yield return Bind(Key.Escape, CancelSuggestionCommand, flags);
        }

        static KeyBinding Bind(Key key, RoutedCommand command, GestureModifiers flags = GestureModifiers.None)
            => new() { Gesture = new KeyGesture(key, flags), Command = command, AllowRepeat = true };
    }

    static DrawingComboBox()
    {
        InputDefaults.Register(typeof(DrawingComboBox), DropDownDefaults);
        foreach (var action in new[] { ToggleDropDownCommand, OpenDropDownCommand, AcceptSuggestionCommand,
            CancelSuggestionCommand, NextSuggestionCommand, PreviousSuggestionCommand })
            CommandManager.RegisterClassCommandBinding(typeof(DrawingComboBox), new CommandBinding(action, (_, e) =>
            {
                var owner = (DrawingComboBox)e.Source;
                e.Handled = e.Target is IDrawingElement target && owner.HandleComboAction(e.Key, target, action);
            }));
        SelectionModeProperty.OverrideMetadata<DrawingComboBox, SelectionMode>(SelectionMode.Single, coerceValue: static (_, _) => SelectionMode.Single);
        IsTabStopProperty.OverrideMetadata<DrawingComboBox, bool>(true, coerceValue: static (c, value) => value && !c.IsEditable);
    }
    public static readonly BindableProperty<DrawingComboBox, bool> IsDropDownOpenProperty =
        BindableProperty<DrawingComboBox, bool>.Create(nameof(IsDropDownOpen), false,
            coerceValue: static (c, open) => open != c.IsDropDownOpen && !c.AllowDropDownChange(open) ? c.IsDropDownOpen : open,
            propertyChanged: static (c, _, _) => c.DropDownChanged(), defaultBindingMode: BindingMode.TwoWay);
    [Data.XamlKeywords(Unlimited = Data.XamlKeywordValue.Unset)]
    public static readonly BindableProperty<DrawingComboBox, double> MaxDropDownHeightProperty =
        BindableProperty<DrawingComboBox, double>.Create(nameof(MaxDropDownHeight), 240d,
            validateValue: static (_, value) => DrawingRangeBase.Positive(value), propertyChanged: static (c, _, _) => c.SynchronizePopup());
    public static readonly BindableProperty<DrawingComboBox, IDrawingTemplate?> DropDownTemplateProperty =
        BindableProperty<DrawingComboBox, IDrawingTemplate?>.Create(nameof(DropDownTemplate), null,
            propertyChanged: static (c, _, value) => { if (value is null) c._body.ClearValue(DrawingTemplatedControl.TemplateProperty); else c._body.Template = value; });
    public static readonly BindableProperty<DrawingComboBox, string?> PlaceholderTextProperty =
        BindableProperty<DrawingComboBox, string?>.Create(nameof(PlaceholderText), null,
            propertyChanged: static (c, _, _) => c.RefreshSelectionBox(), options: BindablePropertyOptions.AffectsMeasure);
    private static readonly BindablePropertyKey<DrawingComboBox, object?> SelectionBoxItemKey =
        BindableProperty<DrawingComboBox, object?>.CreateReadOnly(nameof(SelectionBoxItem), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingComboBox, object?> SelectionBoxItemProperty = SelectionBoxItemKey.BindableProperty;
    public bool IsDropDownOpen
    {
        get => GetValue(IsDropDownOpenProperty);
        set { SetValue(IsDropDownOpenProperty, value); if (!value) { CancelSearch(); _popup?.Close(); } }
    }
    public double MaxDropDownHeight { get => GetValue(MaxDropDownHeightProperty); set => SetValue(MaxDropDownHeightProperty, value); }
    /// <summary>Structure for a DrawingDropDownPresenter. Null uses its implicit theme.</summary>
    public IDrawingTemplate? DropDownTemplate { get => GetValue(DropDownTemplateProperty); set => SetValue(DropDownTemplateProperty, value); }
    public string? PlaceholderText { get => GetValue(PlaceholderTextProperty); set => SetValue(PlaceholderTextProperty, value); }
    public object? SelectionBoxItem => GetValue(SelectionBoxItemProperty);
    public event EventHandler? DropDownOpened;
    public event EventHandler? DropDownClosed;
    private readonly DrawingPopup _popup;
    private KeyEventArgs? _popupInput;
    private readonly DrawingPressTracker _pressState;
    private readonly DrawingListBox _list;
    private readonly DrawingDropDownPresenter _body;
    private readonly DrawingContentControl _empty;
    private readonly IDrawingDataTemplate _labelTemplate;
    private readonly System.Collections.IList _dropdownSource;
    private readonly IDisposable _press, _release, _contact, _listKey;
    private bool _syncing;
    private bool _pendingClose;
    public DrawingComboBox()
    {
        _list = this is DrawingAutoCompleteBox ? new AutoCompleteSuggestionList(this) : new DrawingListBox();
        // Theme labels and semantic/virtual candidates share the same typed text
        // projection, including ordinary application models and updated labels.
        SemanticItemNameSelector = ItemText;
        _list.SemanticItemNameSelector = ItemText;
        _dropdownSource = new IndexedView(this);
        _labelTemplate = new DrawingDataTemplate(item => new OptionText(this, item));
        _empty = new DrawingContentControl(); _body = new DrawingDropDownPresenter();
        _body.SetItems(_list); _body.SetEmpty(_empty);
        // The retained model/list is usable immediately. Its closed presentation
        // need not acquire a complete list/scrollbar template on page attachment.
        _popup = new SelectPopup(this) { PlacementTarget = this };
        _pressState = new DrawingPressTracker(this, source => DrawingInputOwnership.BelongsTo(source, _popup));
        LogicalOnlyChildren.Add(_popup);
        _popup.Opened += (_, _) =>
        {
            _popup.ApplyTemplate(); _body.ApplyTemplate();
            if (IsEditable) _editor?.Focus(); else _list.Focus();
            if (_list.SelectedIndex >= 0) _list.ScrollIntoView(_list.SelectedIndex);
            DropDownOpened?.Invoke(this, EventArgs.Empty);
        };
        _popup.Closing += (_, _) => { IsDropDownOpen = false; _pendingClose = IsDropDownOpen; };
        _popup.Closed += (_, _) =>
        {
            if (_popup.IsOpen) return;
            // A new edit can start a search while the previous exit animation
            // is finishing. Logical dismissal already retired the old search.
            if (IsDropDownOpen) IsDropDownOpen = false;
            _pendingClose = IsDropDownOpen;
            DropDownClosed?.Invoke(this, EventArgs.Empty);
        };
        _press = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            if (args.Handled || !IsInputEnabled || args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
            if (IsPartButtonPress(args.OriginalSource)) return; // the part button toggles through its command
            if (IsEditable && InEditor(args.OriginalSource)) { if (IsSearchEnabled) IsDropDownOpen = true; return; }
            if (!DrawingInputOwnership.BelongsTo(args.OriginalSource, this)) return;
            Focus(); IsDropDownOpen = !IsDropDownOpen; args.Handled = true;
        });
        _release = DrawingTree.AddHandler(_list, DrawingInputRoutedEvents.PointerReleased, (sender, args) =>
        {
            if (args.Pointer.IsPrimaryPress && !args.Pointer.IsOutsidePointerTarget &&
                !DrawingInputRoutedEvents.IsContactPointer(args.Pointer.Device)) ActivatePointerItem(sender, args);
        });
        _contact = DrawingTree.AddHandler(_list, DrawingInputRoutedEvents.ContactTapped, ActivatePointerItem, handledEventsToo: true);
        _listKey = DrawingTree.AddHandler(_list, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (args.Key.IsComposing ||
                !DrawingInputOwnership.BelongsTo(args.OriginalSource, _list)) return;
            var previous = _popupInput;
            _popupInput = args.Key;
            try
            {
                if (ControlKeyMap.Forward(this, args.Key, ToggleDropDownCommand) ||
                    ControlKeyMap.Forward(this, args.Key, AcceptSuggestionCommand,
                        binding => !binding.IsDefault || args.Key.Modifiers == ModifierKeys.None))
                    args.Handled = true;
            }
            finally { _popupInput = previous; }
        }, handledEventsToo: true);
        SelectionChanged += (_, _) => { RefreshSelectionBox(); UpdateTextFromSelection(true); SynchronizePopup(); RefreshSelectCommands(); };
        InitializeEditableInput();
    }
    private void ActivatePointerItem(object? sender, DrawingRoutedPointerEventArgs args)
    {
        for (var element = args.OriginalSource; element is not null && !ReferenceEquals(element, _list); element = element.VisualParent)
        {
            if (element is DrawingListBoxItem item)
            {
                if (!item.IsInputEnabled) return;
                CommitSuggestion();
                _popup.Close();
                args.Handled = true;
                return;
            }
            if (element.Focusable || element is IDrawingPointerInputOwner) return;
        }
    }

    private DrawingTextBlock? _selectedCaption;
    private DrawingStyleBinding? _selectedProjection;

    private void ReleaseSelectedCaption()
    {
        if (_selectedCaption is null) return;
        _selectedCaption.PropertyChanged -= SelectedCaptionChanged;
        _selectedCaption.Dispose();
        _selectedCaption = null;
        _selectedProjection = null;
    }

    private void SelectedCaptionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DrawingTextBlock.Text) || IsDisposed || !ReferenceEquals(sender, _selectedCaption)) return;
        SetValue(SelectionBoxItemKey, ItemText(SelectedItem));
        UpdateTextFromSelection();
    }

    private void RefreshSelectionBox()
    {
        var projection = SelectedIndex >= 0 && TextSelector is null ? DisplayMemberBinding : null;
        if (!ReferenceEquals(projection, _selectedProjection) ||
            (_selectedCaption is not null && !ReferenceEquals(_selectedCaption.DataContext, SelectedItem)))
        {
            ReleaseSelectedCaption();
            if (projection is not null && !IsDisposed)
            {
                _selectedCaption = projection.CreateLabel(SelectedItem);
                _selectedProjection = projection;
                _selectedCaption.PropertyChanged += SelectedCaptionChanged;
            }
        }
        SetValue(SelectionBoxItemKey, SelectedIndex < 0 ? PlaceholderText :
            ItemTemplate is null && (TextSelector is not null || projection is not null) ? ItemText(SelectedItem) : SelectedItem);
    }
    protected override void OnItemsChanged()
    {
        base.OnItemsChanged();
        if (_list is null) return;
        ObserveOptions();
        _syncing = true;
        try { _list.RefreshItems(); }
        finally { _syncing = false; }
        RefreshSelectionBox(); SynchronizePopup();
        if (IsEditable) RefreshSuggestions(open: false);
    }
    protected virtual bool CanShowDropDown => true;
    public virtual bool IsSuggestionOnly => false;
    private void SynchronizePopup()
    {
        if (_popup is null || _syncing || IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        using var timing = MicroSugar.Mxui.Rendering.RenderPerformanceDiagnostics.Begin("Picker.Synchronize", GetType().Name);
        _syncing = true;
        try
        {
            _list.ItemsSource = _dropdownSource;
            _list.AlternationCount = AlternationCount;
            _list.ItemTemplate = EffectiveItemTemplate ?? (TextSelector is not null ? _labelTemplate : null); _list.ItemsPanel = ItemsPanel; _list.ItemExtent = ItemExtent;
            _list.AutoEstimateItemExtent = AutoEstimateItemExtent;
            _list.ItemEnabledSelector = ItemEnabledSelector;
            var selectedIndex = IsEditable ? SuggestionIndexOfSelection() : SelectedIndex;
            var revealSelection = _popup.IsOpen && _list.SelectedIndex != selectedIndex;
            _list.SelectedIndex = selectedIndex;
            _list.Height = Math.Min(MaxDropDownHeight, Math.Max(ItemExtent, _dropdownSource.Count * ItemExtent));
            _list.IsVisible = _dropdownSource.Count > 0; _empty.IsVisible = _dropdownSource.Count == 0;
            _empty.Content = EmptyContent;
            _empty.MinHeight = ItemExtent;
            var inset = _popup.Padding.Top + _popup.Padding.Bottom;
            _popup.MaxPopupHeight = MaxDropDownHeight + inset;
            if (IsDropDownOpen && IsInputEnabled && CanShowDropDown)
            {
                using var styles = DrawingStyles.BeginUpdate();
                if (!ReferenceEquals(_popup.Content, _body)) _popup.Content = _body;
                _popup.IsOpen = true;
                if (revealSelection && _list.SelectedIndex >= 0) _list.ScrollIntoView(_list.SelectedIndex);
            }
            else _popup.Close();
        }
        catch { IsDropDownOpen = false; _pendingClose = IsDropDownOpen; throw; }
        finally { _syncing = false; }
    }
    private void DropDownChanged()
    {
        if (IsSearchEnabled) { ResetSearchInput(); if (IsDropDownOpen) RefreshSuggestions(false); }
        if (IsDropDownOpen && _initialized && IsEditable && SuggestionProvider is not null && !_acceptSearch)
            RefreshSuggestions(false);
        if (!IsDropDownOpen) CancelSearch();
        // Closing after the drop-down button returns to the suggestions for the current text.
        if (!IsDropDownOpen && _listAll) { _listAll = false; RefreshSuggestions(false); }
        SynchronizePopup();
        RefreshSelectCommands();
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == SelectedIndexProperty || property == SelectedItemProperty || property == DisplayMemberBindingProperty)
            RefreshSelectionBox();
        if (property == DisplayMemberBindingProperty)
        {
            UpdateTextFromSelection();
            RefreshSuggestions(false);
        }
        if (property == ItemsSourceProperty || property == DisplayMemberBindingProperty || property == AlternationCountProperty || property == ItemTemplateProperty || property == ItemsPanelProperty || property == ItemExtentProperty || property == AutoEstimateItemExtentProperty || property == ItemEnabledSelectorProperty) SynchronizePopup();
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == IsDropDownOpenProperty && _pendingClose)
        { _pendingClose = false; IsDropDownOpen = false; }
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { base.OnVisualRootChanged(e); if (e.NewRoot is null) CancelSearch(); SynchronizePopup(); }
    protected override void OnEffectiveInputStateChanged()
    { _pressState?.InputStateChanged(); base.OnEffectiveInputStateChanged(); if (!IsInputEnabled) { CancelSearch(); _popup?.Close(false); } RefreshSelectCommands(); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(CancelSearch);
        cleanup.Run(DetachEditor);
        cleanup.Run(() => _popup.Close());
        cleanup.Run(() => base.OnTemplateRemoving(e));
        cleanup.ThrowIfAny();
    }
    private bool IsDropDownToggleKey(KeyEventArgs key) => ControlKeyMap.Matches(this, key, ToggleDropDownCommand);
    // Let the combo handle opening the popup before inherited list navigation.
    internal override bool AcceptsSelectionKey(Key key, KeyEventArgs? input) => base.AcceptsSelectionKey(key, input) &&
        !IsEditable && key is not (Key.Space or Key.Return) &&
        (input is null || !IsDropDownToggleKey(input) &&
            (input.Modifiers != ModifierKeys.None || IsDropDownOpen || input.Key is not (Key.Down or Key.Up)));
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsInputEnabled || e.Handled || e.IsComposing) return;
        if (IsEditable) PreprocessKey(e, true);
        else base.OnKeyDown(e);
    }

    private bool HandleComboAction(KeyEventArgs? key, IDrawingElement target, RoutedCommand action)
    {
        if (!IsInputEnabled || key?.IsComposing == true) return false;
        if (key is not null && ReferenceEquals(key, _popupInput))
        {
            if (action == AcceptSuggestionCommand) { CommitSuggestion(); _popup.Close(); }
            else if (action == ToggleDropDownCommand) { if (!key.IsRepeat) _popup.Close(); }
            else return false;
            return true;
        }
        if (IsEditable && InEditor(target))
        {
            if (_editor?.EditingState?.Composition is not null) return false;
            if (action == CancelSuggestionCommand) { CancelSearch(); IsDropDownOpen = false; }
            else if (action == ToggleDropDownCommand) { if (key?.IsRepeat != true) IsDropDownOpen = !IsDropDownOpen; }
            else if (action == NextSuggestionCommand || action == PreviousSuggestionCommand)
                MoveSuggestion(action == NextSuggestionCommand ? 1 : -1);
            else if (action == AcceptSuggestionCommand && IsDropDownOpen) { CommitSuggestion(); _popup.Close(); }
            else return false;
            return true;
        }
        if (!ReferenceEquals(this, target)) return false;
        if (action == ToggleDropDownCommand || !IsEditable && (action == OpenDropDownCommand || action == AcceptSuggestionCommand))
        {
            if (key?.IsRepeat != true) { if (!IsEditable) Focus(); IsDropDownOpen = !IsDropDownOpen; }
            return true;
        }
        if (!IsEditable && !IsDropDownOpen && (action == NextSuggestionCommand || action == PreviousSuggestionCommand))
        { Focus(); IsDropDownOpen = true; return true; }
        return false;
    }

    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (IsDropDownOpen) { yield return "dropdown-open"; yield return "dropdownopen"; } if (IsEditable) yield return "editable"; if (_pressState?.IsPressed == true) yield return "pressed"; }
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.ComboBox;
    public DrawingSemanticExpansionState SemanticExpansionState => IsDropDownOpen ? DrawingSemanticExpansionState.Expanded : DrawingSemanticExpansionState.Collapsed;
    public bool SetSemanticExpanded(bool expanded) { if (IsDisposed || !IsVisible || !IsInputEnabled) return false; IsDropDownOpen = expanded; return !IsDisposed && IsDropDownOpen == expanded; }
    public override string? SemanticName => (IsEditable ? Text : SelectionBoxItem?.ToString() ?? PlaceholderText) + (HasValidationErrors ? ": " + ValidationMessage : "");
    public override bool IsSemanticEnabled => IsInputEnabled;
    public override bool InvokeSemantic() { if (!IsInputEnabled || !IsVisible) return false; Focus(); IsDropDownOpen = !IsDropDownOpen; return true; }
    protected override void OnDispose()
    {
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(() => _pressState?.Dispose());
        cleanup.Dispose(_press); cleanup.Dispose(_release); cleanup.Dispose(_contact); cleanup.Dispose(_listKey);
        cleanup.Run(ReleaseSelectedCaption);
        cleanup.Run(DisposeEditableInput);
        foreach (var item in _itemChanges) item.PropertyChanged -= OptionChanged;
        _itemChanges.Clear();
        cleanup.Dispose(_popup); cleanup.Dispose(_list); cleanup.Dispose(_empty); cleanup.Dispose(_body); cleanup.Run(() => base.OnDispose());
        cleanup.ThrowIfAny();
    }
    // The parent selector alone observes collection notifications. Sharing the observable IList
    // would map the same mutation twice when the parent synchronizes selection before the child callback.
    private sealed class IndexedView(DrawingComboBox owner) : System.Collections.IList
    {
        private System.Collections.IList Items => owner.IsEditable && owner._suggestions is not null ? owner._suggestions : (System.Collections.IList)owner.IndexedItems;
        public int Count => Items.Count;
        public bool IsReadOnly => true;
        public bool IsFixedSize => false;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public object? this[int index] { get => Items[index]; set => throw new NotSupportedException(); }
        public bool Contains(object? value) => Items.Contains(value);
        public int IndexOf(object? value) => Items.IndexOf(value);
        public void CopyTo(Array array, int index) => Items.CopyTo(array, index);
        public System.Collections.IEnumerator GetEnumerator() => Items.GetEnumerator();
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}
