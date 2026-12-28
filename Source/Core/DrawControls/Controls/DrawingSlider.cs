using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless scalar slider. Pointer and keyboard values share clamping and tick snapping.</summary>
[DrawingTemplateContract]
[DrawingTemplatePart("PART_Track", typeof(DrawingRangePresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("dragging", "horizontal", "pressed", "vertical")]
public partial class DrawingSlider : DrawingRangeBase, IDrawingRangeSlider, IDrawingDragCaptureElement, IDrawingPointerInputOwner
{
    protected override bool DrawOwnBackground => false;
    public virtual bool OwnsPointerInput => true;
    public static readonly BindableProperty<DrawingSlider, Orientation> OrientationProperty =
        BindableProperty<DrawingSlider, Orientation>.Create(nameof(Orientation), Orientation.Horizontal,
            validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSlider, bool> IsDirectionReversedProperty =
        BindableProperty<DrawingSlider, bool>.Create(nameof(IsDirectionReversed), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSlider, double> SmallChangeProperty =
        BindableProperty<DrawingSlider, double>.Create(nameof(SmallChange), 1d, validateValue: static (_, value) => Positive(value));
    public static readonly BindableProperty<DrawingSlider, double> LargeChangeProperty =
        BindableProperty<DrawingSlider, double>.Create(nameof(LargeChange), 10d, validateValue: static (_, value) => Positive(value));
    public static readonly BindableProperty<DrawingSlider, double> TickFrequencyProperty =
        BindableProperty<DrawingSlider, double>.Create(nameof(TickFrequency), 1d, validateValue: static (_, value) => Positive(value));
    public static readonly BindableProperty<DrawingSlider, bool> IsSnapToTickEnabledProperty =
        BindableProperty<DrawingSlider, bool>.Create(nameof(IsSnapToTickEnabled), false);
    public static readonly BindableProperty<DrawingSlider, bool> IsMoveToPointEnabledProperty =
        BindableProperty<DrawingSlider, bool>.Create(nameof(IsMoveToPointEnabled), false);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public bool IsDirectionReversed { get => GetValue(IsDirectionReversedProperty); set => SetValue(IsDirectionReversedProperty, value); }
    public double SmallChange { get => GetValue(SmallChangeProperty); set => SetValue(SmallChangeProperty, value); }
    public double LargeChange { get => GetValue(LargeChangeProperty); set => SetValue(LargeChangeProperty, value); }
    public double TickFrequency { get => GetValue(TickFrequencyProperty); set => SetValue(TickFrequencyProperty, value); }
    public bool IsSnapToTickEnabled { get => GetValue(IsSnapToTickEnabledProperty); set => SetValue(IsSnapToTickEnabledProperty, value); }
    public bool IsMoveToPointEnabled { get => GetValue(IsMoveToPointEnabledProperty); set => SetValue(IsMoveToPointEnabledProperty, value); }
    public bool IsDragging => _pointer is not null;
    public bool IsPointerDragging => IsDragging;
    private int? _pointer;
    private double _dragOffset;
    private DrawingRangePresenter? _track;
    public DrawingSlider()
    {
        Focusable = true;
        // The slider owns capture. Routed subscribers also need the initial
        // press, secondary releases and ScrollBar's release/EndScroll bracket.
        PointerPressed += (_, e) =>
        {
            if (_pointer is null && e.X is double x && e.Y is double y &&
                DrawingControlDrag.Begin(this, e) is { } drag &&
                TryStartDrag(new InteractionPointerInput(e, new Point(x, y))) && IsDragging)
                _drag = drag;
        };
        PointerMoved += (_, e) =>
        {
            if (_pointer == (e.PointerId ?? 0) && e.X is double x && e.Y is double y)
                MoveDrag(new InteractionPointerInput(e, new Point(x, y)));
        };
        PointerReleased += (_, e) =>
        {
            if (_drag?.End(e) != true) return;
            if (e.X is double x && e.Y is double y) MoveDrag(new InteractionPointerInput(e, new Point(x, y)));
            EndDrag();
        };
        PointerCancelled += (_, e) => { if (e.PointerId is null || _pointer == e.PointerId) EndDrag(); };
        LostFocus += (_, _) => EndDrag();
        Interactions.Changed += (_, _) => EndDrag();
    }

    private DrawingControlDrag? _drag;
    internal virtual bool TryStartDrag(InteractionPointerInput e)
    {
        if (!IsInputEnabled || _pointer is not null) return false;
        if (FractionAt(e) is not double fraction) return false;
        Focus();
        var desired = Reversed ? 1 - fraction : fraction;
        if (IsRangeEnabled) { BeginRangeDrag(e, desired); return true; }
        var distance = Math.Abs(fraction - (Reversed ? 1 - RangeFraction : RangeFraction)) * TrackLength;
        if (IsMoveToPointEnabled || distance <= (_track?.ThumbDiameter ?? 14) / 2)
        {
            _pointer = e.PointerId;
            // Keep the physical grab point, including grabs near a thumb edge.
            // A normalized offset drifts if viewport/thumb geometry changes.
            _dragOffset = IsMoveToPointEnabled ? 0 : (desired - RangeFraction) * TrackLength;
            if (IsMoveToPointEnabled) SetInteractiveValue(ValueAt(desired));
            InvalidateVisual();
        }
        else ChangeBy(desired > RangeFraction ? LargeChange : -LargeChange);
        return true;
    }
    protected virtual bool Reversed => IsDirectionReversed ^ (Orientation == Orientation.Vertical) ^ (Orientation == Orientation.Horizontal && DrawingFlowLayout.IsRightToLeft(this));
    internal bool VisualReversed => Reversed;
    private double TrackLength => Math.Max(0, (Orientation == Orientation.Horizontal ? _track?.LayoutRect.Width ?? LayoutRect.Width : _track?.LayoutRect.Height ?? LayoutRect.Height) - (_track?.ThumbDiameter ?? 14));
    private double? FractionAt(InteractionPointerInput e)
    {
        if (TrackLength <= 0) return null;
        var x = e.Position.X; var y = e.Position.Y;
        for (IDrawingElement? part = _track; part is not null && !ReferenceEquals(part, this); part = part.VisualParent)
        { x -= part.LayoutRect.X; y -= part.LayoutRect.Y; }
        // Do not clamp before subtracting the grab offset: an edge grab needs
        // coordinates beyond the thumb-center travel to reach Minimum/Maximum.
        return ((Orientation == Orientation.Horizontal ? x : y) - (_track?.ThumbDiameter ?? 14) / 2) / TrackLength;
    }
    private void MoveDrag(InteractionPointerInput e)
    {
        if (IsRangeEnabled) { MoveRangeDrag(e); return; }
        if (FractionAt(e) is double fraction)
            SetInteractiveValue(ValueAt(Math.Max(0, Math.Min(1, (Reversed ? 1 - fraction : fraction) - _dragOffset / TrackLength))));
    }
    public void SetInteractiveValue(double value)
    {
        if (IsRangeEnabled && ActiveThumb == DrawingSliderThumb.Upper) { SetInteractiveUpperValue(value); return; }
        if (!IsInputEnabled || !Finite(value)) return;
        value = Math.Max(Minimum, Math.Min(Maximum, value));
        // The maximum endpoint remains reachable when the last interval is partial (see Snap).
        Value = Snap(value);
    }
    private void EndDrag() { if (_pointer is null) return; _drag = null; _pointer = null; _dragWholeRange = false; InvalidateVisual(); }
    private void ChangeBy(double delta)
    { var value = Value + delta; SetInteractiveValue(Finite(value) ? value : value > 0 ? Maximum : Minimum); }
    protected override void OnEffectiveInputStateChanged() { if (!IsInputEnabled) EndDrag(); base.OnEffectiveInputStateChanged(); }
    public static readonly RoutedCommand IncreaseSmallCommand = new("IncreaseSmall", typeof(DrawingSlider));
    public static readonly RoutedCommand DecreaseSmallCommand = new("DecreaseSmall", typeof(DrawingSlider));
    public static readonly RoutedCommand IncreaseLargeCommand = new("IncreaseLarge", typeof(DrawingSlider));
    public static readonly RoutedCommand DecreaseLargeCommand = new("DecreaseLarge", typeof(DrawingSlider));
    public static readonly RoutedCommand ToMinimumCommand = new("ToMinimum", typeof(DrawingSlider));
    public static readonly RoutedCommand ToMaximumCommand = new("ToMaximum", typeof(DrawingSlider));
    public static readonly RoutedCommand NextThumbCommand = new("NextThumb", typeof(DrawingSlider));
    public static readonly RoutedCommand PreviousThumbCommand = new("PreviousThumb", typeof(DrawingSlider));

    private static void RegisterSliderInputs()
    {
        DrawingControlDrag.Register<DrawingSlider>();
        var actions = new (Key Key, RoutedCommand Command)[]
        {
            (Key.Up, IncreaseSmallCommand), (Key.Down, DecreaseSmallCommand),
            (Key.PageUp, IncreaseLargeCommand), (Key.PageDown, DecreaseLargeCommand),
            (Key.Home, ToMinimumCommand), (Key.End, ToMaximumCommand),
            (Key.Tab, NextThumbCommand), (Key.Tab, PreviousThumbCommand)
        };
        InputDefaults.Register(typeof(DrawingSlider), () =>
            actions.Select(item => new KeyBinding
            {
                Gesture = new KeyGesture(item.Key, item.Command == PreviousThumbCommand ? ModifierKeys.Shift : ModifierKeys.None),
                Command = item.Command, AllowRepeat = true
            }).Concat(new[]
            {
                new KeyBinding { Gesture = new KeyGesture(Key.Right), Command = IncreaseSmallCommand, CommandParameter = Key.Right, AllowRepeat = true },
                new KeyBinding { Gesture = new KeyGesture(Key.Left), Command = DecreaseSmallCommand, CommandParameter = Key.Left, AllowRepeat = true }
            }));
        foreach (var (key, command) in actions)
            CommandManager.RegisterClassCommandBinding(typeof(DrawingSlider), new CommandBinding(command, (_, e) =>
            {
                var slider = (DrawingSlider)e.Source;
                var physical = e.Parameter is Key.Left or Key.Right ? (Key)e.Parameter : key;
                var input = e.Key ?? new KeyEventArgs(default);
                slider.Navigate(input, physical, command == PreviousThumbCommand);
                e.Handled = input.Handled;
            }));
    }

    private void Navigate(KeyEventArgs e, Key action, bool previous)
    {
        if (IsRangeEnabled && HandleRangeKey(e, action, previous)) return;
        if (e.Handled || e.IsComposing || !IsFocused || !IsInputEnabled) return;
        var amount = IsSnapToTickEnabled ? Math.Max(SmallChange, TickFrequency) : SmallChange;
        var step = IsDirectionReversed ? -amount : amount;
        var value = NavigationValue(DrawingFlowLayout.LogicalKey(this, action), step);
        // With explicit ticks, arrow keys move to the neighbouring tick (a fixed step could snap back to the same one).
        if (IsSnapToTickEnabled && HasExplicitTicks && !double.IsNaN(value) && value != Minimum && value != Maximum && Math.Abs(value - Value) <= amount + 1e-9)
            value = StepExplicitTick(Value, Math.Sign(value - Value));
        if (double.IsNaN(value)) return;
        SetInteractiveValue(Finite(value) ? value : value > 0 ? Maximum : Minimum); e.Handled = true;
    }
    protected virtual double NavigationValue(Key key, double step) => key switch
        {
            Key.Home => Minimum, Key.End => Maximum,
            Key.Left or Key.Down => Value - step, Key.Right or Key.Up => Value + step,
            Key.PageDown => Value - LargeChange, Key.PageUp => Value + LargeChange,
            _ => double.NaN
        };
    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    { base.OnApplyTemplate(e); _track = e.NameScope.Find<DrawingRangePresenter>("PART_Track"); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    { EndDrag(); _track = null; base.OnTemplateRemoving(e); }
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; yield return Orientation == Orientation.Horizontal ? "horizontal" : "vertical"; if (IsDragging) { yield return "dragging"; yield return "pressed"; } }
}
