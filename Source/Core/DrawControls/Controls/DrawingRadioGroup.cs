using System.Collections;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-independent radio selection, keyboard navigation and two-way value binding.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingListBoxPresenter), DrawingTemplatePartRequirement.Required)]
[DrawingTemplatePart("PART_ScrollViewer", typeof(DrawingScrollViewer), DrawingTemplatePartRequirement.Optional)]
public class DrawingRadioGroup : DrawingListBox, IDrawingRadioGroup
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRadioGroup);
    static DrawingRadioGroup()
    {
        SelectionModeProperty.OverrideMetadata<DrawingRadioGroup, SelectionMode>(SelectionMode.Single,
            coerceValue: static (_, _) => SelectionMode.Single);
        ClipToBoundsProperty.OverrideMetadata<DrawingRadioGroup, bool>(false);
    }
    public static readonly BindableProperty<DrawingRadioGroup, object?> SelectedValueProperty =
        BindableProperty<DrawingRadioGroup, object?>.Create(nameof(SelectedValue), null,
            propertyChanged: static (group, _, value) => group.SelectValue(value), defaultBindingMode: BindingMode.TwoWay);
    public static readonly BindableProperty<DrawingRadioGroup, Func<object?, object?>?> ItemValueSelectorProperty =
        BindableProperty<DrawingRadioGroup, Func<object?, object?>?>.Create(nameof(ItemValueSelector), null,
            propertyChanged: static (group, _, _) => { group.ResolveValue(); group.PublishValue(); });
    public static readonly BindableProperty<DrawingRadioGroup, Orientation> OrientationProperty =
        BindableProperty<DrawingRadioGroup, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRadioGroup, bool> IsBlockProperty =
        BindableProperty<DrawingRadioGroup, bool>.Create(nameof(IsBlock), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRadioGroup, DrawingRadioOptionType> OptionTypeProperty =
        BindableProperty<DrawingRadioGroup, DrawingRadioOptionType>.Create(nameof(OptionType), DrawingRadioOptionType.Default,
            validateValue: static (_, value) => value is DrawingRadioOptionType.Default or DrawingRadioOptionType.Button, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRadioGroup, DrawingRadioButtonStyle> ButtonStyleProperty =
        BindableProperty<DrawingRadioGroup, DrawingRadioButtonStyle>.Create(nameof(ButtonStyle), DrawingRadioButtonStyle.Outline,
            validateValue: static (_, value) => value is DrawingRadioButtonStyle.Outline or DrawingRadioButtonStyle.Solid, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingRadioGroup, DrawingRadioSize> SizeProperty =
        BindableProperty<DrawingRadioGroup, DrawingRadioSize>.Create(nameof(Size), DrawingRadioSize.Medium,
            validateValue: static (_, value) => value is DrawingRadioSize.Small or DrawingRadioSize.Medium or DrawingRadioSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingRadioGroup, ICommand?> SelectionChangedCommandProperty =
        BindableProperty<DrawingRadioGroup, ICommand?>.Create(nameof(SelectionChangedCommand), null);
    public static readonly BindableProperty<DrawingRadioGroup, object?> SelectionChangedCommandParameterProperty =
        BindableProperty<DrawingRadioGroup, object?>.Create(nameof(SelectionChangedCommandParameter), null);
    public object? SelectedValue { get => GetValue(SelectedValueProperty); set => SetValue(SelectedValueProperty, value); }
    public Func<object?, object?>? ItemValueSelector { get => GetValue(ItemValueSelectorProperty); set => SetValue(ItemValueSelectorProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public bool IsBlock { get => GetValue(IsBlockProperty); set => SetValue(IsBlockProperty, value); }
    public DrawingRadioOptionType OptionType { get => GetValue(OptionTypeProperty); set => SetValue(OptionTypeProperty, value); }
    public DrawingRadioButtonStyle ButtonStyle { get => GetValue(ButtonStyleProperty); set => SetValue(ButtonStyleProperty, value); }
    public DrawingRadioSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    /// <summary>Runs once when a committed selection changes. The default parameter is SelectedValue.</summary>
    public ICommand? SelectionChangedCommand { get => GetValue(SelectionChangedCommandProperty); set => SetValue(SelectionChangedCommandProperty, value); }
    public object? SelectionChangedCommandParameter { get => GetValue(SelectionChangedCommandParameterProperty); set => SetValue(SelectionChangedCommandParameterProperty, value); }
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _models = new(ReferenceComparer<INotifyPropertyChanged>.Instance);
    private bool _publishingValue, _resolving, _pendingValue, _pendingCommand;
    private object? _requestedValue, _lastSelectedItem;
    private int _lastSelectedIndex = -1;
    private IDrawingListBoxPresenter? _radioPresenter;

    public DrawingRadioGroup() { SemanticItemNameSelector = static item => item?.ToString(); }
    private object? ValueOf(object? item) => ItemValueSelector is { } selector ? selector(item) : item is DrawingRadioOption option ? option.Value : item;
    private void SelectValue(object? value)
    {
        if (_publishingValue) return;
        _requestedValue = value; _pendingValue = true; ResolveValue();
    }
    private void ResolveValue()
    {
        if (!_pendingValue || IsDisposed) return;
        var items = (IList)IndexedItems; var index = -1;
        for (var i = 0; i < items.Count; i++) if (Equals(ValueOf(items[i]), _requestedValue)) { index = i; break; }
        _resolving = true;
        try
        {
            // Keep an unmatched request so data loaded later can satisfy a value bound before ItemsSource.
            if (index >= 0 || _requestedValue is null) { _pendingValue = false; _requestedValue = null; }
            SelectedIndex = index;
        }
        finally { _resolving = false; }
        PublishValue(); ExecutePendingCommand();
    }
    private void PublishValue()
    {
        if (_pendingValue || IsDisposed) return;
        _publishingValue = true;
        try { SetValue(SelectedValueProperty, SelectedIndex < 0 ? null : ValueOf(SelectedItem)); }
        finally { _publishingValue = false; }
    }
    protected override void OnSelectionCommitted()
    {
        base.OnSelectionCommitted();
        if (_pendingValue && !_resolving && SelectedIndex >= 0) { _pendingValue = false; _requestedValue = null; }
        PublishValue();
        var sameItem = ReferenceEquals(_lastSelectedItem, SelectedItem) || _lastSelectedItem is not null && _lastSelectedItem.GetType().IsValueType && Equals(_lastSelectedItem, SelectedItem);
        var changed = (_lastSelectedIndex < 0) != (SelectedIndex < 0) || !sameItem;
        _lastSelectedIndex = SelectedIndex; _lastSelectedItem = SelectedItem;
        if (changed && !_pendingValue) _pendingCommand = true;
        ExecutePendingCommand();
    }
    private void ExecutePendingCommand()
    {
        // Publish the complete selection outside the bindable setter guards, so commands may select again.
        if (!_pendingCommand || _publishingValue || _resolving || IsDisposed || IsPropertySetting(SelectedValueProperty) ||
            IsPropertySetting(SelectedIndexProperty) || IsPropertySetting(SelectedItemProperty)) return;
        _pendingCommand = false;
        if (SelectionChangedCommand is { } command)
        {
            var parameter = SelectionChangedCommandParameter ?? SelectedValue;
            if (command.CanExecute(parameter)) command.Execute(parameter);
        }
    }
    protected override void OnItemsChanged()
    {
        base.OnItemsChanged();
        if (_models is null || IsDisposed) return;
        var next = new HashSet<INotifyPropertyChanged>(IndexedItems.Cast<object?>().OfType<INotifyPropertyChanged>(), ReferenceComparer<INotifyPropertyChanged>.Instance);
        foreach (var old in _models.Keys.Where(item => !next.Contains(item)).ToArray()) { _models[old].Dispose(); _models.Remove(old); }
        foreach (var item in next) if (!_models.ContainsKey(item)) _models.Add(item,
            new DrawingWeakPropertySubscription<DrawingRadioGroup>(item, this, static (owner, _, _, _) => owner.ModelChanged()));
        ResolveValue(); PublishValue();
    }
    private void ModelChanged()
    {
        if (IsDisposed) return;
        ResolveValue(); PublishValue(); _radioPresenter?.RefreshItems();
    }
    public override bool IsItemEnabled(int index) => base.IsItemEnabled(index) && ((IList)IndexedItems)[index] is not DrawingRadioOption { IsEnabled: false };
    protected override void PointerSelect(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || !IsInputEnabled || args.Pointer.Button != MouseButton.Left && args.Pointer.Device == PointerDeviceType.Mouse) return;
        for (var element = args.OriginalSource as IDrawingElement; element is not null && !ReferenceEquals(element, this); element = element.VisualParent)
        {
            if (element is not IDrawingListBoxItem && (element is IDrawingPointerInputOwner || element.Focusable)) return;
            if (element is IDrawingListBoxItem item && item.ItemIndex >= 0 && item.IsInputEnabled)
            { if (RequestSelection(item.ItemIndex, args.Pointer.Modifiers, DrawingSelectionAction.Replace)) Focus(); args.Handled = true; return; }
        }
    }
    // Inherited list defaults include modified cursor keys. Radio groups historically
    // accept Shift, but not Ctrl/Cmd or Alt. An explicit remapping can opt into those.
    internal override bool AcceptsSelectionKey(Key key, KeyEventArgs? input) =>
        base.AcceptsSelectionKey(key, input) && (input is null || (input.Modifiers & ~ModifierKeys.Shift) == 0 ||
            InputBindings.Any(binding => !binding.IsDefault && binding.IsEnabled && binding.Matches(input)));

    protected override void HandleKey(KeyEventArgs e)
    {
        if (!IsInputEnabled || e.IsComposing) return;
        var count = ((IList)IndexedItems).Count; if (count == 0) return;
        var key = DrawingFlowLayout.LogicalKey(this, SelectionKeyBindings.ActionKey(e));
        // Native radio groups accept both arrow pairs; horizontal arrows follow the reading direction.
        var direction = key is Key.Left or Key.Up or Key.End ? -1 : key is Key.Right or Key.Down or Key.Home or Key.Space ? 1 : 0;
        if (direction == 0) return;
        var next = key == Key.Home ? 0 : key == Key.End ? count - 1 : key == Key.Space && SelectedIndex >= 0 ? SelectedIndex :
            SelectedIndex < 0 ? direction > 0 ? 0 : count - 1 : (SelectedIndex + direction + count) % count;
        for (var i = 0; i < count; i++, next = (next + direction + count) % count)
            if (IsItemEnabled(next)) { RequestSelection(next, e.Modifiers, DrawingSelectionAction.Replace); break; }
        e.Handled = true;
    }
    public override bool TryGetSemanticVirtualItem(int index, out DrawingSemanticVirtualItem item)
    {
        if (!base.TryGetSemanticVirtualItem(index, out item)) return false;
        item = new(item.Name, item.IsEnabled, item.IsSelected, DrawingSemanticRole.RadioButton); return true;
    }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _radioPresenter = e.NameScope.Find<IDrawingListBoxPresenter>("PART_ItemsPresenter"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _radioPresenter = null; base.OnTemplateRemoving(e); }
    protected override void OnBindablePropertySetCompleted(BindableProperty property)
    {
        base.OnBindablePropertySetCompleted(property);
        if (property == SelectedValueProperty && !_publishingValue && !_pendingValue) PublishValue();
        ExecutePendingCommand();
    }
    protected override void OnDispose()
    {
        foreach (var lease in _models.Values) lease.Dispose();
        _models.Clear(); _radioPresenter = null; _requestedValue = null; _lastSelectedItem = null; base.OnDispose();
    }
    private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new();
        public bool Equals(T? left, T? right) => ReferenceEquals(left, right);
        public int GetHashCode(T value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}
