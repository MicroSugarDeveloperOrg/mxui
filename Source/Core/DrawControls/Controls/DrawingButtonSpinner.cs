using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Spin direction of a <see cref="DrawingButtonSpinner"/> (standard SpinDirection).</summary>
public enum SpinDirection { Increase, Decrease }
/// <summary>Allowed spin directions (standard ValidSpinDirections).</summary>
[Flags] public enum ValidSpinDirections { None = 0, Increase = 1, Decrease = 2 }
/// <summary>Side of the spin buttons (standard Location).</summary>
public enum SpinnerLocation { Left, Right }

/// <summary>Raised by a <see cref="DrawingButtonSpinner"/> when the user spins.</summary>
public sealed class SpinEventArgs(SpinDirection direction, bool usingMouseWheel = false) : EventArgs
{
    public SpinDirection Direction { get; } = direction;
    public bool UsingMouseWheel { get; } = usingMouseWheel;
}

/// <summary>
/// Content with increase / decrease buttons (standard ButtonSpinner). The buttons (PART_IncreaseButton /
/// PART_DecreaseButton), Up / Down keys while focus is within, and the mouse wheel raise <see cref="Spin"/>;
/// the content (e.g. a text box) interprets it. ValidSpinDirection enables each direction.
/// </summary>
[DrawingTemplatePart("PART_IncreaseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_DecreaseButton", typeof(DrawingButton), DrawingTemplatePartRequirement.Optional)]
[DrawingPseudoClasses("left", "right")]
public class DrawingButtonSpinner : DrawingContentControl
{
    public static readonly BindableProperty<DrawingButtonSpinner, bool> AllowSpinProperty =
        BindableProperty<DrawingButtonSpinner, bool>.Create(nameof(AllowSpin), true, propertyChanged: static (s, _, _) => s.UpdateDirections());
    public static readonly BindableProperty<DrawingButtonSpinner, bool> ShowButtonSpinnerProperty =
        BindableProperty<DrawingButtonSpinner, bool>.Create(nameof(ShowButtonSpinner), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingButtonSpinner, ValidSpinDirections> ValidSpinDirectionProperty =
        BindableProperty<DrawingButtonSpinner, ValidSpinDirections>.Create(nameof(ValidSpinDirection), ValidSpinDirections.Increase | ValidSpinDirections.Decrease,
            propertyChanged: static (s, _, _) => s.UpdateDirections());
    private static readonly BindablePropertyKey<DrawingButtonSpinner, Dock> SpinnerDockKey = BindableProperty<DrawingButtonSpinner, Dock>.CreateReadOnly(nameof(SpinnerDock), Dock.Right);
    public static readonly BindableProperty<DrawingButtonSpinner, SpinnerLocation> ButtonSpinnerLocationProperty =
        BindableProperty<DrawingButtonSpinner, SpinnerLocation>.Create(nameof(ButtonSpinnerLocation), SpinnerLocation.Right,
            propertyChanged: static (s, _, _) => { s.SetValue(SpinnerDockKey, s.ButtonSpinnerLocation == SpinnerLocation.Left ? Dock.Left : Dock.Right); s.InvalidateVisual(); });
    private static readonly BindablePropertyKey<DrawingButtonSpinner, bool> CanIncreaseKey = BindableProperty<DrawingButtonSpinner, bool>.CreateReadOnly(nameof(CanIncrease), true);
    private static readonly BindablePropertyKey<DrawingButtonSpinner, bool> CanDecreaseKey = BindableProperty<DrawingButtonSpinner, bool>.CreateReadOnly(nameof(CanDecrease), true);
    public static readonly BindableProperty<DrawingButtonSpinner, bool> CanIncreaseProperty = CanIncreaseKey.BindableProperty;
    public static readonly BindableProperty<DrawingButtonSpinner, bool> CanDecreaseProperty = CanDecreaseKey.BindableProperty;
    /// <summary>Dock side of the spin buttons for the template (from ButtonSpinnerLocation).</summary>
    public static readonly BindableProperty<DrawingButtonSpinner, Dock> SpinnerDockProperty = SpinnerDockKey.BindableProperty;

    /// <summary>Whether spinning is enabled (buttons stay visible but disabled when false).</summary>
    public bool AllowSpin { get => GetValue(AllowSpinProperty); set => SetValue(AllowSpinProperty, value); }
    /// <summary>Whether the spin buttons are shown.</summary>
    public bool ShowButtonSpinner { get => GetValue(ShowButtonSpinnerProperty); set => SetValue(ShowButtonSpinnerProperty, value); }
    /// <summary>Directions the user may spin.</summary>
    public ValidSpinDirections ValidSpinDirection { get => GetValue(ValidSpinDirectionProperty); set => SetValue(ValidSpinDirectionProperty, value); }
    /// <summary>Side of the spin buttons.</summary>
    public SpinnerLocation ButtonSpinnerLocation { get => GetValue(ButtonSpinnerLocationProperty); set => SetValue(ButtonSpinnerLocationProperty, value); }
    /// <summary>Standard ButtonSpinner :left / :right (the side of the spin buttons).</summary>
    protected override IEnumerable<string> GetStyleStates()
    { foreach (var state in base.GetStyleStates()) yield return state; yield return ButtonSpinnerLocation == SpinnerLocation.Left ? "left" : "right"; }
    public bool CanIncrease => GetValue(CanIncreaseProperty);
    public bool CanDecrease => GetValue(CanDecreaseProperty);
    public Dock SpinnerDock => GetValue(SpinnerDockProperty);

    public event EventHandler<SpinEventArgs>? Spin;

    private DrawingButton? _up, _down;
    /// <summary>False when an owner handles Up / Down and the wheel itself (NumericUpDown's PART_Spinner).</summary>
    internal bool HandlesKeysAndWheel { get; set; } = true;
    public static readonly RoutedCommand SpinUpCommand = new("SpinUp", typeof(DrawingButtonSpinner));
    public static readonly RoutedCommand SpinDownCommand = new("SpinDown", typeof(DrawingButtonSpinner));
    public static readonly RoutedCommand SpinWheelCommand = new("SpinWheel", typeof(DrawingButtonSpinner));

    private readonly IDisposable _editorKeys;
    public DrawingButtonSpinner()
    {
        // A focused editor reserves navigation from ancestors. Spin only on the two
        // arrows it left unused, never on composing or other reserved input.
        _editorKeys = DrawingTree.AddHandler(this, DrawingInputRoutedEvents.KeyDown, (_, e) =>
        {
            if (HandlesKeysAndWheel && !e.Handled && e.Key.IsTextInputReserved &&
                e.Key.Key is Key.Up or Key.Down && !ReferenceEquals(this, e.OriginalSource))
                e.Handled = TryInvokeInputBinding(e.Key, true, this);
        });
    }
    protected override void OnDispose() { _editorKeys.Dispose(); base.OnDispose(); }

    private DrawingWheelSteps _wheel;
    private bool SpinWheel(PointerEventArgs? pointer)
    {
        if (pointer?.DeltaY is not double delta || delta == 0 || double.IsNaN(delta) || double.IsInfinity(delta)) return false;
        var steps = _wheel.Add(pointer); var direction = delta > 0 ? SpinDirection.Increase : SpinDirection.Decrease;
        if (steps == 0) return true; // part of a step: the input belongs to this control already
        var spun = false;
        for (var i = Math.Abs(steps); i > 0 && TrySpin(direction, true); i--) spun = true;
        return spun;
    }
    static DrawingButtonSpinner()
    {
        InputDefaults.Register(typeof(DrawingButtonSpinner), SpinBindings);
        Register(SpinUpCommand, SpinDirection.Increase);
        Register(SpinDownCommand, SpinDirection.Decrease);
        CommandManager.RegisterClassCommandBinding(typeof(DrawingButtonSpinner),
            new CommandBinding(SpinWheelCommand, static (_, e) =>
            {
                var spinner = (DrawingButtonSpinner)e.Source;
                e.Handled = spinner.HandlesKeysAndWheel && DrawingFocus.IsFocusWithin(spinner) && spinner.SpinWheel(e.Pointer);
            }));

        static void Register(RoutedCommand command, SpinDirection direction)
            => CommandManager.RegisterClassCommandBinding(typeof(DrawingButtonSpinner),
                new CommandBinding(command, (_, e) =>
                {
                    var spinner = (DrawingButtonSpinner)e.Source;
                    e.Handled = spinner.HandlesKeysAndWheel && spinner.TrySpin(direction, false);
                }));
    }

    internal static IEnumerable<InputBinding> SpinBindings()
    {
        yield return new KeyBinding { Gesture = new KeyGesture(Key.Up), Command = SpinUpCommand, AllowRepeat = true };
        yield return new KeyBinding { Gesture = new KeyGesture(Key.Down), Command = SpinDownCommand, AllowRepeat = true };
        yield return new PointerBinding { Gesture = new PointerGesture(PointerGestureAction.Wheel, devices: PointerGestureDevices.All), Command = SpinWheelCommand };
    }

    /// <summary>Raises Spin when the direction is currently allowed; returns whether it was raised.</summary>
    public bool TrySpin(SpinDirection direction, bool usingMouseWheel = false)
    {
        if (IsDisposed || !IsInputEnabled || (direction == SpinDirection.Increase ? !CanIncrease : !CanDecrease)) return false;
        Spin?.Invoke(this, new SpinEventArgs(direction, usingMouseWheel));
        return true;
    }

    private void UpdateDirections()
    {
        if (IsDisposed) return;
        SetValue(CanIncreaseKey, AllowSpin && IsInputEnabled && (ValidSpinDirection & ValidSpinDirections.Increase) != 0);
        if (!IsDisposed) SetValue(CanDecreaseKey, AllowSpin && IsInputEnabled && (ValidSpinDirection & ValidSpinDirections.Decrease) != 0);
    }

    private void UpClick(object? sender, ClickEventArgs e) => TrySpin(SpinDirection.Increase);
    private void DownClick(object? sender, ClickEventArgs e) => TrySpin(SpinDirection.Decrease);

    protected override void OnApplyTemplate(DrawingTemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _up = e.NameScope.Find<DrawingButton>("PART_IncreaseButton"); _down = e.NameScope.Find<DrawingButton>("PART_DecreaseButton");
        if (_up is not null) _up.Click += UpClick;
        if (_down is not null) _down.Click += DownClick;
        UpdateDirections();
    }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e)
    {
        var up = _up; var down = _down; _up = _down = null;
        var cleanup = new DrawingNotificationBatch();
        if (up is not null) cleanup.Run(() => up.Click -= UpClick);
        if (down is not null) cleanup.Run(() => down.Click -= DownClick);
        cleanup.Run(() => base.OnTemplateRemoving(e)); cleanup.ThrowIfAny();
    }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); UpdateDirections(); }
}
