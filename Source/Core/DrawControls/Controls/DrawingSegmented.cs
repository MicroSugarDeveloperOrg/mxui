using System.Collections;
using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingSegmentedPresenter), DrawingTemplatePartRequirement.Required)]
public class DrawingSegmented : DrawingListBox, IDrawingSegmented, IDrawingSemanticVirtualSelection
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingSegmented);
    public static readonly RoutedCommand SegmentMoveLeftCommand = new("SegmentMoveLeft", typeof(DrawingSegmented));
    public static readonly RoutedCommand SegmentMoveRightCommand = new("SegmentMoveRight", typeof(DrawingSegmented));
    public static readonly RoutedCommand SegmentMoveUpCommand = new("SegmentMoveUp", typeof(DrawingSegmented));
    public static readonly RoutedCommand SegmentMoveDownCommand = new("SegmentMoveDown", typeof(DrawingSegmented));
    public static readonly RoutedCommand SegmentMoveFirstCommand = new("SegmentMoveFirst", typeof(DrawingSegmented));
    public static readonly RoutedCommand SegmentMoveLastCommand = new("SegmentMoveLast", typeof(DrawingSegmented));
    public static readonly RoutedCommand ConfirmInputCommand = new("ConfirmInput", typeof(DrawingSegmented));

    static DrawingSegmented()
    {
        SelectionModeProperty.OverrideMetadata<DrawingSegmented, SelectionMode>(SelectionMode.AlwaysSelected,
            coerceValue: static (_, _) => SelectionMode.AlwaysSelected);
        ControlKeyMap.RegisterWithBindings<DrawingSegmented>(
            static (owner, input, target, action) => { if (ReferenceEquals(owner, target) && owner.IsFocused) owner.SelectSegment(input, action); },
            GestureModifiers.Shift,
            static () => new[]
            {
                new KeyBinding { Gesture = new KeyGesture(Key.Space), Command = ConfirmInputCommand, AllowRepeat = true },
                new KeyBinding { Gesture = new KeyGesture(Key.Space, GestureModifiers.Shift), Command = ConfirmInputCommand, AllowRepeat = true }
            },
            (Key.Left, SegmentMoveLeftCommand),
            (Key.Right, SegmentMoveRightCommand),
            (Key.Up, SegmentMoveUpCommand),
            (Key.Down, SegmentMoveDownCommand),
            (Key.Home, SegmentMoveFirstCommand),
            (Key.End, SegmentMoveLastCommand),
            (Key.Return, ConfirmInputCommand));
    }
    public static readonly BindableProperty<DrawingSegmented, object?> SelectedValueProperty =
        BindableProperty<DrawingSegmented, object?>.Create(nameof(SelectedValue), null,
            propertyChanged: static (control, _, value) => control.SelectValue(value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingSegmented, Orientation> OrientationProperty =
        BindableProperty<DrawingSegmented, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSegmented, bool> IsBlockProperty =
        BindableProperty<DrawingSegmented, bool>.Create(nameof(IsBlock), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSegmented, bool> IsRoundProperty =
        BindableProperty<DrawingSegmented, bool>.Create(nameof(IsRound), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSegmented, SegmentedSize> SizeProperty =
        BindableProperty<DrawingSegmented, SegmentedSize>.Create(nameof(Size), SegmentedSize.Medium,
            validateValue: static (_, value) => value is SegmentedSize.Small or SegmentedSize.Medium or SegmentedSize.Large,
            options: BindablePropertyOptions.AffectsMeasure);
    public object? SelectedValue { get => GetValue(SelectedValueProperty); set => SetValue(SelectedValueProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public bool IsBlock { get => GetValue(IsBlockProperty); set => SetValue(IsBlockProperty, value); }
    public bool IsRound { get => GetValue(IsRoundProperty); set => SetValue(IsRoundProperty, value); }
    public SegmentedSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    private readonly HashSet<DrawingSegmentedOption> _options = new();
    private bool _publishingValue, _pendingValue;
    private object? _requestedValue;
    private IDrawingSegmentedPresenter? _segmentedPresenter;
    public DrawingSegmented() { SemanticItemNameSelector = static item => item?.ToString(); }
    private static object? ValueOf(object? item) => item is DrawingSegmentedOption option ? option.Value : item;
    private void SelectValue(object? value)
    {
        if (_publishingValue) return;
        _requestedValue = value; _pendingValue = true; ResolveValue();
    }
    private void ResolveValue()
    {
        if (!_pendingValue) return;
        var items = (IList)IndexedItems;
        for (var i = 0; i < items.Count; i++)
            if (Equals(ValueOf(items[i]), _requestedValue)) { _pendingValue = false; _requestedValue = null; SelectedIndex = i; PublishValue(); return; }
        if (items.Count > 0) { _pendingValue = false; _requestedValue = null; PublishValue(); }
    }
    private void PublishValue()
    {
        if (_pendingValue) return;
        _publishingValue = true;
        try { SetValue(SelectedValueProperty, ValueOf(SelectedItem)); }
        finally { _publishingValue = false; }
    }
    protected override void OnSelectionCommitted() { base.OnSelectionCommitted(); PublishValue(); }
    protected override void OnItemsChanged()
    {
        base.OnItemsChanged();
        if (_options is null || IsDisposed) return;
        var next = new HashSet<DrawingSegmentedOption>(IndexedItems.Cast<object?>().OfType<DrawingSegmentedOption>());
        foreach (var old in _options.Where(option => !next.Contains(option)).ToArray()) { old.PropertyChanged -= OptionChanged; _options.Remove(old); }
        foreach (var option in next) if (_options.Add(option)) option.PropertyChanged += OptionChanged;
        ResolveValue(); PublishValue();
    }
    private void OptionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (IsDisposed) return;
        if (ReferenceEquals(sender, SelectedItem) && e.PropertyName == nameof(DrawingSegmentedOption.Value)) PublishValue();
        _segmentedPresenter?.RefreshItems();
    }
    public override bool IsItemEnabled(int index) => base.IsItemEnabled(index) &&
        ((IList)IndexedItems)[index] is not DrawingSegmentedOption { IsEnabled: false };
    public override int SemanticFocusedIndex => SelectedIndex;
    protected override int ResolveFallbackSelectionIndex(int preferredIndex)
    {
        var count = ((IList)IndexedItems).Count;
        for (var offset = 0; offset < count; offset++)
        {
            var index = (preferredIndex + offset) % count;
            if (IsItemEnabled(index)) return index;
        }
        return preferredIndex;
    }
    // A segment is not a general list. Inherited list navigation must not redispatch
    // an unhandled cross-axis key (or revive a removed segment binding).
    internal override bool AcceptsSelectionKey(Key key, KeyEventArgs? input) => false;
    private void SelectSegment(KeyEventArgs e, Key action)
    {
        if (!IsInputEnabled) return;
        var key = DrawingFlowLayout.LogicalKey(this, action);
        var count = ((IList)IndexedItems).Count;
        if (count == 0) return;
        var direction = key == Key.Home || key == Key.End ? key == Key.Home ? 1 : -1 :
            Orientation == Orientation.Horizontal ? key == Key.Right ? 1 : key == Key.Left ? -1 : 0 : key == Key.Down ? 1 : key == Key.Up ? -1 : 0;
        if (direction == 0) { if (key is Key.Space or Key.Enter) e.Handled = true; return; }
        var next = key == Key.Home ? 0 : key == Key.End ? count - 1 : SelectedIndex < 0 ? direction > 0 ? 0 : count - 1 : (SelectedIndex + direction + count) % count;
        for (var i = 0; i < count; i++, next = (next + direction + count) % count)
            if (IsItemEnabled(next)) { RequestSelection(next, e.Modifiers, DrawingSelectionAction.Replace); break; }
        e.Handled = true;
    }
    public override bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        if (!base.TryGetSemanticVirtualItem(index, out item)) return false;
        item = item with { Role = DrawingSemanticRole.RadioButton };
        return true;
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _segmentedPresenter = e.NameScope.Find<IDrawingSegmentedPresenter>("PART_ItemsPresenter"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _segmentedPresenter = null; base.OnTemplateRemoving(e); }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    { base.OnBindablePropertySetCompleted(property); if (property == SelectedValueProperty && !_publishingValue && !_pendingValue) PublishValue(); }
    protected override void OnDispose()
    {
        foreach (var option in _options) option.PropertyChanged -= OptionChanged;
        _options.Clear(); _requestedValue = null; _segmentedPresenter = null; base.OnDispose();
    }
}

[DrawingPseudoClasses("pointerover")]
public class DrawingSegmentedItem : DrawingListBoxItem, IDrawingPointerInputOwner, IDrawingSemanticRadioElement
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingSegmentedItem);
    public bool OwnsPointerInput => true;
    private bool _hovered;
    public override void OnPointerEntered(PointerEventArgs? e = null) { base.OnPointerEntered(e); _hovered = true; NotifyStyleChanged(); }
    public override void OnPointerExited(PointerEventArgs? e = null) { base.OnPointerExited(e); _hovered = false; NotifyStyleChanged(); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; if (_hovered && IsInputEnabled) yield return "pointerover"; }
    public static readonly BindableProperty<DrawingSegmentedItem, SegmentedSize> SizeProperty = BindableProperty<DrawingSegmentedItem, SegmentedSize>.Create(nameof(Size), SegmentedSize.Medium, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSegmentedItem, bool> IsRoundProperty = BindableProperty<DrawingSegmentedItem, bool>.Create(nameof(IsRound), false, options: BindablePropertyOptions.AffectsRender);
    public SegmentedSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public bool IsRound { get => GetValue(IsRoundProperty); set => SetValue(IsRoundProperty, value); }
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.RadioButton;
    public bool? SemanticIsChecked => SemanticIsSelected;
    public IDrawingElement SemanticGroupScope => SemanticSelectionOwner as IDrawingElement ?? this;
    public string? SemanticGroupName => null;
    public override string? SemanticName => AutomationName ?? Item?.ToString();
}
