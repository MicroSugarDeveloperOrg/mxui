using System.Collections;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Adaptive hierarchical picker. Each open level owns one virtualized ListBox;
/// collapsed branches have no visuals and lazy children use TreeSelect's bounded loader.</summary>
public class DrawingCascader : DrawingTreeSelect
{
    private const double ColumnWidth = 180;
    private const double ColumnSpacing = 4;
    private const double CompactBreakpoint = ColumnWidth * 3 + ColumnSpacing * 2;
    private DrawingGrid? _presenter;
    private DrawingButton? _back;
    private DrawingScrollViewer? _columnViewport;
    private DrawingStack? _columns;
    private readonly List<SelectionLevel> _levels = new();
    private readonly List<object?> _browsePath = new();
    private readonly List<IDisposable> _levelKeys = new();
    private bool _refreshingLevels;
    private int _activeLevel;
    private double? _compactWidth;
    private (int Level, object Branch)? _advanceOnLoad;
    private string _appliedSearchText = "";
    private PopupPosition? _savedPosition;
    private PopupPosition? _openingPosition;
    private sealed record PopupPosition(object? Selection, string Search, object?[] Path, double[] Offsets, int ActiveLevel);
    public int OpenLevelCount => _levels.Count;
    internal bool OwnsPopupLevel(DrawingListBox list) => list is SelectionLevel level && _levels.Contains(level);
    protected override bool MatchDropDownToControlWidth => false;
    public bool BrowseItem(int level, object item)
    {
        if (IsDisposed || !IsInputEnabled || level < 0 || level >= _levels.Count || !IsLevelItemEnabled(item)) return false;
        _levels[level].SelectedItem = item; return ReferenceEquals(_levels[level].SelectedItem, item);
    }
    public DrawingCascader()
    {
        IsLeafSelectionOnly = true;
        LoadCompleted += AdvanceAfterLoad;
    }
    protected override DrawingElement CreatePopupPresenter()
    {
        _columns = new DrawingStack { Orientation = Orientation.Horizontal, Spacing = ColumnSpacing };
        _columnViewport = new DrawingScrollViewer { Content = _columns, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _columnViewport.SizeChanged += ColumnViewportSizeChanged;
        _back = new DrawingButton { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Left,
            Command = new Command(() => NavigateToLevel(_activeLevel - 1, returning: true)) };
        _back.SetControlText(DrawingButton.ContentProperty, "Navigation.Back");
        _presenter = new DrawingGrid { Width = 560, Height = MaxDropDownHeight };
        _presenter.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _presenter.RowDefinitions.Add(new RowDefinition { Height = GridLength.Star(1) });
        DrawingGrid.SetRow(_columnViewport, 1);
        _presenter.Children.Add(_back);
        _presenter.Children.Add(_columnViewport);
        _presenter.SizeChanged += PresenterSizeChanged;
        return _presenter;
    }

    private void ColumnViewportSizeChanged(object? sender, EventArgs args)
    {
        if (_compactWidth is not null) PresentLevels();
    }

    private void PresenterSizeChanged(object? sender, EventArgs args)
    {
        var width = _presenter!.LayoutRect.Width;
        var compact = width > 0 && width < CompactBreakpoint ? width : (double?)null;
        if (_compactWidth == compact) return;
        var focus = (VisualRoot as DrawingScene)?.ViewportFocus;
        if (_compactWidth is null && compact is not null)
        {
            var focusedLevel = _levels.FindIndex(level => DrawingInputOwnership.BelongsTo(focus, level));
            if (focusedLevel >= 0) _activeLevel = focusedLevel;
        }
        _compactWidth = compact;
        using var update = DrawingUpdates.Begin(this);
        var backHadFocus = ReferenceEquals(focus, _back);
        PresentLevels();
        if (compact is not null && _levels.Count > 0) PendingItem = _levels[_activeLevel].SelectedItem;
        if (backHadFocus && _back is { IsVisible: false }) FocusLevel(_activeLevel);
    }

    private void PresentLevels()
    {
        _activeLevel = Math.Min(_activeLevel, Math.Max(0, _levels.Count - 1));
        var compact = _compactWidth is { };
        var height = compact && _columnViewport!.LayoutRect.Height > 0
            ? Math.Min(_columnViewport.LayoutRect.Height, MaxDropDownHeight)
            : MaxDropDownHeight;
        if (_columnViewport is not null)
            _columnViewport.HorizontalScrollBarVisibility = compact ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        for (var index = 0; index < _levels.Count; index++)
        {
            var level = _levels[index];
            level.Width = _compactWidth ?? ColumnWidth;
            level.Height = height;
            level.IsVisible = !compact || index == _activeLevel;
        }
        if (_back is not null) _back.IsVisible = compact && _activeLevel > 0;
    }

    protected override void RefreshPopupPresenter(IEnumerable items)
    {
        if (_columns is null || _refreshingLevels) return;
        _refreshingLevels = true;
        var previousLevel = _compactWidth is not null
            ? (VisualRoot as DrawingScene)?.ViewportFocus as SelectionLevel : null;
        if (previousLevel is not null && !_levels.Contains(previousLevel)) previousLevel = null;
        try
        {
            _presenter!.Height = MaxDropDownHeight;
            var searchChanged = _appliedSearchText != SearchText;
            if (searchChanged)
            {
                _appliedSearchText = SearchText;
                ResetBrowsePathToSelection();
                _activeLevel = Math.Max(0, _browsePath.Count - 1);
                _advanceOnLoad = null;
            }
            SetLevel(0, items);
            if (searchChanged) _levels[0].RestoreOffset(0);
            var count = 1;
            if (SearchText.Length == 0)
                for (var index = 0; index < _browsePath.Count; index++)
                {
                    var parent = _browsePath[index];
                    if (_levels[index].SelectedItem is not { } selected || !ReferenceEquals(selected, parent)) { _browsePath.RemoveRange(index, _browsePath.Count - index); break; }
                    if (parent is null || ChildrenOf(parent) is not { } children || !ContainsChildren(children)) break;
                    SetLevel(index + 1, children); count = index + 2;
                }
            TrimLevels(count);
            PresentLevels();
        }
        finally { _refreshingLevels = false; }
        if (previousLevel is not null && _levels.Count > 0 && !ReferenceEquals(previousLevel, _levels[_activeLevel]))
        {
            PendingItem = _levels[_activeLevel].SelectedItem;
            FocusLevel(_activeLevel, preferSelection: true);
        }
    }
    private void SetLevel(int index, IEnumerable items)
    {
        if (index >= 256) throw new InvalidOperationException("Cascader exceeds 256 levels.");
        if (_levels.Count <= index)
        {
            var list = new SelectionLevel(this) { Width = ColumnWidth, ItemExtent = 32, SemanticItemNameSelector = Label,
                ItemTemplate = new DrawingDataTemplate(item => new DrawingTextBlock { Text = Label(item) + (HasChildren(item) ? "  ›" : "") }) };
            _levels.Add(list); _columns!.Children.Add(list);
            list.SelectionChanged += (_, _) => LevelSelected(index, list);
            _levelKeys.Add(DrawingTree.AddHandler(list, DrawingInputRoutedEvents.KeyDown, (_, args) =>
            {
                if (args.Handled || args.Key.IsComposing || args.Key.Modifiers != ModifierKeys.None || !DrawingInputOwnership.BelongsTo(args.OriginalSource, list)) return;
                var key = DrawingFlowLayout.LogicalKey(this, args.Key.Key);
                if (key == Key.Enter && !args.Key.IsRepeat) list.SelectCursor();
                if (key == Key.Left && index > 0)
                {
                    if (_compactWidth is null || !args.Key.IsRepeat) NavigateToLevel(index - 1, returning: true);
                    args.Handled = true;
                }
                else if (key is Key.Right or Key.Enter &&
                         (_compactWidth is null || !args.Key.IsRepeat) && TryAdvance(index, list.SelectedItem))
                    args.Handled = true;
            }, handledEventsToo: true));
        }
        var level = _levels[index]; level.ItemsSource = items;
        level.AutomationName = index == 0 ? AutomationName ?? PlaceholderText : index - 1 < _browsePath.Count ? Label(_browsePath[index - 1]) : null;
        if (index < _browsePath.Count)
        {
            var selected = _browsePath[index];
            var reachable = items.Cast<object?>().Take(100001).Any(item => ReferenceEquals(item, selected));
            level.SelectedItem = reachable ? selected : null;
        }
    }
    private sealed class SelectionLevel(DrawingCascader owner) : DrawingListBox
    {
        public override Type StyleKey => typeof(DrawingListBox);
        internal double Offset => (Scroll as DrawingScrollViewer)?.VerticalOffset ?? 0;
        internal void RestoreOffset(double offset) => (Scroll as DrawingScrollViewer)?.ScrollTo(offset);

        // A visible keyboard cursor may differ from the selected branch. Moving
        // focus between columns must not retire that branch's descendant columns.
        internal bool FocusVisibleCursor()
        {
            if (Scroll is not DrawingScrollViewer
                { Items: { IsHorizontal: false } items, VerticalOffset: > 0 } scroll) return false;
            var start = items.RealizationStart;
            var end = Math.Min(SemanticItemCount, start + items.ItemContainers.Count);
            bool Visible(int index)
            {
                if (index < start || index >= end || !IsItemEnabled(index)) return false;
                var bounds = items.GetItemBounds(index);
                return bounds.Top >= scroll.VerticalOffset && bounds.Bottom <= scroll.VerticalOffset + scroll.ViewportHeight;
            }
            if (Visible(SelectedIndex)) { MoveSelectionCursor(SelectedIndex); return true; }
            if (Visible(CurrentSelectionIndex)) { MoveSelectionCursor(CurrentSelectionIndex); return true; }
            for (var index = start; index < end; index++)
                if (Visible(index)) { MoveSelectionCursor(index); return true; }
            return false;
        }
        internal bool RevealSelection()
        {
            if (!IsItemEnabled(SelectedIndex)) return false;
            MoveSelectionCursor(SelectedIndex);
            ScrollIntoView(SelectedIndex);
            return true;
        }
        internal void SelectCursor()
        {
            var index = CurrentSelectionIndex;
            if (index != SelectedIndex && IsItemEnabled(index)) SelectedIndex = index;
        }
        protected override void OnSemanticSelectionApplied(int index, bool selected)
        {
            base.OnSemanticSelectionApplied(index, selected);
            if (selected && owner.IsDropDownOpen && SelectedItem is { } item) owner.ActivatePopupItem(item);
        }
    }
    private static bool IsLevelItemEnabled(object? item) => item is not DrawingTreeViewItem { IsInputEnabled: false };
    private void LevelSelected(int index, DrawingListBox list)
    {
        if (_refreshingLevels || list.SelectedItem is not { } item || !IsLevelItemEnabled(item)) return;
        _advanceOnLoad = null;
        if (index < _browsePath.Count) _browsePath.RemoveRange(index, _browsePath.Count - index);
        _browsePath.Add(item); PendingItem = item;
        // A result is already in the only search level. Rebuilding that source
        // here would retire the result node before its click is committed.
        if (SearchText.Length != 0) return;
        RefreshItems();
        if (HasUnloadedChildren?.Invoke(item) == true) _ = ExpandAsync(item);
    }
    private void TrimLevels(int count)
    {
        while (_levels.Count > count)
        { var index = _levels.Count - 1; _levelKeys[index].Dispose(); _levelKeys.RemoveAt(index); var list = _levels[index]; _levels.RemoveAt(index); list.Dispose(); }
    }
    protected override string FormatSelectionLabel() => SelectedPath.Count == 0 ? base.FormatSelectionLabel() : string.Join(" / ", SelectedPath.Select(Label));
    protected override void OnSourceReset()
    {
        _savedPosition = _openingPosition = null;
        _activeLevel = 0;
        _advanceOnLoad = null;
        _browsePath.Clear();
        PendingItem = null;
    }
    private void NavigateToLevel(int index, bool returning = false)
    {
        if (index < 0 || index >= _levels.Count) return;
        _advanceOnLoad = null;
        if (_compactWidth is null)
        {
            FocusLevel(index);
            return;
        }
        using var update = DrawingUpdates.Begin(this);
        _activeLevel = index;
        PresentLevels();
        PendingItem = _levels[index].SelectedItem;
        FocusLevel(index, preferSelection: returning);
    }

    private bool TryAdvance(int index, object? item)
    {
        if (index + 1 < _levels.Count)
        {
            NavigateToLevel(index + 1);
            return true;
        }
        if (_compactWidth is null || SearchText.Length != 0 || item is null || !HasChildren(item) ||
            HasUnloadedChildren?.Invoke(item) != true) return false;
        _advanceOnLoad = (index, item);
        _ = ExpandAsync(item);
        return true;
    }

    private void AdvanceAfterLoad(object? sender, EventArgs args)
    {
        if (_advanceOnLoad is not { } request || request.Level + 1 >= _levels.Count) return;
        _advanceOnLoad = null;
        if (_compactWidth is not null && IsDropDownOpen && request.Level == _activeLevel &&
            ReferenceEquals(_levels[request.Level].SelectedItem, request.Branch) &&
            DrawingInputOwnership.BelongsTo((VisualRoot as DrawingScene)?.ViewportFocus, _levels[request.Level]))
            NavigateToLevel(request.Level + 1);
    }

    private protected override void ActivatePopupItem(object item)
    {
        if (_compactWidth is not null && IsLeafSelectionOnly && TryAdvance(_activeLevel, item)) return;
        base.ActivatePopupItem(item);
    }

    private void FocusLevel(int index, bool preferSelection = false)
    {
        if (index < 0 || index >= _levels.Count) return;
        var list = _levels[index];
        if (!list.Focus() || list.IsDisposed || (preferSelection && list.RevealSelection()) ||
            list.FocusVisibleCursor() || list.RevealSelection()) return;
        for (var item = 0; item < list.SemanticItemCount; item++)
            if (list.IsItemEnabled(item)) { list.SelectedIndex = item; list.ScrollIntoView(item); break; }
    }
    protected override void FocusPresenter() => FocusLevel(_compactWidth is null ? 0 : _activeLevel);
    protected override void OnPopupOpening()
    {
        _openingPosition = _savedPosition is { } position && position.Search == SearchText &&
            ReferenceEquals(position.Selection, SelectedItem) ? position : null;
        if (_openingPosition is { } opening)
        {
            _browsePath.Clear();
            _browsePath.AddRange(opening.Path);
        }
        else ResetBrowsePathToSelection();
        _activeLevel = _openingPosition?.ActiveLevel ?? Math.Max(0, _browsePath.Count - 1);
    }

    private void ResetBrowsePathToSelection()
    {
        _browsePath.Clear();
        if (SearchText.Length == 0) _browsePath.AddRange(SelectedPath);
        else if (SelectedItem is { } item) _browsePath.Add(item);
    }
    internal override void OnPopupClosing(bool cancelledByEscape)
    {
        _advanceOnLoad = null;
        _savedPosition = cancelledByEscape
            ? null
            : new(SelectedItem, SearchText, _browsePath.ToArray(), _levels.Select(level => level.Offset).ToArray(), _activeLevel);
    }

    internal override void OnPopupMounted()
    {
        var saved = _openingPosition;
        _openingPosition = null;
        var sameBranch = saved is not null;
        for (var index = 0; index < _levels.Count; index++)
        {
            if (index > 0 && sameBranch)
                sameBranch = index <= _browsePath.Count && index <= saved!.Path.Length &&
                    ReferenceEquals(_browsePath[index - 1], saved.Path[index - 1]);
            if (sameBranch && index < saved!.Offsets.Length) _levels[index].RestoreOffset(saved.Offsets[index]);
            else
            {
                _levels[index].RestoreOffset(0);
                _levels[index].RevealSelection();
            }
        }
        PendingItem = _compactWidth is not null && _levels.Count > 0
            ? _levels[_activeLevel].SelectedItem
            : _levels.LastOrDefault(level => level.SelectedItem is not null)?.SelectedItem;
    }
    protected override void SynchronizePopupSelection()
    {
        _openingPosition = null;
        ResetBrowsePathToSelection();
        // Stay on the focused level when it remains part of the replacement path.
        if ((_levels.Count == 0 || !_levels[_activeLevel].IsFocused) && _back?.IsFocused != true)
            _activeLevel = Math.Max(0, _browsePath.Count - 1);
        PendingItem = SelectedItem;
        RefreshItems();
        foreach (var level in _levels) level.RevealSelection();
    }
    protected override void RefreshPopupAccessibility()
    {
        base.RefreshPopupAccessibility();
        for (var index = 0; index < _levels.Count; index++)
            _levels[index].AutomationName = index == 0 ? AutomationName ?? PlaceholderText : index - 1 < _browsePath.Count ? Label(_browsePath[index - 1]) : null;
    }
    protected override bool IsPopupNavigationSource(IDrawingElement? source) => _levels.Any(level => DrawingInputOwnership.BelongsTo(source, level));
    protected override void OnDispose()
    {
        LoadCompleted -= AdvanceAfterLoad;
        if (_presenter is not null) _presenter.SizeChanged -= PresenterSizeChanged;
        if (_columnViewport is not null) _columnViewport.SizeChanged -= ColumnViewportSizeChanged;
        foreach (var lease in _levelKeys) lease.Dispose();
        _levelKeys.Clear();
        foreach (var level in _levels.ToArray()) level.Dispose();
        _levels.Clear();
        _back?.Dispose();
        _columnViewport?.Dispose();
        _columns?.Dispose();
        _browsePath.Clear();
        base.OnDispose();
    }
}
