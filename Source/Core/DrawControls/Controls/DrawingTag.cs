using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed class DrawingTagClosingEventArgs : EventArgs { public bool Cancel { get; set; } }

/// <summary>Lookless label with optional independent close and binary selection actions.</summary>
[DrawingTemplateContract]
public class DrawingTag : DrawingToggleButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingTag);
    /// <summary>Closes the focused tag. Default gestures: Delete and Backspace (<see cref="InputDefaults"/>);
    /// an application <see cref="CommandBinding"/> on the tag runs before the tag's own implementation.</summary>
    public static readonly RoutedCommand CloseTagCommand = new("CloseTag", typeof(DrawingTag));
    static DrawingTag()
    {
        FocusableProperty.OverrideMetadata<DrawingTag, bool>(true, coerceValue: static (tag, value) => value && (tag.IsClosable || tag.IsCheckable));
        CommandManager.RegisterClassCommandBinding(typeof(DrawingTag), new CommandBinding(CloseTagCommand,
            static (_, e) => ((DrawingTag)e.Source).Close(),
            // Only the focused tag itself: a key from an element inside the tag is not a request to close it.
            static (_, e) => e.CanExecute = ReferenceEquals(e.Source, e.Target) && ((DrawingTag)e.Source).CanClose));
        InputDefaults.Register(typeof(DrawingTag), static () => new InputBinding[]
        {
            new KeyBinding { Gesture = new KeyGesture(Key.Delete), Command = CloseTagCommand },
            new KeyBinding { Gesture = new KeyGesture(Key.Back), Command = CloseTagCommand },
        });
    }
    public static readonly BindableProperty<DrawingTag, bool> IsClosableProperty = BindableProperty<DrawingTag, bool>.Create(nameof(IsClosable), false,
        propertyChanged: static (tag, _, _) => tag.RefreshActions(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTag, bool> IsCheckableProperty = BindableProperty<DrawingTag, bool>.Create(nameof(IsCheckable), false,
        propertyChanged: static (tag, _, _) => tag.RefreshActions(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTag, bool> IsClosedProperty = BindableProperty<DrawingTag, bool>.Create(nameof(IsClosed), false,
        propertyChanged: static (tag, _, _) => tag.RefreshActions(), defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTag, ICommand?> CloseCommandProperty = BindableProperty<DrawingTag, ICommand?>.Create(nameof(CloseCommand), null,
        propertyChanged: static (tag, _, command) => tag.ObserveCloseCommand(command));
    public static readonly BindableProperty<DrawingTag, object?> CloseCommandParameterProperty = BindableProperty<DrawingTag, object?>.Create(nameof(CloseCommandParameter), null,
        propertyChanged: static (tag, _, _) => tag.RefreshActions());
    public bool IsClosable { get => GetValue(IsClosableProperty); set => SetValue(IsClosableProperty, value); }
    public bool IsCheckable { get => GetValue(IsCheckableProperty); set => SetValue(IsCheckableProperty, value); }
    public bool IsClosed { get => GetValue(IsClosedProperty); set => SetValue(IsClosedProperty, value); }
    public ICommand? CloseCommand { get => GetValue(CloseCommandProperty); set => SetValue(CloseCommandProperty, value); }
    public object? CloseCommandParameter { get => GetValue(CloseCommandParameterProperty); set => SetValue(CloseCommandParameterProperty, value); }
    public override bool OwnsPointerInput => IsCheckable || Command is not null;
    public override bool IsEnabledEffective => !IsClosed && base.IsEnabledEffective;
    public override bool IsInputEnabled => !IsClosed && base.IsInputEnabled;
    public bool CanClose => !IsDisposed && IsInputEnabled && IsClosable && (CloseCommand?.CanExecute(CloseCommandParameter) ?? true);
    private Command? _closeAction;
    private IDisposable? _closeSubscription;
    public ICommand CloseAction => _closeAction ??= new Command(() => Close(), () => CanClose);
    public event EventHandler<DrawingTagClosingEventArgs>? Closing;
    public event EventHandler? Closed;
    public bool Close()
    {
        if (!CanClose) return false;
        var args = new DrawingTagClosingEventArgs(); Closing?.Invoke(this, args);
        if (args.Cancel || !CanClose) return false;
        var command = CloseCommand; var parameter = CloseCommandParameter;
        IsClosed = true;
        if (!IsClosed || IsDisposed) return false;
        command?.Execute(parameter); Closed?.Invoke(this, EventArgs.Empty); return true;
    }
    protected override void Toggle() { if (IsCheckable) IsChecked = IsChecked != true; }
    public override DrawingSemanticRole SemanticRole => IsCheckable ? DrawingSemanticRole.ToggleButton : DrawingSemanticRole.Button;
    private void ObserveCloseCommand(ICommand? command)
    {
        _closeSubscription?.Dispose(); _closeSubscription = null;
        if (command is not null) _closeSubscription = new WeakEventSubscription<ICommand, DrawingTag>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (tag, _, _) => tag.RefreshActions());
        RefreshActions();
    }
    private void RefreshActions()
    { ReCoerceValue(FocusableProperty); _closeAction?.RaiseCanExecuteChanged(); RaisePropertyChanged(nameof(CanClose)); InvalidateVisual(); }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); RefreshActions(); }
    protected override void OnDispose() { _closeSubscription?.Dispose(); _closeSubscription = null; Closing = null; Closed = null; base.OnDispose(); }
}
