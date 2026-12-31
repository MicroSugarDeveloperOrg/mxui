using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using System.Windows.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless content button. No native control, handler or application is required.</summary>
[DrawingPseudoClasses("flyout-open", "hover", "loading", "pointerover", "pressed")]
public class DrawingButton : DrawingContentControl, IDrawingButton, IDrawingSemanticElement,IDrawingKeyGestureTarget, IDrawingPointerInputOwner, IDrawingSemanticVisibility
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingButton);
    static DrawingButton()
    {
        FocusableProperty.OverrideMetadata<DrawingButton, bool>(true);
        // keyboard activation keys are a replaceable interaction, not hardcoded Space/Enter.
        DrawingInteractionDefaults.Register(typeof(DrawingButton), static () => new Interaction<DrawingInteractionContext>[] { new DrawingButtonKeyActivation() });
        DrawingTree.RegisterClassHandler<DrawingButton, DrawingAccessKeyPressedEventArgs>(DrawingAccessKeyHandler.AccessKeyPressedEvent,
            (button, args) => args.Target ??= button);
        DrawingTree.RegisterClassHandler<DrawingButton, DrawingAccessKeyEventArgs>(DrawingAccessKeyHandler.AccessKeyEvent,
            (button, args) =>
            {
                if (!button.CanActivate || button.IsDisposed || !button.IsVisible) return;
                button.Focus();
                if (!args.IsMultiple) button.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
                args.Handled = true;
            });
        HorizontalContentAlignmentProperty.OverrideMetadata<DrawingButton, HorizontalAlignment>(HorizontalAlignment.Center);
        VerticalContentAlignmentProperty.OverrideMetadata<DrawingButton, VerticalAlignment>(VerticalAlignment.Center);
        PaddingProperty.OverrideMetadata<DrawingButton, Thickness>(new Thickness(6, 4));
    }
    protected override IEnumerable<string> GetStyleStates()
    {
        foreach (var state in base.GetStyleStates()) yield return state;
        if (IsHovered) { yield return "hover"; yield return "pointerover"; }
        if (IsPressed) yield return "pressed";
        if (IsLoading) yield return "loading";
        if (Flyout is { IsOpen: true }) yield return "flyout-open"; // Button/SplitButton :flyout-open
    }
    internal readonly ButtonInteraction Interaction = new();
    private DrawingButtonPainter? _painter;
    private ICommand? _subscribedCommand;
    private bool _targetEnabled;
    private IDisposable? _commandSubscription;
    internal Size MeasuredTextSize { get; private set; }
    internal void SetMeasuredTextSize(Size size)
    {
        if (MeasuredTextSize.Equals(size)) return;
        MeasuredTextSize = size;
        InvalidateMeasure();
    }
    public override bool IsInputEnabled => IsEnabledEffective;
    /// <summary>Passive content belongs to this button's interaction; nested
    /// focusable controls and buttons remain independent input boundaries.</summary>
    public virtual bool OwnsPointerInput => true;
    protected override bool DrawOwnBackground => false;
    internal void DrawTemplateContent(IDrawingContext context, bool drawText = true)
        => (_painter ??= new DrawingButtonPainter(this)).Draw(context, new Size(LayoutRect.Width, LayoutRect.Height), drawText);
    public override void ReleaseDrawingResources() { _painter?.Dispose(); _painter = null; base.ReleaseDrawingResources(); }
    public static readonly BindableProperty<DrawingButton, string?> AutomationNameProperty =
        BindableProperty<DrawingButton, string?>.Create(nameof(AutomationName), defaultValue: null);
    public static readonly BindableProperty<DrawingButton, Brush?> FocusIndicatorBrushProperty =
        BindableProperty<DrawingButton, Brush?>.Create(nameof(FocusIndicatorBrush), defaultValue: null,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingButton, ICommand?> CommandProperty =
        BindableProperty<DrawingButton, ICommand?>.Create(nameof(Command), defaultValue: null,
            propertyChanged: (button, oldValue, newValue) =>
            {
                button.SubscribeCommand(newValue);
            });
    public static readonly BindableProperty<DrawingButton, object?> CommandParameterProperty =
        BindableProperty<DrawingButton, object?>.Create(nameof(CommandParameter), defaultValue: null);
    /// <summary>Business loading state. Blocks activation without changing the enabled appearance.
    /// Templates may display any progress visual, independently of the default theme.</summary>
    public static readonly BindableProperty<DrawingButton, bool> IsLoadingProperty =
        BindableProperty<DrawingButton, bool>.Create(nameof(IsLoading), false,
            propertyChanged: static (button, _, _) => button.OnEffectiveInputStateChanged(),
            options: BindablePropertyOptions.AffectsRender);
    public virtual bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public static readonly BindableProperty<DrawingButton, KeyGesture?> HotKeyProperty =
        BindableProperty<DrawingButton, KeyGesture?>.Create(nameof(HotKey), null,
            validateValue: static (_, gesture) => gesture is null ||
                (gesture.Value.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) != 0 && gesture.Value.Key is not (Key.None or Key.ImeProcessed) ||
                gesture.Value.Key >= Key.F1 && gesture.Value.Key <= Key.F24);
    /// <summary>Accessibility name; when unset string content is used. Rich/data content needs an explicit name.</summary>
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }
    public virtual DrawingSemanticRole SemanticRole => DrawingSemanticRole.Button;
    public static readonly BindableProperty<DrawingButton, bool> IsSemanticVisibleProperty =
        BindableProperty<DrawingButton, bool>.Create(nameof(IsSemanticVisible), true, options: BindablePropertyOptions.AffectsRender);
    /// <summary>False makes this semantic wrapper transparent; independent semantic children remain exposed.</summary>
    public virtual bool IsSemanticVisible { get => GetValue(IsSemanticVisibleProperty); set => SetValue(IsSemanticVisibleProperty, value); }
    private string? _semanticText, _semanticName;
    public virtual string? SemanticName
    {
        get
        {
            if (AutomationName is { } name) return name;
            if (Content is not string text) return null;
            if (!RecognizesContentAccessKey) return text;
            if (_semanticText != text) { _semanticText = text; _semanticName = AccessKeyText.Parse(text).Text; }
            return _semanticName;
        }
    }
    public bool IsSemanticEnabled => CanActivate;
    public virtual bool InvokeSemantic()
    {
        if (IsDisposed || !IsVisible || !CanActivate) return false;
        OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        return true;
    }
    public Brush? FocusIndicatorBrush
    { get => GetValue(FocusIndicatorBrushProperty); set => SetValue(FocusIndicatorBrushProperty, value); }
    public ICommand? Command { get => GetValue(CommandProperty); set => SetValue(CommandProperty, value); }
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }
    public KeyGesture? HotKey { get => GetValue(HotKeyProperty); set => SetValue(HotKeyProperty, value); }
    protected bool IsButtonContainerEnabled => base.IsInputEnabled;
    public virtual bool IsEnabledEffective => IsButtonContainerEnabled && CommandEnabled;
    private bool CommandEnabled => Command is IInputTargetCommand ? _targetEnabled : Command?.CanExecute(CommandParameter) ?? true;
    internal IDrawingElement? ResolveTarget()
    {
        var owner = DrawingScene.CommandOwner(this);
        if (owner is DrawingContextMenu { PlacementTarget: { } anchor } menu)
            return DrawingInputOwnership.IsWithin(menu.PreviousFocus, anchor) ? menu.PreviousFocus : anchor;
        if (owner is DrawingMenu or DrawingToolBar)
            return (DrawingTree.GetVisualRoot(owner) as DrawingScene)?.LastCommandTarget ?? owner;
        return this;
    }

    private void CommandRootChanged(object? sender, DrawingRootChangedEventArgs e)
    {
        (e.OldRoot as DrawingScene)?.UnregisterCommandSource(this);
        (e.NewRoot as DrawingScene)?.RegisterCommandSource(this);
        RefreshTargetCommand();
    }

    private bool CanExecuteAt(IInputTargetCommand command, ref IDrawingElement? target)
    {
        var owner = DrawingScene.CommandOwner(this);
        if (target is not null && owner is DrawingMenu or DrawingToolBar && !ReferenceEquals(target, owner))
        {
            // A binding veto is final. Only an unhandled focus route falls back to the owner.
            if (command is RoutedCommand routed && target is ICommandTarget focused)
            {
                var enabled = CommandManager.Route(routed, CommandParameter, focused, false, null, out var handled);
                if (handled) return enabled;
            }
            else if (command.CanExecute(CommandParameter, target, null)) return true;
            target = owner;
        }
        return command.CanExecute(CommandParameter, target, null);
    }

    internal void RefreshTargetCommand()
    {
        if (IsDisposed || Command is not IInputTargetCommand command) return;
        var target = ResolveTarget();
        bool enabled = CanExecuteAt(command, ref target);
        if (_targetEnabled == enabled) return;
        _targetEnabled = enabled;
        if (!enabled) CancelInteraction(); else Changed();
    }

    public bool CanActivate => !IsLoading && IsEnabledEffective;
    private static readonly BindablePropertyKey<DrawingButton, bool> IsPressedKey = BindableProperty<DrawingButton, bool>.CreateReadOnly(nameof(IsPressed), false);
    /// <summary>Bindable mirror of the pressed interaction state (standard XAML Button.IsPressed).</summary>
    public static readonly BindableProperty<DrawingButton, bool> IsPressedProperty = IsPressedKey.BindableProperty;
    public bool IsPressed => Interaction.Pressed;
    public bool IsHovered => Interaction.Hovered;
    public static readonly BindableProperty<DrawingButton, ClickMode> ClickModeProperty =
        BindableProperty<DrawingButton, ClickMode>.Create(nameof(ClickMode), ClickMode.Release,
            options: BindablePropertyOptions.AffectsInputPolicy);
    public ClickMode ClickMode { get => GetValue(ClickModeProperty); set => SetValue(ClickModeProperty, value); }
    public static readonly BindableProperty<DrawingButton, bool> IsDefaultProperty =
        BindableProperty<DrawingButton, bool>.Create(nameof(IsDefault), false,
            propertyChanged: static (button, _, _) => button.RefreshDefaultCancelRegistration());
    /// <summary>Enter raises Click when no other element handled it (standard XAML Button.IsDefault).</summary>
    public bool IsDefault { get => GetValue(IsDefaultProperty); set => SetValue(IsDefaultProperty, value); }
    public static readonly BindableProperty<DrawingButton, bool> IsCancelProperty =
        BindableProperty<DrawingButton, bool>.Create(nameof(IsCancel), false,
            propertyChanged: static (button, _, _) => button.RefreshDefaultCancelRegistration());
    /// <summary>Escape raises Click when no other element (or popup) handled it (standard XAML Button.IsCancel).</summary>
    public bool IsCancel { get => GetValue(IsCancelProperty); set => SetValue(IsCancelProperty, value); }
    private DrawingScene? _defaultCancelScene;
    private void RefreshDefaultCancelRegistration()
    {
        var scene = !IsDisposed && (IsDefault || IsCancel) ? VisualRoot as DrawingScene : null;
        if (ReferenceEquals(scene, _defaultCancelScene)) return;
        _defaultCancelScene?.UnregisterDefaultCancelButton(this);
        _defaultCancelScene = scene;
        scene?.RegisterDefaultCancelButton(this);
    }
    /// <summary>Raises Click for an unhandled Enter/Escape when this button is effectively visible and enabled.</summary>
    internal bool TryActivateDefaultOrCancel()
    {
        if (IsDisposed || !CanActivate) return false;
        for (IDrawingElement? element = this; element is not null; element = element.VisualParent)
            if (!element.IsVisible) return false;
        OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        return true;
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        base.OnVisualRootChanged(e);
        RefreshDefaultCancelRegistration();
    }
    public event EventHandler<ClickEventArgs>? Click;
    public static readonly BindableProperty<DrawingButton, IDrawingFlyout?> FlyoutProperty =
        BindableProperty<DrawingButton, IDrawingFlyout?>.Create(nameof(Flyout), null,
            validateValue: static (button, flyout) => CanAcceptSlot(button, flyout, button.Flyout),
            propertyChanged: static (button, old, flyout) => button.ChangeFlyout(old, flyout));
    public IDrawingFlyout? Flyout { get => GetValue(FlyoutProperty); set => SetValue(FlyoutProperty, value); }
    private void ChangeFlyout(IDrawingFlyout? old, IDrawingFlyout? flyout)
    {
        if (old is not null) { old.Close(false); old.Disposed -= FlyoutDisposed; old.Opened -= FlyoutOpenChanged; old.Closed -= FlyoutOpenChanged; LogicalOnlyChildren.Remove(old); }
        if (flyout is not null) { LogicalOnlyChildren.Add(flyout); flyout.Disposed += FlyoutDisposed; flyout.Opened += FlyoutOpenChanged; flyout.Closed += FlyoutOpenChanged; }
        Changed();
    }
    private void FlyoutOpenChanged(object? sender, EventArgs e) { if (!IsDisposed) Changed(); }
    private void FlyoutDisposed(object? sender, EventArgs e) { if (ReferenceEquals(sender, Flyout)) Flyout = null; }
    public virtual bool TryHandleKeyGesture(KeyEventArgs args)
    {
        if (args.Handled || args.IsComposing || args.Key == Key.ImeProcessed || IsDisposed || !IsVisible ||
            !CanActivate || HotKey is not { } gesture || !gesture.Matches(args)) return false;
        if (!args.IsRepeat) OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        return true;
    }
    public virtual void OnClick(ClickEventArgs? e = null)
    {
        if (!CanActivate) return;
        DispatchClick(e, false);
    }
    /// <summary>Finish an activation accepted before a containing input session was closed.
    /// Closing visuals may remain mounted for a theme transition; recheck this action's own eligibility.</summary>
    protected void DispatchAcceptedClick(ClickEventArgs? e)
    { if (AcceptedActionEnabled) DispatchClick(e, true); }
    internal void DispatchMenuClick(ClickEventArgs? e, IDrawingElement? target)
    {
        if (Command is not IInputTargetCommand) { DispatchAcceptedClick(e); return; }
        if (IsDisposed || !IsVisible || !IsEnabled || IsLoading) return;
        DispatchClick(e, true, target);
    }
    private bool AcceptedActionEnabled => !IsDisposed && IsVisible && IsEnabled && !IsLoading && CommandEnabled;
    private void DispatchClick(ClickEventArgs? e, bool accepted, IDrawingElement? target = null)
    {
        using var update = DrawingUpdates.Begin(this);
        Click?.Invoke(this, e ?? new ClickEventArgs());
        if (Command is IInputTargetCommand routed)
        {
            if (IsDisposed || !IsEnabled || IsLoading) return;
            target ??= ResolveTarget();
            if (target is DrawingElement { IsFocused: false, Focusable: true } editor && !ReferenceEquals(editor, this))
                editor.Focus();
            if (CanExecuteAt(routed, ref target)) routed.Execute(CommandParameter, target, null);
            ((target as DrawingElement)?.VisualRoot as DrawingScene)?.RequeryCommands();
        }
        else if (Command is { } command && (accepted ? AcceptedActionEnabled : CanActivate)) command.Execute(CommandParameter);
        if (!IsDisposed && (accepted ? AcceptedActionEnabled : CanActivate)) Flyout?.ShowAt(this);
    }
    private void CommandChanged(object? sender, EventArgs e)
    {
        if (Command is IInputTargetCommand)
        {
            if (VisualRoot is DrawingScene scene) scene.RequeryCommands();
            else RefreshTargetCommand();
        }
        else if (!IsEnabledEffective) CancelInteraction(); else Changed();
    }
    private void SubscribeCommand(ICommand? command)
    {
        if (_subscribedCommand is IInputTargetCommand)
        {
            VisualRootChanged -= CommandRootChanged;
            (VisualRoot as DrawingScene)?.UnregisterCommandSource(this);
        }
        _commandSubscription?.Dispose(); _commandSubscription = null;
        _subscribedCommand = IsDisposed ? null : command;
        if (_subscribedCommand is IInputTargetCommand)
        {
            VisualRootChanged += CommandRootChanged;
            (VisualRoot as DrawingScene)?.RegisterCommandSource(this);
            RefreshTargetCommand();
        }
        if (_subscribedCommand != null) _commandSubscription = new WeakEventSubscription<ICommand, DrawingButton>(_subscribedCommand, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (button, sender, args) => button.CommandChanged(sender, args));
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        if (property == CommandParameterProperty) RefreshTargetCommand();
        if (!CanActivate) { Interaction.Cancel(); if (property != IsPressedProperty) SyncPressed(); }
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
    }
    public DrawingButton()
    {
        PointerPressed += (_, e) =>
        {
            if (CanActivate && PrimaryPress(e) && Interaction.Down(e.PointerId ?? 0, Inside(e)))
            {
                Focus(); Changed();
                if (ClickMode == ClickMode.Press && CanActivate) OnClick(new ClickEventArgs(timestamp: e.Timestamp));
            }
        };
        PointerMoved += (_, e) =>
        {
            // Foreign fingers must not change the active pointer's armed state.
            if (CanActivate && (Interaction.Owns(e.PointerId ?? 0) || (!Interaction.HasPointer && e.Device == PointerDeviceType.Mouse)))
            { Interaction.Move(Inside(e)); Changed(); }
        };
        PointerEntered += (_, e) => { if (CanActivate && (!Interaction.HasPointer || Interaction.Owns(e.PointerId ?? 0))) { Interaction.Move(true); Changed(); } };
        PointerExited += (_, e) => { if (!Interaction.HasPointer || Interaction.Owns(e.PointerId ?? 0)) { Interaction.Move(false); Changed(); } };
        PointerReleased += (_, e) =>
        {
            if (!PrimaryPress(e)) return;
            var activate = Interaction.Up(e.PointerId ?? 0, Inside(e));
            Changed();
            if (activate && CanActivate && ClickMode == ClickMode.Release) OnClick(new ClickEventArgs(timestamp: e.Timestamp));
        };
        PointerCancelled += (_, e) => { if (e.PointerId == null || Interaction.Owns(e.PointerId.Value)) CancelInteraction(); };
        LostFocus += (_, _) =>
        {
            if (Interaction.PointerId is int pointerId && HasSceneCapture(pointerId))
            { Interaction.CancelKey(); Changed(); }
            else CancelInteraction();
        };
        GotFocus += (_, _) => Changed();
    }
    /// <summary>Starts a keyboard activation (<see cref="DrawingButtonKeyActivation"/>). An immediate key activates now;
    /// a release key shows the pressed state and activates on release, or now with <see cref="ClickMode.Press"/>.</summary>
    internal bool BeginKeyActivation(KeyEventArgs e, bool immediate)
    {
        if (!IsFocused || !CanActivate) return false;
        var activate = Interaction.KeyDown(e.Key, e.IsRepeat, immediate);
        Changed();
        if (ClickMode == ClickMode.Press && !immediate && !e.IsRepeat) activate = true;
        if (activate && CanActivate) OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        if (!e.IsRepeat && IsFocused && CanActivate) OnKeyActivationStarted(e.Key, immediate || ClickMode == ClickMode.Press);
        return true;
    }
    internal bool EndKeyActivation(KeyEventArgs e)
    {
        var owned = IsFocused && CanActivate && Interaction.OwnsKey(e.Key);
        if (owned)
        {
            var activate = Interaction.KeyUp(e.Key);
            Changed();
            if (ClickMode == ClickMode.Press) activate = false;
            if (activate && CanActivate) OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        }
        OnKeyActivationEnded(e.Key);
        return owned;
    }
    /// <summary>A keyboard activation began with <paramref name="key"/>; <paramref name="alreadyActivated"/> when the
    /// button has already clicked on the key press (an immediate key, or <see cref="ClickMode.Press"/>).</summary>
    protected virtual void OnKeyActivationStarted(Key key, bool alreadyActivated) { }
    /// <summary>A key released after a keyboard activation key (called even if the activation was cancelled meanwhile).</summary>
    protected virtual void OnKeyActivationEnded(Key key) { }
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && !e.IsComposing && IsFocused && CanActivate && Flyout is { IsDisposed: false } flyout &&
            (e.Key is Key.Down or Key.Up) && (e.Modifiers == ModifierKeys.None || e.Modifiers == ModifierKeys.Alt))
        {
            if (!e.IsRepeat && flyout.ShowAt(this) && flyout is DrawingContextMenu menu) DrawingMenuNavigation.FocusEdge(menu.Items, e.Key == Key.Up);
            e.Handled = true; return;
        }
        base.OnKeyDown(e);
    }
    private bool Inside(PointerEventArgs e) => !e.IsOutsidePointerTarget && e.X.HasValue && e.Y.HasValue &&
        new Rect(0, 0, LayoutRect.Width, LayoutRect.Height).Contains(e.X.Value, e.Y.Value);
    private bool HasSceneCapture(int pointerId)
    {
        for (IDrawingElement? element = this; element != null; element = element.VisualParent)
            if (element is IDrawingScene scene)
            {
                for (var captured = scene.GetCapturedElement(pointerId); captured is not null; captured = captured.VisualParent)
                    if (ReferenceEquals(captured, this)) return true;
                return false;
            }
        return false;
    }
    private static bool PrimaryPress(PointerEventArgs e) => e.Button == MouseButton.Left ||
        (e.Device != PointerDeviceType.Mouse && e.Button == MouseButton.None);
    private void Changed() { SyncPressed(); InvalidateVisual(); }
    private void SyncPressed()
    { if (!IsDisposed && GetValue(IsPressedProperty) != Interaction.Pressed) SetValue(IsPressedKey, Interaction.Pressed); }
    protected internal void CancelInteraction() { Interaction.Cancel(); Changed(); }
    protected override void OnEffectiveInputStateChanged()
    {
        if (!CanActivate) { Interaction.Cancel(); SyncPressed(); }
        base.OnEffectiveInputStateChanged();
    }
    protected override void OnDispose()
    {
        if (Flyout is { } flyout) { flyout.Close(false); flyout.Disposed -= FlyoutDisposed; flyout.Opened -= FlyoutOpenChanged; flyout.Closed -= FlyoutOpenChanged; }
        SubscribeCommand(null);
        Interaction.Cancel();
        _defaultCancelScene?.UnregisterDefaultCancelButton(this); _defaultCancelScene = null;
        base.OnDispose();
    }
}

/// <summary>Keyboard activation of a button. Defaults: Space presses and activates on release (on press with
/// <see cref="ClickMode.Press"/>), Enter activates on press. Change the gestures, or remove the interaction from
/// <see cref="DrawingElement.Interactions"/> to turn keyboard activation off.</summary>
public sealed class DrawingButtonKeyActivation : Interaction<DrawingInteractionContext>
{
    /// <summary>Keys that show the pressed state and activate on release, with any modifiers (Shift+Space activates a
    /// sortable header as an additional sort key).</summary>
    public IList<Key> ReleaseKeys { get; } = new List<Key> { Key.Space };
    /// <summary>Keys that activate on press, with any modifiers.</summary>
    public IList<Key> ImmediateKeys { get; } = new List<Key> { Key.Return };
    protected internal override bool OwnsPointerAfterPress => false;
    protected internal override bool OnKey(DrawingInteractionContext context, KeyEventArgs input)
    {
        if (input.IsComposing || context.Element is not DrawingButton button) return false;
        if (ImmediateKeys.Contains(input.Key)) return button.BeginKeyActivation(input, true);
        if (ReleaseKeys.Contains(input.Key)) return button.BeginKeyActivation(input, false);
        return false;
    }
    protected internal override bool OnKeyUp(DrawingInteractionContext context, KeyEventArgs input)
        => context.Element is DrawingButton button && button.EndKeyActivation(input);
}
