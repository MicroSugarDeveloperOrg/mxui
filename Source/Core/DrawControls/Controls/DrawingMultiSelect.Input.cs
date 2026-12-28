using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingMultiSelect
{
    private void Pressed(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
        if (EditorPart is { } editor && DrawingInputOwnership.BelongsTo(args.OriginalSource, editor)) { IsDropDownOpen = true; return; }
        if (!DrawingInputOwnership.BelongsTo(args.OriginalSource, this)) return;
        FocusEditor(); IsDropDownOpen = true; args.Handled = true;
    }
    private void CandidateReleased(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || !args.Pointer.IsPrimaryPress || args.Pointer.IsOutsidePointerTarget) return;
        for (var node = args.OriginalSource; node is not null && !ReferenceEquals(node, _list); node = node.VisualParent)
        {
            if (node is DrawingListBoxItem { Item: DrawingMultiSelectOption option } row)
            {
                if (row.IsInputEnabled && option.IsSelectable) CommitCandidate(option, args.Pointer.Modifiers);
                args.Handled = true; return;
            }
            if (node.Focusable || node is IDrawingPointerInputOwner) return;
        }
    }
    private void CommitCandidate(DrawingMultiSelectOption option, ModifierKeys modifiers = ModifierKeys.None)
    {
        if (!option.IsSelectable || !IsInputEnabled) return;
        var candidates = _candidates;
        var request = new DrawingSelectionRequestedEventArgs(DrawingSelectionAction.Toggle, modifiers,
            option.Value, Array.IndexOf(candidates, option));
        SelectionRequested?.Invoke(this, request);
        if (request.Cancel || request.Handled || !ReferenceEquals(candidates, _candidates) ||
            IsDisposed || !IsInputEnabled || !option.IsSelectable) return;
        if (request.Action == DrawingSelectionAction.Replace) SetValues(new[] { option.Value });
        else if (request.Action == DrawingSelectionAction.Toggle) ToggleSelection(option.Value);
        else return;
        if (AutoClearSearchValue) SearchText = string.Empty;
        if (IsSearchEnabled) FocusEditor();
    }
    private void RoutedKeys(object? sender, DrawingRoutedKeyEventArgs args)
    {
        var key = args.Key;
        var fromList = DrawingInputOwnership.BelongsTo(args.OriginalSource, _list);
        if (fromList && ReferenceEquals(sender, this)) return; // The popup list has its own routed registration.
        if (args.Handled && !(fromList && key.Key is Key.Return or Key.Space)) return;
        if (!fromList && !(EditorPart is { } editor && DrawingInputOwnership.BelongsTo(args.OriginalSource, editor))) return;
        var input = key.Handled ? new KeyEventArgs(key.Key, key.Modifiers, key.IsRepeat) : key;
        if (!key.IsComposing && TryInvokeInputBinding(input, true, this)) args.Handled = key.Handled = true;
    }
    private bool ReservesEditorKey(KeyEventArgs key) => IsInputEnabled &&
        (key.Key is Key.Escape or Key.F4 || key.Key is Key.Down or Key.Up && (key.Modifiers == ModifierKeys.None || key.Modifiers == ModifierKeys.Alt) ||
            key.Key == Key.Return && (IsDropDownOpen || Mode == DrawingMultiSelectMode.Tags) || key.Key == Key.Back && SearchText.Length == 0 && HasSelection);
    private void HandleKey(KeyEventArgs key)
    {
        if (!IsInputEnabled || key.IsComposing || EditorPart?.EditingState?.Composition is not null) return;
        if (SelectionKeyBindings.ActionKey(key) == Key.Escape) { IsDropDownOpen = false; key.Handled = true; return; }
        if (SelectionKeyBindings.ActionKey(key) == Key.F4 || SelectionKeyBindings.ActionKey(key) == Key.Down && key.Modifiers == ModifierKeys.Alt)
        { if (!key.IsRepeat) IsDropDownOpen = !IsDropDownOpen; key.Handled = true; return; }
        if (key.Modifiers != ModifierKeys.None) return;
        if (SelectionKeyBindings.ActionKey(key) is Key.Down or Key.Up)
        {
            var wasOpen = IsDropDownOpen; IsDropDownOpen = true;
            var direction = SelectionKeyBindings.ActionKey(key) == Key.Down ? 1 : -1;
            var next = !wasOpen ? direction > 0 ? 0 : _candidates.Length - 1 : _list.SelectedIndex + direction;
            while (next >= 0 && next < _candidates.Length && !_candidates[next].IsSelectable) next += direction;
            if (next >= 0 && next < _candidates.Length) { _list.SelectedIndex = next; _list.ScrollIntoView(next); }
            key.Handled = true; return;
        }
        if (SelectionKeyBindings.ActionKey(key) == Key.Return || SelectionKeyBindings.ActionKey(key) == Key.Space && !IsSearchEnabled)
        {
            if (!key.IsRepeat)
            {
                if (IsDropDownOpen && _list.SelectedItem is DrawingMultiSelectOption option) CommitCandidate(option, key.Modifiers);
                else if (!CommitText()) IsDropDownOpen = true;
            }
            key.Handled = true; return;
        }
        if (SelectionKeyBindings.ActionKey(key) == Key.Back && SearchText.Length == 0 && HasSelection)
        {
            if (!key.IsRepeat)
                for (var i = _values.Count - 1; i >= 0; i--) if (CanRemove(_values[i])) { RemoveSelection(_values[i]); break; }
            key.Handled = true;
        }
    }
    public override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); if (IsFocused && IsSearchEnabled) FocusEditor(); }
    private void FocusEditor() { if (IsInputEnabled) { if (IsSearchEnabled && EditorPart is { } editor) editor.Focus(); else if (!IsFocused) Focus(); } }
    private void EditorChanged(object? sender, EventArgs args)
    {
        if (_changingEditor || !IsInputEnabled || !IsSearchEnabled || EditorPart is not { } editor) return;
        using var update = DrawingUpdates.Begin(this);
        SearchText = editor.Text; IsDropDownOpen = true;
    }
    private void SynchronizeEditor()
    {
        if (_changingEditor || EditorPart is not { } editor) return;
        _changingEditor = true;
        try
        {
            if (editor.Text == SearchText) return;
            var selection = new TextSelection(SearchText.Length, 0);
            // Tokenization can normalize the query from this editor's own
            // TextChanged notification. Queue through its existing replacement
            // contract so a nested bindable Text write is not discarded.
            if (editor is DrawingTextBox box) box.ReplaceText(SearchText, selection);
            else { editor.Text = SearchText; editor.Selection = selection; }
        }
        finally { _changingEditor = false; }
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs args)
    {
        base.OnApplyTemplate(args);
        if (args.NameScope.Find<IDrawingTextEditorPart>("PART_EditableTextBox") is { } editor)
        {
            var session = DrawingTextEditorSession.Attach(this, args, editor, ReservesEditorKey, EditorChanged);
            if (session.IsActive) { _editorSession = session; session.Initialize(SynchronizeEditor); }
        }
        if (args.NameScope.Find<IDrawingMultiSelectPresenter>("PART_SelectionPresenter") is { } presenter)
        {
            _presenter = presenter; var context = _context = new PresentationContext(this);
            _presentation = DrawingPresenterAttachment.Attach(this, presenter,
                () => { context.Dispose(); if (ReferenceEquals(_presenter, presenter)) { _presenter = null; _context = null; } }, () => presenter.Attach(context));
        }
    }
    private void DetachParts()
    {
        _editorSession?.Dispose(); _editorSession = null;
        var attachment = _presentation; _presentation = null; _presenter = null; _context = null; attachment?.Dispose();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs args) { DetachParts(); _popup.CloseImmediately(); base.OnTemplateRemoving(args); }
    private void SynchronizePopup()
    {
        if (_popup is null || _syncing || IsDisposed) return;
        _syncing = true;
        try
        {
            _list.ItemExtent = ItemExtent; _list.Height = Math.Min(MaxDropDownHeight, Math.Max(ItemExtent, _candidates.Length * ItemExtent));
            _list.IsVisible = _candidates.Length > 0; _empty.IsVisible = _candidates.Length == 0;
            _empty.Content = EmptyContent; _empty.MinHeight = ItemExtent; _popup.MaxPopupHeight = MaxDropDownHeight + _popup.Padding.Top + _popup.Padding.Bottom;
            if (IsDropDownOpen && IsInputEnabled) { if (!ReferenceEquals(_popup.Content, _body)) _popup.Content = _body; _popup.IsOpen = true; }
            else _popup.Close();
        }
        finally { _syncing = false; }
    }
    private sealed class MultiPopup(DrawingMultiSelect owner) : DrawingPopup, IDrawingAnchoredPopupPlacement
    {
        public override Type StyleKey => typeof(DrawingPopup);
        // The anchor editor is inside for light dismissal. Its existing focus
        // should survive closure without restoring the element focused on open.
        internal override bool OwnsFocus(IDrawingElement? focus) => DrawingInputOwnership.IsWithinIncludingPopups(focus, this);
        public override bool ContainsInputTarget(IDrawingElement? hit)
        {
            for (var node = hit; node is not null; node = node.VisualParent) if (ReferenceEquals(node, owner)) return true;
            return base.ContainsInputTarget(hit);
        }
        public Rect PlaceAtAnchor(Rect anchor, Size viewport, Size desired, bool rtl)
        {
            var top = owner.DropDownPlacement is SelectPopupPlacement.TopStart or SelectPopupPlacement.TopEnd;
            var end = owner.DropDownPlacement is SelectPopupPlacement.BottomEnd or SelectPopupPlacement.TopEnd;
            var below = viewport.Height - anchor.Bottom; var above = anchor.Top;
            if ((top ? above : below) < desired.Height + 4 && (top ? below > above : above > below)) top = !top;
            var x = end != rtl ? anchor.Right - desired.Width : anchor.Left;
            var y = top ? anchor.Top - desired.Height - 4 : anchor.Bottom + 4;
            return new Rect(Math.Max(0, Math.Min(x, viewport.Width - desired.Width)), Math.Max(0, Math.Min(y, viewport.Height - desired.Height)), desired.Width, desired.Height);
        }
    }
    private sealed class PresentationContext(DrawingMultiSelect owner) : IDrawingMultiSelectPresentationContext, IDisposable
    {
        private DrawingMultiSelect? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public IDrawingElement Scope => _owner ?? throw new ObjectDisposedException(nameof(PresentationContext));
        public IReadOnlyList<DrawingMultiSelectEntry> Selection => _owner?.Selection ?? Array.Empty<DrawingMultiSelectEntry>();
        public IDrawingDataTemplate? ItemTemplate => _owner?.SelectionItemTemplate;
        public int MaxTagCount => _owner?.MaxTagCount ?? 0;
        public bool IsResponsiveTagCount => _owner?.IsResponsiveTagCount == true;
        public int MaxTagTextLength => _owner?.MaxTagTextLength ?? 0;
        public bool CanRemove(object? value) => _owner?.CanRemove(value) == true;
        public bool Remove(object? value)
        {
            if (_owner is not { } owner || !owner.RemoveSelection(value)) return false;
            owner.FocusEditor(); return true;
        }
        public void Dispose() { _owner = null; }
    }
}
