using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless task progression and optional command-driven navigation over borrowed data.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingStepsPresenter), DrawingTemplatePartRequirement.Required)]
public class DrawingSteps : DrawingTemplatedControl, IDrawingSteps, IDrawingSemanticSelectionElement
{
    public static readonly BindableProperty<DrawingSteps, IEnumerable?> ItemsSourceProperty =
        BindableProperty<DrawingSteps, IEnumerable?>.Create(nameof(ItemsSource), null,
             propertyChanged: static (control, _, _) => control.ChangeSource(), options: BindablePropertyOptions.AffectsMeasure);
    public IEnumerable? ItemsSource { get => GetValue(ItemsSourceProperty); set => SetValue(ItemsSourceProperty, value); }
    public static readonly BindableProperty<DrawingSteps, IDrawingDataTemplate?> ItemTemplateProperty =
        BindableProperty<DrawingSteps, IDrawingDataTemplate?>.Create(nameof(ItemTemplate), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? ItemTemplate { get => GetValue(ItemTemplateProperty); set => SetValue(ItemTemplateProperty, value); }
    public static readonly BindableProperty<DrawingSteps, IDrawingDataTemplate?> IconTemplateProperty =
        BindableProperty<DrawingSteps, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    public static readonly BindableProperty<DrawingSteps, Func<object?, DrawingStepInfo>?> ItemSelectorProperty =
        BindableProperty<DrawingSteps, Func<object?, DrawingStepInfo>?>.Create(nameof(ItemSelector), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public Func<object?, DrawingStepInfo>? ItemSelector { get => GetValue(ItemSelectorProperty); set => SetValue(ItemSelectorProperty, value); }
    public static readonly BindableProperty<DrawingSteps, int> CurrentIndexProperty =
        BindableProperty<DrawingSteps, int>.Create(nameof(CurrentIndex), 0,
            validateValue: static (_, value) => value >= -1, defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (control, _, _) => control.IndexChanged(), options: BindablePropertyOptions.AffectsRender);
    public int CurrentIndex { get => GetValue(CurrentIndexProperty); set => SetValue(CurrentIndexProperty, value); }
    public static readonly BindableProperty<DrawingSteps, object?> CurrentItemProperty =
        BindableProperty<DrawingSteps, object?>.Create(nameof(CurrentItem), null,
            defaultBindingMode: BindingMode.TwoWay, propertyChanged: static (control, _, value) => control.ItemChanged(value), options: BindablePropertyOptions.AffectsRender);
    public object? CurrentItem { get => GetValue(CurrentItemProperty); set => SetValue(CurrentItemProperty, value); }
    public static readonly BindableProperty<DrawingSteps, StepStatus> StatusProperty =
        BindableProperty<DrawingSteps, StepStatus>.Create(nameof(Status), StepStatus.Process,
            validateValue: static (_, value) => value >= StepStatus.Wait && value <= StepStatus.Error, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public StepStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public static readonly BindableProperty<DrawingSteps, double?> PercentProperty =
        BindableProperty<DrawingSteps, double?>.Create(nameof(Percent), null,
            validateValue: static (_, value) => value is null || value >= 0 && value <= 100, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public double? Percent { get => GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public static readonly BindableProperty<DrawingSteps, Orientation> OrientationProperty =
        BindableProperty<DrawingSteps, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<DrawingSteps, StepsSize> SizeProperty =
        BindableProperty<DrawingSteps, StepsSize>.Create(nameof(Size), StepsSize.Medium,
            validateValue: static (_, value) => value is StepsSize.Medium or StepsSize.Small, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public StepsSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly BindableProperty<DrawingSteps, StepsType> TypeProperty =
        BindableProperty<DrawingSteps, StepsType>.Create(nameof(Type), StepsType.Default,
            validateValue: static (_, value) => value >= StepsType.Default && value <= StepsType.Navigation, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public StepsType Type { get => GetValue(TypeProperty); set => SetValue(TypeProperty, value); }
    public static readonly BindableProperty<DrawingSteps, StepsVariant> VariantProperty =
        BindableProperty<DrawingSteps, StepsVariant>.Create(nameof(Variant), StepsVariant.Filled,
            validateValue: static (_, value) => value is StepsVariant.Filled or StepsVariant.Outlined, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public StepsVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public static readonly BindableProperty<DrawingSteps, StepsTitlePlacement> TitlePlacementProperty =
        BindableProperty<DrawingSteps, StepsTitlePlacement>.Create(nameof(TitlePlacement), StepsTitlePlacement.Horizontal,
            validateValue: static (_, value) => value is StepsTitlePlacement.Horizontal or StepsTitlePlacement.Vertical, propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public StepsTitlePlacement TitlePlacement { get => GetValue(TitlePlacementProperty); set => SetValue(TitlePlacementProperty, value); }
    public static readonly BindableProperty<DrawingSteps, bool> IsResponsiveProperty =
        BindableProperty<DrawingSteps, bool>.Create(nameof(IsResponsive), true,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsMeasure);
    public bool IsResponsive { get => GetValue(IsResponsiveProperty); set => SetValue(IsResponsiveProperty, value); }
    public static readonly BindableProperty<DrawingSteps, bool> IsNavigationEnabledProperty =
        BindableProperty<DrawingSteps, bool>.Create(nameof(IsNavigationEnabled), false,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public bool IsNavigationEnabled { get => GetValue(IsNavigationEnabledProperty); set => SetValue(IsNavigationEnabledProperty, value); }
    public static readonly BindableProperty<DrawingSteps, ICommand?> NavigateCommandProperty =
        BindableProperty<DrawingSteps, ICommand?>.Create(nameof(NavigateCommand), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public ICommand? NavigateCommand { get => GetValue(NavigateCommandProperty); set => SetValue(NavigateCommandProperty, value); }
    public static readonly BindableProperty<DrawingSteps, object?> NavigateCommandParameterProperty =
        BindableProperty<DrawingSteps, object?>.Create(nameof(NavigateCommandParameter), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public object? NavigateCommandParameter { get => GetValue(NavigateCommandParameterProperty); set => SetValue(NavigateCommandParameterProperty, value); }
    public static readonly BindableProperty<DrawingSteps, string?> AutomationNameProperty =
        BindableProperty<DrawingSteps, string?>.Create(nameof(AutomationName), null,
             propertyChanged: static (control, _, _) => control.RefreshState(), options: BindablePropertyOptions.AffectsRender);
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    private object?[] _items = Array.Empty<object?>();
    private DrawingStepState[] _states = Array.Empty<DrawingStepState>();
    private INotifyCollectionChanged? _source;
    private IDisposable? _sourceSubscription;
    private readonly HashSet<INotifyPropertyChanged> _itemChanges = new(ReferenceComparer<INotifyPropertyChanged>.Instance);
    private readonly Dictionary<INotifyPropertyChanged, IDisposable> _modelSubscriptions = new(ReferenceComparer<INotifyPropertyChanged>.Instance);
    private readonly Dictionary<ICommand, IDisposable> _commandSubscriptions = new(ReferenceComparer<ICommand>.Instance);
    private readonly HashSet<ICommand> _commands = new(ReferenceComparer<ICommand>.Instance);
    private readonly IDisposable _pointer;
    private IDrawingStepsPresenter? _presenter;
    private DrawingPresenterAttachment? _attachment;
    private bool _publishing, _pendingItem, _refreshing, _pendingRefresh;
    private object? _requestedItem;
    private int _sourceVersion;
    public event EventHandler? CurrentChanged;
    public DrawingSteps()
    {
        Focusable = true;
        _pointer = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.PointerPressed, PointerNavigate);
    }
    private void ChangeSource()
    {
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        _source = ItemsSource as INotifyCollectionChanged;
        if (_source is not null) _sourceSubscription = new DrawingWeakCollectionSubscription<DrawingSteps>(_source, this, static (owner, sender, args) => owner.SourceChanged(sender, args));
        RefreshItems();
    }
    public void RefreshItems()
    {
        if (IsDisposed) return;
        _sourceVersion++; _items = ItemsSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        ObserveItems(); ResolveItem(); RefreshState();
    }
    private void ObserveItems()
    {
        var next = new HashSet<INotifyPropertyChanged>(_items.OfType<INotifyPropertyChanged>(), ReferenceComparer<INotifyPropertyChanged>.Instance);
        foreach (var old in _itemChanges.Where(item => !next.Contains(item)).ToArray()) { _modelSubscriptions[old].Dispose(); _modelSubscriptions.Remove(old); _itemChanges.Remove(old); }
        foreach (var item in next) if (_itemChanges.Add(item)) _modelSubscriptions.Add(item, new DrawingWeakPropertySubscription<DrawingSteps>(item, this, static (owner, sender, args, _) => owner.ItemPropertyChanged(sender, args)));
    }
    private void SourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (IsDisposed || !ReferenceEquals(sender, _source)) return;
        var index = CurrentIndex; var oldCount = _items.Length; var current = index >= 0 && index < oldCount ? _items[index] : null;
        var oldSize = e.OldItems?.Count ?? 0; var newSize = e.NewItems?.Count ?? 0;
        if (index >= 0 && index < oldCount)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0:
                    if (index >= e.NewStartingIndex) index += newSize; break;
                case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0:
                    if (index >= e.OldStartingIndex + oldSize) index -= oldSize;
                    else if (index >= e.OldStartingIndex) index = e.OldStartingIndex; break;
                case NotifyCollectionChangedAction.Move when e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0:
                    if (index >= e.OldStartingIndex && index < e.OldStartingIndex + oldSize) index += e.NewStartingIndex - e.OldStartingIndex;
                    else if (e.NewStartingIndex < e.OldStartingIndex && index >= e.NewStartingIndex && index < e.OldStartingIndex) index += oldSize;
                    else if (e.NewStartingIndex > e.OldStartingIndex && index >= e.OldStartingIndex + oldSize && index < e.NewStartingIndex + oldSize) index -= oldSize;
                    break;
            }
        }
        // Read the new source before publishing an index, so bindings never observe an old item at the new index.
        _sourceVersion++; _items = ItemsSource?.Cast<object?>().ToArray() ?? Array.Empty<object?>();
        if (e.Action == NotifyCollectionChangedAction.Reset && current is not null)
        { var found = FindItem(current); if (found >= 0) index = found; }
        if (e.Action == NotifyCollectionChangedAction.Remove && index >= _items.Length && index < oldCount) index = Math.Max(0, _items.Length - 1);
        if (!_pendingItem && index != CurrentIndex) CurrentIndex = index;
        ObserveItems(); ResolveItem(); RefreshState();
    }
    private int FindItem(object? item)
    {
        for (var i = 0; i < _items.Length; i++) if (ReferenceEquals(item, _items[i])) return i;
        for (var i = 0; i < _items.Length; i++) if (Equals(item, _items[i])) return i;
        return -1;
    }
    private void ItemPropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshState();
    private void CommandChanged(object? sender, EventArgs e) => RefreshState();
    private void IndexChanged()
    {
        if (!_publishing) { _pendingItem = false; _requestedItem = null; }
        RefreshState(); CurrentChanged?.Invoke(this, EventArgs.Empty);
    }
    private void ItemChanged(object? item)
    { if (_publishing) return; _pendingItem = true; _requestedItem = item; ResolveItem(); }
    private void ResolveItem()
    {
        if (!_pendingItem || _items.Length == 0) return;
        var index = _requestedItem is null ? -1 : FindItem(_requestedItem);
        if (index < 0 && _requestedItem is not null) return;
        _pendingItem = false; _requestedItem = null; CurrentIndex = index; RefreshState();
    }
    private DrawingStepInfo Describe(object? item) => ItemSelector?.Invoke(item) ??
        (item is DrawingStep step ? step.Describe() : item as DrawingStepInfo ?? new DrawingStepInfo(item?.ToString()));
    private void RefreshState()
    {
        if (IsDisposed || _items is null) return;
        if (_refreshing) { _pendingRefresh = true; return; }
        _refreshing = true;
        try
        {
            using var update = DrawingUpdates.Begin(this);
            using var styles = new DrawingStyleUpdateBatch();
            var passes = 0;
            do
            {
                if (++passes > 16) throw new InvalidOperationException("Step state did not settle.");
                _pendingRefresh = false; var version = _sourceVersion;
                var items = _items; var info = items.Select(Describe).ToArray();
                if (version != _sourceVersion || IsDisposed) { _pendingRefresh = true; continue; }
                var commands = new HashSet<ICommand>(info.Select(item => item.Command).OfType<ICommand>(), ReferenceComparer<ICommand>.Instance);
                if (NavigateCommand is { } command) commands.Add(command);
                foreach (var old in _commands.Where(value => !commands.Contains(value)).ToArray()) { _commandSubscriptions[old].Dispose(); _commandSubscriptions.Remove(old); _commands.Remove(old); }
                foreach (var value in commands) if (_commands.Add(value)) _commandSubscriptions.Add(value, new WeakEventSubscription<ICommand, DrawingSteps>(value, this, static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler, static (owner, sender, args) => owner.CommandChanged(sender, args)));
                var current = CurrentIndex;
                StepStatus Effective(int index) => info[index].Status ?? (index < current ? StepStatus.Finish : index == current ? Status : StepStatus.Wait);
                var states = new DrawingStepState[items.Length];
                for (var i = 0; i < states.Length; i++)
                    states[i] = new(items[i], info[i], i, Effective(i), i == current, CanNavigate(i, info[i]), i == states.Length - 1,
                        i + 1 < states.Length && Effective(i + 1) == StepStatus.Error ? StepStatus.Error : Effective(i) == StepStatus.Finish ? StepStatus.Finish : StepStatus.Wait);
                if (version != _sourceVersion || IsDisposed) { _pendingRefresh = true; continue; }
                _states = states;
                if (!_pendingItem)
                {
                    _publishing = true;
                    try { CurrentItem = current >= 0 && current < items.Length ? items[current] : null; }
                    finally { _publishing = false; }
                }
                _presenter?.Synchronize();
            } while (_pendingRefresh && !IsDisposed);
        }
        finally { _refreshing = false; }
    }
    private bool CanNavigate(int index, DrawingStepInfo info)
    {
        if (IsDisposed || !IsInputEnabled || !IsNavigationEnabled || !info.IsEnabled || index < 0 || index >= _items.Length) return false;
        var current = CurrentIndex; var version = _sourceVersion; var items = _items;
        var request = new DrawingStepNavigationRequest(index, items[index], current, current >= 0 && current < items.Length ? items[current] : null);
        if (NavigateCommand?.CanExecute(NavigateCommandParameter ?? request) == false || version != _sourceVersion || IsDisposed) return false;
        return (info.Command?.CanExecute(info.CommandParameter ?? items[index]) ?? true) && version == _sourceVersion && !IsDisposed;
    }
    public bool RequestNavigation(int index)
    {
        if (index < 0 || index >= _states.Length || !IsVisible) return false;
        using var update = DrawingUpdates.Begin(this);
        using var styles = new DrawingStyleUpdateBatch();
        var version = _sourceVersion; var state = _states[index];
        var request = new DrawingStepNavigationRequest(index, state.Item, CurrentIndex, CurrentItem);
        var command = NavigateCommand; var parameter = NavigateCommandParameter ?? request;
        if (!CanNavigate(index, state.Info) || version != _sourceVersion || IsDisposed) return false;
        CurrentIndex = index;
        if (version != _sourceVersion || IsDisposed || CurrentIndex != index) return false;
        command?.Execute(parameter);
        if (!IsDisposed && version == _sourceVersion) state.Info.Command?.Execute(state.Info.CommandParameter ?? state.Item);
        return !IsDisposed && CurrentIndex == index;
    }
    private void PointerNavigate(object? sender, DrawingRoutedPointerEventArgs args)
    {
        if (args.Handled || args.Pointer.Device == PointerDeviceType.Mouse && args.Pointer.Button != MouseButton.Left) return;
        for (var node = args.OriginalSource as IDrawingElement; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
        {
            if (node is DrawingStepsItem item && item.OwnerContext?.Owner == this)
            { if (RequestNavigation(item.ItemIndex)) { Focus(); args.Handled = true; } return; }
            if (node.Focusable || node is IDrawingPointerInputOwner) return;
        }
    }
    public static readonly RoutedCommand MoveLeftCommand = new("MoveLeft", typeof(DrawingSteps));
    public static readonly RoutedCommand MoveRightCommand = new("MoveRight", typeof(DrawingSteps));
    public static readonly RoutedCommand MoveUpCommand = new("MoveUp", typeof(DrawingSteps));
    public static readonly RoutedCommand MoveDownCommand = new("MoveDown", typeof(DrawingSteps));
    public static readonly RoutedCommand FirstStepCommand = new("FirstStep", typeof(DrawingSteps));
    public static readonly RoutedCommand LastStepCommand = new("LastStep", typeof(DrawingSteps));
    public static readonly RoutedCommand SelectStepCommand = new("SelectStep", typeof(DrawingSteps));
    public static readonly RoutedCommand ConfirmStepCommand = new("ConfirmStep", typeof(DrawingSteps));
    static DrawingSteps() => ControlKeyMap.Register<DrawingSteps>(
        static (owner, key, source, action) => { if (owner.IsFocused) owner.HandleKey(key, action); },
        GestureModifiers.Shift,
        (Key.Left, MoveLeftCommand),
        (Key.Right, MoveRightCommand),
        (Key.Up, MoveUpCommand),
        (Key.Down, MoveDownCommand),
        (Key.Home, FirstStepCommand),
        (Key.End, LastStepCommand),
        (Key.Space, SelectStepCommand),
        (Key.Enter, ConfirmStepCommand));

    private void HandleKey(KeyEventArgs e, Key action)
    {
        if (!IsNavigationEnabled || !IsInputEnabled) return;
        var key = DrawingFlowLayout.LogicalKey(this, action); var orientation = _presenter?.EffectiveOrientation ?? Orientation;
        if (key is Key.Space or Key.Enter) { if (!e.IsRepeat) RequestNavigation(CurrentIndex); e.Handled = true; return; }
        var direction = key == Key.Home ? 1 : key == Key.End ? -1 : orientation == Orientation.Horizontal ? key == Key.Right ? 1 : key == Key.Left ? -1 : 0 : key == Key.Down ? 1 : key == Key.Up ? -1 : 0;
        if (direction == 0) return;
        var next = key == Key.Home ? 0 : key == Key.End ? _states.Length - 1 : CurrentIndex + direction;
        for (; next >= 0 && next < _states.Length; next += direction) if (RequestNavigation(next)) break;
        e.Handled = true;
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == IsEnabledProperty) RefreshState(); }
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e); _presenter = e.NameScope.Find<IDrawingStepsPresenter>("PART_ItemsPresenter");
        if (_presenter is { } presenter)
        {
            var context = new PresentationContext(this);
            _attachment = DrawingPresenterAttachment.Attach(this, presenter,
                () => { if (ReferenceEquals(_presenter, presenter)) _presenter = null; context.Dispose(); }, () => presenter.Attach(context));
        }
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { _presenter = null; var attachment = _attachment; _attachment = null; try { attachment?.Dispose(); } finally { base.OnTemplateRemoving(e); } }
    private sealed class PresentationContext(DrawingSteps owner) : IDrawingStepsPresentationContext, IDisposable
    {
        private DrawingSteps? _owner = owner;
        public bool IsActive => _owner is { IsDisposed: false };
        public IDrawingSteps Owner => _owner ?? throw new ObjectDisposedException(nameof(PresentationContext));
        public int Count => IsActive ? _owner!._states.Length : 0;
        public DrawingStepState GetState(int index) => IsActive ? _owner!._states[index] : throw new ObjectDisposedException(nameof(PresentationContext));
        public bool RequestNavigation(int index) => IsActive && _owner!.RequestNavigation(index);
        public void Dispose() => _owner = null;
    }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.List;
    public string? SemanticName => AutomationName;
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => Focus();
    public int SemanticItemCount => _items.Length;
    public bool SemanticCanSelectMultiple => false;
    public bool SemanticIsSelectionRequired => false;
    public IReadOnlyList<int> SemanticSelectedIndexes => CurrentIndex >= 0 && CurrentIndex < _items.Length ? new[] { CurrentIndex } : Array.Empty<int>();
    public int SemanticFocusedIndex => CurrentIndex;
    public IDrawingSemanticSelectionItemElement? GetSemanticItem(int index) => _presenter?.GetSemanticItem(index);
    protected override void OnDispose()
    {
        _pointer.Dispose();
        _sourceSubscription?.Dispose(); _sourceSubscription = null;
        foreach (var subscription in _modelSubscriptions.Values) subscription.Dispose(); _modelSubscriptions.Clear();
        foreach (var subscription in _commandSubscriptions.Values) subscription.Dispose(); _commandSubscriptions.Clear();
        _itemChanges.Clear(); _commands.Clear(); _source = null; _requestedItem = null;
        _items = Array.Empty<object?>(); _states = Array.Empty<DrawingStepState>(); base.OnDispose();
    }
    private sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly ReferenceComparer<T> Instance = new();
        public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
        public int GetHashCode(T value) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    }
}
