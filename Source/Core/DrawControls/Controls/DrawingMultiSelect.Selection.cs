using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingMultiSelect
{
    private void ChangeSource()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        if (ItemsSource is INotifyCollectionChanged source) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingMultiSelect>(source, this,
            static (owner, _, _) => owner.RebuildOptions());
        RebuildOptions();
    }
    private object? ValueOf(object? item) => ItemValueSelector is { } selector ? selector(item) : item;
    private string LabelOf(object? item) => TextSelector?.Invoke(item) ?? item?.ToString() ?? string.Empty;
    private void RebuildOptions()
    {
        if (IsDisposed || _models is null) return;
        var items = ItemsSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        var next = new HashSet<INotifyPropertyChanged>(items.OfType<INotifyPropertyChanged>(), ReferenceComparer.Instance);
        foreach (var old in _models.Keys.Where(item => !next.Contains(item)).ToArray()) { _models[old].Dispose(); _models.Remove(old); }
        foreach (var model in next) if (!_models.ContainsKey(model)) _models.Add(model,
            new DrawingWeakPropertySubscription<DrawingMultiSelect>(model, this, static (owner, _, _, _) => owner.RebuildOptions()));
        var keys = new HashSet<object?>(); var options = new List<DrawingMultiSelectOption>();
        foreach (var item in items)
        {
            var value = ValueOf(item); if (!keys.Add(value)) continue;
            options.Add(new(item, value, LabelOf(item), item is not IDrawingElement { IsInputEnabled: false } && ItemEnabledSelector?.Invoke(item) != false));
        }
        _options = options.ToArray(); RefreshSelection();
    }
    private void ReadValues()
    {
        if (_publishing || IsDisposed) return;
        _valuesSubscription?.Dispose(); _valuesSubscription = null;
        if (SelectedValues is INotifyCollectionChanged changes) _valuesSubscription = new DrawingWeakCollectionSubscription<DrawingMultiSelect>(changes, this,
            static (owner, _, _) => owner.ReadValues());
        var next = SelectedValues.Distinct().ToArray();
        var changed = !_values.SequenceEqual(next);
        _values.Clear(); _values.AddRange(next); RefreshSelection();
        if (changed) { _pendingCommand = true; SelectionChanged?.Invoke(this, EventArgs.Empty); }
        ExecuteSelectionCommand();
    }
    private void SetValues(IEnumerable<object?> values)
    {
        if (IsDisposed) return;
        SelectedValues = Array.AsReadOnly(values.Distinct().ToArray());
    }
    private void RefreshSelection()
    {
        if (_list is null || IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        using var styles = DrawingStyles.BeginUpdate();
        var entries = new List<DrawingMultiSelectEntry>();
        foreach (var value in _values)
        {
            var option = _options.FirstOrDefault(item => Equals(item.Value, value));
            entries.Add(option is null ? new(value, value, value?.ToString() ?? string.Empty, true) : new(value, option.Item, option.Text, option.IsEnabled));
        }
        Selection = entries.AsReadOnly(); SelectedItems = Array.AsReadOnly(entries.Select(item => item.Item).ToArray());
        foreach (var option in _options)
        {
            var selected = _values.Contains(option.Value);
            if (option.IsSelected != selected) option.IsSelected = selected;
            var selectable = option.IsEnabled && (selected || _values.Count < MaxSelectionCount);
            if (option.IsSelectable != selectable) option.IsSelectable = selectable;
        }
        RaisePropertyChanged(nameof(Selection)); RaisePropertyChanged(nameof(SelectedItems));
        RaisePropertyChanged(nameof(SelectionCount)); RaisePropertyChanged(nameof(HasSelection)); RaisePropertyChanged(nameof(IsPlaceholderVisible)); RaisePropertyChanged(nameof(CanClear));
        _clearAction?.RaiseCanExecuteChanged(); RefreshAffordances(); NotifyPresentation(); RefreshCandidates();
    }
    private void RefreshCandidates()
    {
        if (_list is null || IsDisposed) return;
        var query = IsSearchEnabled ? SearchText : string.Empty;
        var candidates = new List<DrawingMultiSelectOption>();
        foreach (var option in _options)
        {
            if (HideSelectedOptions && option.IsSelected) continue;
            if (query.Length > 0 && !(OptionFilter?.Invoke(option.Item, query) ??
                CultureInfo.CurrentCulture.CompareInfo.IndexOf(option.Text, query, CompareOptions.IgnoreCase) >= 0)) continue;
            candidates.Add(option);
        }
        var token = query.Trim();
        var tokenValue = token.Length > 0 && Mode == DrawingMultiSelectMode.Tags ? TokenValue(token) : null;
        if (Mode == DrawingMultiSelectMode.Tags && token.Length > 0 && !_options.Any(item =>
            string.Equals(item.Text, token, StringComparison.CurrentCultureIgnoreCase) || Equals(item.Value, tokenValue)))
        {
            var value = tokenValue;
            if (!_values.Contains(value)) candidates.Insert(0, new(token, value, token, true, true) { IsSelectable = _values.Count < MaxSelectionCount });
        }
        var same = candidates.Count == _candidates.Length && candidates.Select((item, index) => ReferenceEquals(item, _candidates[index])).All(equal => equal);
        _syncing = true;
        try
        {
            if (!same)
            {
                var activeValue = _list.SelectedItem is DrawingMultiSelectOption active ? active.Value : null;
                _candidates = candidates.ToArray(); _list.ItemsSource = _candidates;
                var activeIndex = Array.FindIndex(_candidates, item => item.IsSelectable && Equals(item.Value, activeValue));
                if (activeIndex < 0) activeIndex = Array.FindIndex(_candidates, item => item.IsSelectable);
                _list.SelectedIndex = activeIndex;
            }
            else _list.SynchronizeContainers();
        }
        finally { _syncing = false; }
        RaisePropertyChanged(nameof(Candidates)); SynchronizePopup();
    }
    public bool AddSelection(object? value)
    {
        if (IsDisposed || !IsInputEnabled || _values.Contains(value) || _values.Count >= MaxSelectionCount) return false;
        var option = _options.FirstOrDefault(item => Equals(item.Value, value));
        if (option is { IsEnabled: false } || option is null && Mode != DrawingMultiSelectMode.Tags) return false;
        SetValues(_values.Concat(new[] { value })); return _values.Contains(value);
    }
    public bool CanRemove(object? value) => !IsDisposed && IsInputEnabled && _values.Contains(value) && _options.FirstOrDefault(item => Equals(item.Value, value))?.IsEnabled != false;
    public bool RemoveSelection(object? value)
    {
        if (!CanRemove(value)) return false;
        SetValues(_values.Where(item => !Equals(item, value)).ToArray()); return !_values.Contains(value);
    }
    public bool ToggleSelection(object? value) => _values.Contains(value) ? RemoveSelection(value) : AddSelection(value);
    public bool Clear()
    {
        if (!CanClear) return false;
        SetValues(Array.Empty<object?>()); SearchText = string.Empty; return _values.Count == 0;
    }
    private object? TokenValue(string token) => TagValueFactory?.Invoke(token) ?? token;
    private bool AddToken(string token)
    {
        token = token.Trim(); if (token.Length == 0) return true;
        var parsed = TokenValue(token);
        var option = _options.FirstOrDefault(item => string.Equals(item.Text, token, StringComparison.CurrentCultureIgnoreCase) || Equals(item.Value, parsed));
        var value = option is null ? parsed : option.Value;
        return _values.Contains(value) || AddSelection(value);
    }
    public bool CommitText()
    {
        if (Mode != DrawingMultiSelectMode.Tags || SearchText.Trim().Length == 0 || EditorPart?.EditingState?.Composition is not null || !IsInputEnabled) return false;
        if (!AddToken(SearchText)) return false;
        if (AutoClearSearchValue) SearchText = string.Empty;
        return true;
    }
    private void QueryChanged()
    {
        if (IsDisposed || _list is null) return;
        using var update = DrawingUpdates.Begin(this);
        if (Mode == DrawingMultiSelectMode.Tags && EditorPart?.EditingState?.Composition is null)
        {
            var start = 0; var query = SearchText;
            while (start < query.Length)
            {
                var at = -1; var length = 0;
                foreach (var separator in TokenSeparators.Where(value => !string.IsNullOrEmpty(value)))
                {
                    var found = query.IndexOf(separator, start, StringComparison.Ordinal);
                    if (found >= 0 && (at < 0 || found < at)) { at = found; length = separator.Length; }
                }
                if (at < 0 || !AddToken(query.Substring(start, at - start))) break;
                start = at + length;
            }
            if (start > 0) _pendingQuery = query.Substring(start);
        }
        SynchronizeEditor(); RaisePropertyChanged(nameof(IsPlaceholderVisible)); NotifyPresentation(); RefreshCandidates();
    }
    private void ExecuteSelectionCommand()
    {
        if (!_pendingCommand || IsDisposed || IsPropertySetting(SelectedValuesProperty)) return;
        _pendingCommand = false;
        if (SelectionChangedCommand is { } command)
        {
            var parameter = SelectionChangedCommandParameter ?? SelectedValues;
            if (command.CanExecute(parameter)) command.Execute(parameter);
        }
    }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == SearchTextProperty && _pendingQuery is { } query) { _pendingQuery = null; SearchText = query; }
        if (property == SelectedValuesProperty && !_publishing && !SelectedValues.SequenceEqual(_values))
        {
            _publishing = true;
            try { SelectedValues = Array.AsReadOnly(_values.ToArray()); }
            finally { _publishing = false; }
        }
        if (property == IsDropDownOpenProperty && _pendingClose) { _pendingClose = false; IsDropDownOpen = false; }
        ExecuteSelectionCommand();
    }
}
