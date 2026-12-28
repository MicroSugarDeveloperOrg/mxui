using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum SelectPopupPlacement { BottomStart, BottomEnd, TopStart, TopEnd }

public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, bool> IsSearchEnabledProperty = BindableProperty<DrawingComboBox, bool>.Create(nameof(IsSearchEnabled), false,
        propertyChanging: static (c, _, value) => c.ValidateTemplateMode(nameof(IsEditable), value || c.IsEditable),
        propertyChanged: static (c, _, _) => { c.ReCoerceValue(IsEditableProperty); c.UpdateTextFromSelection(); c.ResetSearchInput(); c.RefreshSuggestions(false); });
    public static readonly BindableProperty<DrawingComboBox, string> SearchTextProperty = BindableProperty<DrawingComboBox, string>.Create(nameof(SearchText), "",
        validateValue: static (_, v) => v is not null, defaultBindingMode: BindingMode.TwoWay,
        propertyChanged: static (c, _, _) => c.SearchTextChanged());
    public static readonly BindableProperty<DrawingComboBox, Func<object?, string, bool>?> OptionFilterProperty = BindableProperty<DrawingComboBox, Func<object?, string, bool>?>.Create(nameof(OptionFilter), null,
        propertyChanged: static (c, _, _) => c.RefreshSuggestions(false));
    public static readonly BindableProperty<DrawingComboBox, object?> EmptyContentProperty = BindableProperty<DrawingComboBox, object?>.Create(nameof(EmptyContent), "暂无数据",
        propertyChanged: static (c, _, _) => c.SynchronizePopup());
    public static readonly BindableProperty<DrawingComboBox, SelectPopupPlacement> DropDownPlacementProperty = BindableProperty<DrawingComboBox, SelectPopupPlacement>.Create(nameof(DropDownPlacement), SelectPopupPlacement.BottomStart,
        validateValue: static (_, v) => v >= SelectPopupPlacement.BottomStart && v <= SelectPopupPlacement.TopEnd, propertyChanged: static (c, _, _) => c._popup?.InvalidateArrange());
    public static readonly BindableProperty<DrawingComboBox, double> DropDownGapProperty = BindableProperty<DrawingComboBox, double>.Create(nameof(DropDownGap), 0d,
        validateValue: static (_, v) => DrawingRangeBase.Finite(v) && v >= 0, propertyChanged: static (c, _, _) => c._popup?.InvalidateArrange());
    public bool IsSearchEnabled { get => GetValue(IsSearchEnabledProperty); set => SetValue(IsSearchEnabledProperty, value); }
    public string SearchText { get => GetValue(SearchTextProperty); set => SetValue(SearchTextProperty, value); }
    public Func<object?, string, bool>? OptionFilter { get => GetValue(OptionFilterProperty); set => SetValue(OptionFilterProperty, value); }
    public object? EmptyContent { get => GetValue(EmptyContentProperty); set => SetValue(EmptyContentProperty, value); }
    public SelectPopupPlacement DropDownPlacement { get => GetValue(DropDownPlacementProperty); set => SetValue(DropDownPlacementProperty, value); }
    public double DropDownGap { get => GetValue(DropDownGapProperty); set => SetValue(DropDownGapProperty, value); }
    /// <summary>Borrowed functional popup/list, exposed for template libraries; disposed by this control.</summary>
    public DrawingPopup DropDownPopup => _popup;
    public DrawingListBox DropDownList => _list;
    public IDrawingTextEditorPart? EditorPart => _editor;
    protected override bool DrawOwnBackground => false;
    private Command? _clearCommand, _openCommand, _closeCommand;
    public ICommand ClearCommand => _clearCommand ??= new Command(() => Clear(), () => CanClear);
    public ICommand OpenCommand => _openCommand ??= new Command(() => { if (IsInputEnabled) IsDropDownOpen = true; }, () => IsInputEnabled && !IsDropDownOpen);
    public ICommand CloseCommand => _closeCommand ??= new Command(() => { if (!IsDisposed) IsDropDownOpen = false; }, () => IsDropDownOpen && !IsDisposed);
    public bool CanClear => IsInputEnabled && (SelectedIndex >= 0 || IsEditable && !IsSearchEnabled && Text.Length > 0 || SearchText.Length > 0) && _editor?.EditingState?.Composition is null;
    public bool Clear()
    {
        if (!CanClear) return false;
        using var update = DrawingUpdates.Begin(this);
        _changingText = true;
        try { SelectedIndex = -1; Text = ""; SearchText = ""; SelectedSuggestion = null; if (_editor is not null) _editor.Text = ""; }
        finally { _changingText = false; }
        RefreshSelectionBox(); RefreshSuggestions(false); RefreshSelectCommands(); return true;
    }
    // Clear button visibility follows the same refresh as ClearCommand availability.
    private void RefreshSelectCommands()
    { _clearCommand?.RaiseCanExecuteChanged(); _openCommand?.RaiseCanExecuteChanged(); _closeCommand?.RaiseCanExecuteChanged(); RefreshAffordances(); }
    private void SearchTextChanged()
    {
        if (_changingText || !_initialized || !IsSearchEnabled) return;
        _changingText = true;
        try { if (_editor is not null && IsDropDownOpen) _editor.Text = SearchText; }
        finally { _changingText = false; }
        RefreshSuggestions(_editor?.IsFocused == true); RefreshSelectCommands();
    }
    private void ResetSearchInput()
    {
        if (!IsSearchEnabled) return;
        _changingText = true;
        try { SearchText = ""; if (_editor is not null) _editor.Text = IsDropDownOpen ? "" : SelectedIndex >= 0 ? ItemText(SelectedItem) : ""; }
        finally { _changingText = false; }
    }
    private readonly HashSet<INotifyPropertyChanged> _itemChanges = new();
    private void ObserveOptions()
    {
        foreach (var item in _itemChanges) item.PropertyChanged -= OptionChanged;
        _itemChanges.Clear();
        foreach (var item in IndexedItems.OfType<INotifyPropertyChanged>()) if (_itemChanges.Add(item)) item.PropertyChanged += OptionChanged;
    }
    private void OptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsDisposed) return;
        using var update = DrawingUpdates.Begin(this);
        RefreshSelectionBox(); UpdateTextFromSelection();
        if (IsEditable) RefreshSuggestions(false); else { _list.SynchronizeContainers(); SynchronizePopup(); }
    }
    /// <summary>Identifies this selector's generated passive label for a current option, without realizing rows.</summary>
    public bool OwnsDefaultOptionLabel(IDrawingElement element, object? item)
        => element is OptionText label && ReferenceEquals(label.Owner, this) && ReferenceEquals(label.Item, item);
    private sealed class OptionText : DrawingTextBlock
    {
        public override Type StyleKey => typeof(DrawingTextBlock);
        private readonly DrawingComboBox _owner;
        private readonly object? _item;
        private readonly INotifyPropertyChanged? _changes;
        internal DrawingComboBox Owner => _owner;
        internal object? Item => _item;
        public OptionText(DrawingComboBox owner, object? item)
        { _owner = owner; _item = item; Text = owner.ItemText(item); _changes = item as INotifyPropertyChanged; if (_changes is not null) _changes.PropertyChanged += Changed; }
        private void Changed(object? sender, PropertyChangedEventArgs e) { if (!IsDisposed) Text = _owner.ItemText(_item); }
        internal void Refresh() { if (!IsDisposed) Text = _owner.ItemText(_item); }
        protected override void OnDispose() { if (_changes is not null) _changes.PropertyChanged -= Changed; base.OnDispose(); }
    }
    public override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (IsFocused && IsEditable && IsInputEnabled) _editor?.Focus();
    }
    private void RefreshOptionLabels()
    {
        if (_list is null) return;
        void Visit(IDrawingElement element)
        {
            if (element is OptionText label) label.Refresh();
            if (element is IDrawingContainer container) foreach (var child in DrawingElementCollection.SnapshotOf(container.Children)) Visit(child);
        }
        Visit(_list);
    }
    private sealed class SelectPopup(DrawingComboBox owner) : DrawingPopup, IDrawingAnchoredPopupPlacement, IDrawingNativePopupPlacement
    {
        public override bool TakesFocusOnOpen => !owner.IsEditable;
        public DrawingNativePopupPlacement GetNativePlacement(Size target, Size popup, bool rtl)
        {
            var top = owner.DropDownPlacement is SelectPopupPlacement.TopStart or SelectPopupPlacement.TopEnd;
            var end = owner.DropDownPlacement is SelectPopupPlacement.TopEnd or SelectPopupPlacement.BottomEnd;
            return new(top ? PopupPlacement.Top : PopupPlacement.Bottom,
                (end != rtl ? target.Width-popup.Width : 0)+(rtl ? -HorizontalOffset : HorizontalOffset),
                VerticalOffset+(top ? -owner.DropDownGap : owner.DropDownGap));
        }
        public override Type StyleKey => typeof(DrawingPopup);
        public Rect PlaceAtAnchor(Rect anchor, Size viewport, Size desired, bool rtl)
        {
            var top = owner.DropDownPlacement is SelectPopupPlacement.TopStart or SelectPopupPlacement.TopEnd;
            var end = owner.DropDownPlacement is SelectPopupPlacement.TopEnd or SelectPopupPlacement.BottomEnd;
            var below = viewport.Height - anchor.Bottom; var above = anchor.Top;
            if ((top ? above : below) < desired.Height + owner.DropDownGap && (top ? below > above : above > below)) top = !top;
            var x = end != rtl ? anchor.Right - desired.Width : anchor.Left;
            var y = top ? anchor.Top - desired.Height - owner.DropDownGap : anchor.Bottom + owner.DropDownGap;
            return new Rect(Math.Max(0, Math.Min(x + (rtl ? -HorizontalOffset : HorizontalOffset), viewport.Width - desired.Width)),
                Math.Max(0, Math.Min(y + VerticalOffset, viewport.Height - desired.Height)), desired.Width, desired.Height);
        }
    }
}
