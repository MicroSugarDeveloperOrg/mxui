using System.Collections;
using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless, command-driven carousel over ordinary model items. No theme or motion dependency.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_ItemsPresenter", typeof(IDrawingCarouselPresenter), DrawingTemplatePartRequirement.Required)]
public partial class DrawingCarousel : DrawingListBox, IDrawingCarousel, IDrawingSemanticVirtualSelection
{
    private IDisposable? _commandSubscription;
    private void ObserveCommand(ICommand? command)
    {
        _commandSubscription?.Dispose(); _commandSubscription = null;
        if (command is not null) _commandSubscription = new WeakEventSubscription<ICommand, DrawingCarousel>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, sender, args) => owner.CommandChanged(sender, args));
    }
    static DrawingCarousel() => SelectionModeProperty.OverrideMetadata<DrawingCarousel, SelectionMode>(SelectionMode.AlwaysSelected,
        coerceValue: static (_, _) => SelectionMode.AlwaysSelected);
    public static readonly BindableProperty<DrawingCarousel, bool> IsInfiniteProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(IsInfinite), true);
    public static readonly BindableProperty<DrawingCarousel, bool> AutoPlayProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(AutoPlay), false);
    public static readonly BindableProperty<DrawingCarousel, TimeSpan> AutoPlayIntervalProperty = BindableProperty<DrawingCarousel, TimeSpan>.Create(nameof(AutoPlayInterval), TimeSpan.FromSeconds(3), validateValue: static (_, v) => v >= TimeSpan.FromMilliseconds(100) && v <= TimeSpan.FromDays(1));
    public static readonly BindableProperty<DrawingCarousel, bool> PauseOnHoverProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(PauseOnHover), true);
    public static readonly BindableProperty<DrawingCarousel, bool> PauseOnFocusProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(PauseOnFocus), true);
    public static readonly BindableProperty<DrawingCarousel, bool> ShowDotsProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(ShowDots), true, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingCarousel, bool> ShowArrowsProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(ShowArrows), false, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingCarousel, bool> AdaptiveHeightProperty = BindableProperty<DrawingCarousel, bool>.Create(nameof(AdaptiveHeight), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCarousel, Orientation> OrientationProperty = BindableProperty<DrawingCarousel, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, validateValue: static (_, v) => v is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingCarousel, CarouselDotPlacement> DotPlacementProperty = BindableProperty<DrawingCarousel, CarouselDotPlacement>.Create(nameof(DotPlacement), CarouselDotPlacement.Bottom, validateValue: static (_, v) => v >= CarouselDotPlacement.Top && v <= CarouselDotPlacement.End, options: BindablePropertyOptions.AffectsArrange);
    public static readonly BindableProperty<DrawingCarousel, ICommand?> NavigateCommandProperty = BindableProperty<DrawingCarousel, ICommand?>.Create(nameof(NavigateCommand), null, propertyChanged: static (c, old, value) => { c.ObserveCommand(value); c.RefreshCommands(); });
    private static readonly BindablePropertyKey<DrawingCarousel, double> AutoPlayProgressKey = BindableProperty<DrawingCarousel, double>.CreateReadOnly(nameof(AutoPlayProgress), 0d);
    public static readonly BindableProperty<DrawingCarousel, double> AutoPlayProgressProperty = AutoPlayProgressKey.BindableProperty;
    public bool IsInfinite { get => GetValue(IsInfiniteProperty); set => SetValue(IsInfiniteProperty, value); }
    public bool AutoPlay { get => GetValue(AutoPlayProperty); set => SetValue(AutoPlayProperty, value); }
    public TimeSpan AutoPlayInterval { get => GetValue(AutoPlayIntervalProperty); set => SetValue(AutoPlayIntervalProperty, value); }
    public bool PauseOnHover { get => GetValue(PauseOnHoverProperty); set => SetValue(PauseOnHoverProperty, value); }
    public bool PauseOnFocus { get => GetValue(PauseOnFocusProperty); set => SetValue(PauseOnFocusProperty, value); }
    public bool ShowDots { get => GetValue(ShowDotsProperty); set => SetValue(ShowDotsProperty, value); }
    public bool ShowArrows { get => GetValue(ShowArrowsProperty); set => SetValue(ShowArrowsProperty, value); }
    public bool AdaptiveHeight { get => GetValue(AdaptiveHeightProperty); set => SetValue(AdaptiveHeightProperty, value); }
    /// <summary>Share of the viewport each slide takes (0..1]; below 1 the current slide is centered and its neighbours show at the edges.</summary>
    public static readonly BindableProperty<DrawingCarousel, double> ViewportFractionProperty = BindableProperty<DrawingCarousel, double>.Create(nameof(ViewportFraction), 1d,
        validateValue: static (_, v) => v > 0 && v <= 1, options: BindablePropertyOptions.AffectsMeasure);
    public double ViewportFraction { get => GetValue(ViewportFractionProperty); set => SetValue(ViewportFractionProperty, value); }
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public CarouselDotPlacement DotPlacement { get => GetValue(DotPlacementProperty); set => SetValue(DotPlacementProperty, value); }
    /// <summary>Optional business guard/notification. Parameter is the destination source index.</summary>
    public ICommand? NavigateCommand { get => GetValue(NavigateCommandProperty); set => SetValue(NavigateCommandProperty, value); }
    public double AutoPlayProgress => GetValue(AutoPlayProgressProperty);
    private readonly Command _next, _previous;
    private readonly Command<object?> _goTo;
    public ICommand NextCommand => _next;
    public ICommand PreviousCommand => _previous;
    public ICommand GoToCommand => _goTo;
    internal int NavigationStep { get; private set; }
    public int SlideCount => ((IList)IndexedItems).Count;
    private IDisposable? _frames;
    private bool _unloaded;
    private double _elapsed;
    public DrawingCarousel()
    {
        _next = new Command(() => Move(1), () => CanGo(Target(1)));
        _previous = new Command(() => Move(-1), () => CanGo(Target(-1)));
        _goTo = new Command<object?>(parameter => { if (parameter is int index) GoTo(index); }, parameter => parameter is int index && CanGo(index));
        Loaded += (_, _) => { _unloaded = false; SynchronizeClock(); };
        Unloaded += (_, _) => { _unloaded = true; StopClock(); ResetProgress(); };
    }
    private int Target(int step) => SlideCount == 0 ? -1 : IsInfinite ? (SelectedIndex + step + SlideCount) % SlideCount : SelectedIndex + step;
    private bool CanGo(int index) => !IsDisposed && IsInputEnabled && SlideCount > 1 && index >= 0 && index < SlideCount && index != SelectedIndex && (NavigateCommand?.CanExecute(index) ?? true);
    public bool GoTo(int index) => Navigate(index, 0);
    public bool Next() => Move(1);
    public bool Previous() => Move(-1);
    public new bool SelectSemanticVirtualItem(int index, bool selected, bool addToSelection) => selected && GoTo(index);
    private bool Move(int step) => Navigate(Target(step), step);
    private bool Navigate(int index, int step)
    {
        if (!CanGo(index)) return false;
        var item = ((IList)IndexedItems)[index];
        NavigateCommand?.Execute(index);
        if (IsDisposed || index >= SlideCount || !ReferenceEquals(item, ((IList)IndexedItems)[index]) && !Equals(item, ((IList)IndexedItems)[index])) return false;
        NavigationStep = step;
        try { Select(index); } finally { NavigationStep = 0; }
        ResetProgress(); return !IsDisposed && SelectedIndex == index;
    }
    protected override void HandleKey(KeyEventArgs e)
    {
        if (!IsInputEnabled || e.IsComposing || e.Modifiers != ModifierKeys.None) return;
        var key = DrawingFlowLayout.LogicalKey(this, e.Key);
        if (key == Key.Home) { GoTo(0); e.Handled = true; }
        else if (key == Key.End) { GoTo(SlideCount - 1); e.Handled = true; }
        else if (Orientation == Orientation.Horizontal ? key is Key.Left or Key.Right : key is Key.Up or Key.Down)
        { Move(key is Key.Right or Key.Down ? 1 : -1); e.Handled = true; }
    }
    protected override void OnItemsChanged() { base.OnItemsChanged(); RaisePropertyChanged(nameof(SlideCount)); RefreshCommands(); ResetProgress(); SynchronizeClock(); }
    protected override void OnSelectionCommitted() { base.OnSelectionCommitted(); RefreshCommands(); ResetProgress(); InvalidateArrange(); }
    private void CommandChanged(object? sender, EventArgs e) => RefreshCommands();
    private void RefreshCommands() { _next?.RaiseCanExecuteChanged(); _previous?.RaiseCanExecuteChanged(); _goTo?.RaiseCanExecuteChanged(); }
    private void ResetProgress() { _elapsed = 0; if (AutoPlayProgress != 0) SetValue(AutoPlayProgressKey, 0d); }
    private bool CanTick => AutoPlay && SlideCount > 1 && (IsInfinite || SelectedIndex < SlideCount - 1) && IsInputEnabled && IsVisible && IsMotionEnabled && !_unloaded && !IsDisposed;
    private bool IsPaused
    {
        get
        {
            if (PauseOnHover && VisualRoot is IDrawingPointerPresence pointer && pointer.IsMouseOver(this)) return true;
            if (PauseOnFocus && VisualRoot is IDrawingScene scene)
                for (var node = scene.FocusedElement; node is not null; node = node.VisualParent) if (ReferenceEquals(node, this)) return true;
            return false;
        }
    }
    private void SynchronizeClock()
    {
        if (!CanTick || VisualRoot is not IDrawingFrameClock clock) { StopClock(); return; }
        _frames ??= clock.SubscribeFrames(this, Advance, StopClock, DrawingFrameOptions.CancelWhenHidden);
    }
    private bool Advance(TimeSpan delta)
    {
        if (!CanTick) { StopClock(); return false; }
        if (IsPaused) return true;
        _elapsed += Math.Max(0, delta.TotalMilliseconds);
        if (_elapsed >= AutoPlayInterval.TotalMilliseconds)
        { _elapsed = 0; Move(1); }
        var progress = _elapsed / AutoPlayInterval.TotalMilliseconds;
        if (progress != AutoPlayProgress) SetValue(AutoPlayProgressKey, progress);
        return true;
    }
    private void StopClock() { var frames = _frames; _frames = null; frames?.Dispose(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { StopClock(); base.OnVisualRootChanged(e); ResetProgress(); SynchronizeClock(); }
    protected override void OnDraw(IDrawingContext context) { base.OnDraw(context); SynchronizeClock(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsInfiniteProperty || property == IsEnabledProperty) RefreshCommands();
        if (property == OrientationProperty && IsSwipeEnabled) ApplySwipe();
        if (property == AutoPlayProperty || property == AutoPlayIntervalProperty || property == IsVisibleProperty || property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty || property == IsEnabledProperty)
        { ResetProgress(); SynchronizeClock(); }
    }
    protected override void OnDispose()
    { StopClock(); _commandSubscription?.Dispose(); _commandSubscription = null; base.OnDispose(); }
}
