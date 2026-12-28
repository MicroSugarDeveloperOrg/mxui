using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, bool> DefaultActiveFirstOptionProperty = BindableProperty<DrawingComboBox, bool>.Create(nameof(DefaultActiveFirstOption), false);
    public bool DefaultActiveFirstOption { get => GetValue(DefaultActiveFirstOptionProperty); set => SetValue(DefaultActiveFirstOptionProperty, value); }
    public static readonly BindableProperty<DrawingComboBox, bool> IsEditableProperty = BindableProperty<DrawingComboBox, bool>.Create(nameof(IsEditable), false,
        coerceValue: static (box, value) => value || box.IsSearchEnabled,
        propertyChanging: static (box, _, value) => box.ValidateTemplateMode(nameof(IsEditable), value),
        propertyChanged: static (box, _, _) => box.EditableChanged(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingComboBox, string> TextProperty = BindableProperty<DrawingComboBox, string>.Create(nameof(Text), "",
        validateValue: static (_, value) => value is not null, propertyChanged: static (box, _, _) => box.TextChangedCore(), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingComboBox, bool> IsTextSearchEnabledProperty = BindableProperty<DrawingComboBox, bool>.Create(nameof(IsTextSearchEnabled), true,
        propertyChanged: static (box, _, _) => box.RefreshSuggestions(false));
    public static readonly BindableProperty<DrawingComboBox, DrawingTextSearchMode> TextSearchModeProperty = BindableProperty<DrawingComboBox, DrawingTextSearchMode>.Create(nameof(TextSearchMode), DrawingTextSearchMode.StartsWith,
        validateValue: static (_, value) => value >= DrawingTextSearchMode.StartsWith && value <= DrawingTextSearchMode.Custom, propertyChanged: static (box, _, _) => box.RefreshSuggestions(false));
    public static readonly BindableProperty<DrawingComboBox, int> MinimumPrefixLengthProperty = BindableProperty<DrawingComboBox, int>.Create(nameof(MinimumPrefixLength), 0,
        validateValue: static (_, value) => value >= 0, propertyChanged: static (box, _, _) => box.RefreshSuggestions(false));
    public static readonly BindableProperty<DrawingComboBox, int> SearchDelayProperty = BindableProperty<DrawingComboBox, int>.Create(nameof(SearchDelay), 0,
        validateValue: static (_, value) => value >= 0);
    public static readonly BindableProperty<DrawingComboBox, IDrawingSuggestionProvider?> SuggestionProviderProperty = BindableProperty<DrawingComboBox, IDrawingSuggestionProvider?>.Create(nameof(SuggestionProvider), null,
        propertyChanged: static (box, _, _) => box.RefreshSuggestions(false));
    public static readonly BindableProperty<DrawingComboBox, Func<object?, string>?> TextSelectorProperty = BindableProperty<DrawingComboBox, Func<object?, string>?>.Create(nameof(TextSelector), null,
        propertyChanged: static (box, _, _) => { box.RefreshSelectionBox(); box.UpdateTextFromSelection(); box.RefreshOptionLabels(); box.RefreshSuggestions(false); box.SynchronizePopup(); });
    public bool IsEditable { get => GetValue(IsEditableProperty); set => SetValue(IsEditableProperty, value); }
    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsTextSearchEnabled { get => GetValue(IsTextSearchEnabledProperty); set => SetValue(IsTextSearchEnabledProperty, value); }
    public DrawingTextSearchMode TextSearchMode { get => GetValue(TextSearchModeProperty); set => SetValue(TextSearchModeProperty, value); }
    public int MinimumPrefixLength { get => GetValue(MinimumPrefixLengthProperty); set => SetValue(MinimumPrefixLengthProperty, value); }
    public int SearchDelay { get => GetValue(SearchDelayProperty); set => SetValue(SearchDelayProperty, value); }
    public IDrawingSuggestionProvider? SuggestionProvider { get => GetValue(SuggestionProviderProperty); set => SetValue(SuggestionProviderProperty, value); }
    public Func<object?, string>? TextSelector { get => GetValue(TextSelectorProperty); set => SetValue(TextSelectorProperty, value); }
    public bool IsSearching { get; private set; }
    public string? SearchError { get; private set; }
    public static readonly BindableProperty<DrawingComboBox, object?> SelectedSuggestionProperty =
        BindableProperty<DrawingComboBox, object?>.Create(nameof(SelectedSuggestion), null,
            propertyChanged: static (box, _, item) => box.SuggestionSelectionChanged(item), defaultBindingMode: BindingMode.TwoWay);
    /// <summary>The committed suggestion, including provider results outside ItemsSource. SelectedIndex/SelectedItem keep their source-index contract.</summary>
    public object? SelectedSuggestion { get => GetValue(SelectedSuggestionProperty); set => SetValue(SelectedSuggestionProperty, value); }
    public event EventHandler? TextChanged;
    public event EventHandler? SuggestionChosen;
    DrawingTextEditorSession? _editorSession;
    IDrawingTextEditorPart? _editor => _editorSession is { IsActive: true } session ? session.Editor : null;
    IDisposable? _editKeys;
    List<object?>? _suggestions;
    List<int>? _suggestionIndexes;
    CancellationTokenSource? _search;
    long _searchVersion;
    bool _changingText, _acceptSearch, _initialized, _typing, _listAll;
    /// <summary>Snapshot of the current suggestions; selected item indices always refer to the original ItemsSource.</summary>
    public IReadOnlyList<object?> Suggestions => _suggestions?.AsReadOnly() ?? (IReadOnlyList<object?>)Array.Empty<object?>();
    void InitializeEditableInput()
    {
        _initialized = true;
        _editKeys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, args) =>
        {
            if (!IsEditable || !IsInputEnabled || !InEditor(args.OriginalSource)) return;
            if (args.Key.IsComposing || _editor?.EditingState?.Composition is not null) return;
            if (!args.Handled && args.Key.IsTextInputReserved)
                args.Handled = TryInvokeInputBinding(args.Key, true, args.OriginalSource);
        }, handledEventsToo: true);
    }

    private void MoveSuggestion(int direction)
    {
        IsDropDownOpen = true;
        if (_dropdownSource.Count == 0) return;
        var next = _list.SelectedIndex < 0 && direction < 0 ? _dropdownSource.Count - 1 : _list.SelectedIndex + direction;
        next = Math.Max(0, Math.Min(_dropdownSource.Count - 1, next));
        while (next >= 0 && next < _dropdownSource.Count && !_list.IsItemEnabled(next)) next += direction;
        if (next >= 0 && next < _dropdownSource.Count) { _list.SelectedIndex = next; _list.ScrollIntoView(next); }
    }

    bool InEditor(IDrawingElement? element)
        => _editor is not null && DrawingInputOwnership.BelongsTo(element, _editor);
    bool ReservesEditorKey(KeyEventArgs key) => IsEditable && IsInputEnabled &&
        (ControlKeyMap.Matches(this, key, CancelSuggestionCommand) || IsDropDownToggleKey(key) ||
            ControlKeyMap.Matches(this, key, NextSuggestionCommand) || ControlKeyMap.Matches(this, key, PreviousSuggestionCommand) ||
            IsDropDownOpen && ControlKeyMap.Matches(this, key, AcceptSuggestionCommand));
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    {
        base.OnApplyTemplate(args);
        if (args.NameScope.Find<IDrawingTextEditorPart>("PART_EditableTextBox") is { } editor)
        {
            var session = DrawingTextEditorSession.Attach(this, args, editor, ReservesEditorKey, EditorChanged);
            if (!session.IsActive) return;
            _editorSession = session;
            ApplyEditorMaxLength();
            session.Initialize(() => editor.Text = Text);
        }
        if (ReferenceEquals(TemplateNameScope, args.NameScope)) { EditableChanged(); ResetSearchInput(); }
    }
    void DetachEditor() { var session = _editorSession; _editorSession = null; session?.Dispose(); }
    void EditorChanged(object? sender, EventArgs args)
    {
        if (_changingText || IsDisposed || !IsInputEnabled || !IsEditable || _editor is null) return;
        if (IsSearchEnabled) { var query = _editor.Text; if (!IsDropDownOpen) IsDropDownOpen = true; SearchText = query; }
        else { _typing = true; try { Text = _editor.Text; } finally { _typing = false; } }
        RefreshSelectCommands();
    }
    void EditableChanged()
    {
        if (!_initialized) return;
        ReCoerceValue(IsTabStopProperty);
        if (IsEditable) RefreshSuggestions(false); else { CancelSearch(); _suggestions = null; _suggestionIndexes = null; SynchronizePopup(); }
        InvalidateVisual();
    }
    void TextChangedCore()
    {
        if (_changingText || !_initialized) return;
        // Publish editor text, selection, candidates and popup state as one scene update.
        // Host caret/focus observers must not lay out the transient old candidate list during an edit.
        using var update = DrawingUpdates.Begin(this);
        _changingText = true;
        try { if (_editor is not null && _editor.Text != Text) _editor.Text = Text; SelectedIndex = -1; SelectedSuggestion = null; }
        finally { _changingText = false; }
        TextChanged?.Invoke(this, EventArgs.Empty);
        // Only typing opens the list (WPF, Avalonia): code and bindings refresh the query, and an open list follows it.
        _listAll = false;
        RefreshSuggestions(_typing && IsEditable && _editor?.IsFocused == true);
    }
    string ItemText(object? item) => DrawingItemTextSearch.For(item) ?? TextSelector?.Invoke(item) ??
        (_selectedCaption is not null && ReferenceEquals(item, _selectedCaption.DataContext)
            ? _selectedCaption.Text : DisplayMemberBinding?.ItemText(item)) ?? item?.ToString() ?? "";
    void UpdateTextFromSelection(bool selectionChanged = false)
    {
        if (_changingText || !IsEditable || SelectedIndex < 0 && !IsSearchEnabled && !(selectionChanged && SelectedSuggestion is not null)) return;
        _changingText = true;
        try { SelectedSuggestion = SelectedItem; Text = SelectedIndex < 0 ? "" : ItemText(SelectedItem); if (_editor is not null && (!IsSearchEnabled || !IsDropDownOpen)) _editor.Text = Text; }
        finally { _changingText = false; }
        TextChanged?.Invoke(this, EventArgs.Empty);
    }
    void SuggestionSelectionChanged(object? item)
    {
        if (_changingText || !_initialized || IsDisposed || !IsEditable) return;
        using var update = DrawingUpdates.Begin(this);
        _changingText = true;
        try
        {
            SelectedIndex = item is null ? -1 : ((System.Collections.IList)IndexedItems).IndexOf(item);
            Text = item is null ? "" : ItemText(item);
            if (_editor is DrawingTextBox box) box.ReplaceText(Text, new(Text.Length, 0));
            else if (_editor is { } editor) { editor.Text = Text; editor.Selection = new(Text.Length, 0); }
        }
        finally { _changingText = false; }
        TextChanged?.Invoke(this, EventArgs.Empty); RefreshSuggestions(false); RefreshSelectCommands();
    }
    int SuggestionIndexOfSelection() => SelectedIndex < 0
        ? SelectedSuggestion is null ? -1 : _suggestions?.IndexOf(SelectedSuggestion) ?? -1
        : _suggestionIndexes?.IndexOf(SelectedIndex) ?? SelectedIndex;
    void CommitSuggestion()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _dropdownSource.Count) return;
        if (!_list.IsItemEnabled(_list.SelectedIndex)) return;
        var index = _list.SelectedIndex; var item = _dropdownSource[index];
        var query = IsSearchEnabled ? SearchText : Text;
        _changingText = true;
        try
        {
            SelectedIndex = _suggestionIndexes is not null ? _suggestionIndexes[index] : index;
            SelectedSuggestion = item; Text = CommittedText(item, query);
            if (_editor is not null) { _editor.Text = Text; _editor.Selection = new(Text.Length, 0); }
        }
        finally { _changingText = false; }
        TextChanged?.Invoke(this, EventArgs.Empty); SuggestionChosen?.Invoke(this, EventArgs.Empty);
    }
    void CancelSearch()
    {
        ++_searchVersion; _acceptSearch = false; var previous = _search; _search = null;
        previous?.Cancel(); previous?.Dispose();
        if (IsSearching) { IsSearching = false; RaisePropertyChanged(nameof(IsSearching)); RefreshAffordances(); }
    }
    void RefreshSuggestions(bool open)
    {
        if (!_initialized || IsDisposed || !IsEditable) return;
        using var update = DrawingUpdates.Begin(this);
        CancelSearch(); SearchError = null; RaisePropertyChanged(nameof(SearchError));
        var query = IsSearchEnabled ? SearchText : Text;
        var limit = SuggestionLimit;
        var items = new List<object?>(); var indexes = new List<int>();
        var source = (System.Collections.IList)IndexedItems;
        if (_listAll)
        {
            // The drop-down button lists the local source in order, without the prefix length, filters or provider.
            for (var i = 0; i < source.Count && items.Count < limit; i++) { items.Add(source[i]); indexes.Add(i); }
            PublishSuggestions(items, indexes, open);
            return;
        }
        if (query.Length < MinimumPrefixLength) { OnSuggestionsSuppressed(query); PublishSuggestions([], [], false); return; }
        if (!_populateAccepted && !OnPopulating(query)) return; // the handler populates and calls PopulateComplete
        _populateAccepted = false;
        if (SuggestionProvider is { } provider)
        {
            // Never allow an old query's rows to be committed while its replacement is pending.
            _suggestions = []; _suggestionIndexes = [];
            _syncing = true;
            try { _list.RefreshItems(); } finally { _syncing = false; }
            SynchronizePopup(); RaisePropertyChanged(nameof(Suggestions));
            _search = new(); _acceptSearch = true; IsSearching = true; RaisePropertyChanged(nameof(IsSearching)); RefreshAffordances();
            _ = SearchAsync(provider, query, _search.Token, _searchVersion, open); return;
        }
        for (var i = 0; i < source.Count && items.Count < limit; i++)
        {
            var candidate = ItemText(source[i]);
            var mode = IsSearchEnabled && GetValueSource(TextSearchModeProperty) == ValueSource.Default ? DrawingTextSearchMode.Contains : TextSearchMode;
            if (IsTextSearchEnabled && !(OptionFilter?.Invoke(source[i], query) ?? FilterSuggestion(source[i], candidate, query) ?? DrawingTextSearch.Matches(mode, candidate, query))) continue;
            items.Add(source[i]); indexes.Add(i);
        }
        PublishSuggestions(items, indexes, open);
        OnPopulated(items, query);
    }
    async Task SearchAsync(IDrawingSuggestionProvider provider, string text, CancellationToken token, long version, bool open)
    {
        var dispatcher = MxuiApplication.SharedApplication?.Dispatcher;
        try
        {
            if (SearchDelay > 0) await Task.Delay(SearchDelay, token);
            var result = (await provider.SearchAsync(text, token))?.ToArray() ?? [];
            void Apply()
            {
                if (IsDisposed || !_acceptSearch || token.IsCancellationRequested || version != _searchVersion || !IsEditable) return;
                IsSearching = false; RaisePropertyChanged(nameof(IsSearching)); RefreshAffordances();
                var source = (System.Collections.IList)IndexedItems;
                var published = result.Take(SuggestionLimit).ToList();
                PublishSuggestions(published, published.Select(source.IndexOf).ToList(), open && _editor?.IsFocused == true);
                OnPopulated(published, text);
            }
            if (dispatcher?.IsInvokeRequired == true) await dispatcher.InvokeAsync(Apply); else Apply();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            void Fail() { if (IsDisposed || version != _searchVersion || token.IsCancellationRequested) return; IsSearching = false; SearchError = error.Message; RaisePropertyChanged(nameof(IsSearching)); RefreshAffordances(); RaisePropertyChanged(nameof(SearchError)); PublishSuggestions([], [], false); }
            // Application teardown can reject dispatch. Do not leak a faulted fire-and-forget task.
            try { if (dispatcher?.IsInvokeRequired == true) await dispatcher.InvokeAsync(Fail); else Fail(); }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }
    }
    void PublishSuggestions(List<object?> items, List<int> indexes, bool open)
    {
        using var update = DrawingUpdates.Begin(this);
        var unchanged = _suggestions is not null && _suggestionIndexes is not null && _suggestions.Count == items.Count &&
            Enumerable.Range(0, items.Count).All(index => ReferenceEquals(_suggestions[index], items[index])) && _suggestionIndexes.SequenceEqual(indexes);
        _suggestions = items; _suggestionIndexes = indexes;
        _syncing = true;
        try { if (unchanged) _list.SynchronizeContainers(); else _list.RefreshItems(); } finally { _syncing = false; }
        SynchronizePopup(); RaisePropertyChanged(nameof(Suggestions));
        if ((IsSearchEnabled || DefaultActiveFirstOption) && IsDropDownOpen && _list.SelectedIndex < 0)
            for (var i = 0; i < _dropdownSource.Count; i++) if (_list.IsItemEnabled(i)) { _list.SelectedIndex = i; break; }
        if (open && items.Count > 0) IsDropDownOpen = true;
        else if (items.Count == 0 && !IsSearchEnabled) IsDropDownOpen = false;
        if (IsSearchEnabled && open) IsDropDownOpen = true;
    }
    void DisposeEditableInput()
    {
        var keys = _editKeys; _editKeys = null; _suggestions = null; _suggestionIndexes = null;
        var cleanup = new DrawingNotificationBatch();
        cleanup.Run(CancelSearch); cleanup.Run(DetachEditor); cleanup.Dispose(keys); cleanup.ThrowIfAny();
    }
}
/// <summary>Editable-first variant; it uses the same editor, popup and selection lifecycle as ComboBox.</summary>
public partial class DrawingAutoCompleteBox : DrawingComboBox
{
    static DrawingAutoCompleteBox() { DefaultActiveFirstOptionProperty.OverrideMetadata<DrawingAutoCompleteBox, bool>(true); }
    public DrawingAutoCompleteBox() { IsEditable = true; MinimumPrefixLength = 1; }
    public override bool IsSuggestionOnly => true;
    protected override bool CanShowDropDown => Suggestions.Count > 0;
    public override Type StyleKey => typeof(DrawingComboBox);
}
