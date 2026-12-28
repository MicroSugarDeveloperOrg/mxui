using System.Windows.Input;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public enum AlertStatus { Info, Success, Warning, Error }
public sealed class DrawingAlertClosingEventArgs : EventArgs { public bool Cancel { get; set; } }

/// <summary>Lookless inline feedback with a bindable close state and command. Header is the
/// title, Content the description, Cover a custom icon and HeaderExtra application actions.</summary>
public class DrawingAlert : DrawingHeaderContentControl
{
    public static readonly BindableProperty<DrawingAlert, AlertStatus> StatusProperty = BindableProperty<DrawingAlert, AlertStatus>.Create(nameof(Status), AlertStatus.Info,
        validateValue: static (_, value) => value is >= AlertStatus.Info and <= AlertStatus.Error, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingAlert, bool> IsClosableProperty = BindableProperty<DrawingAlert, bool>.Create(nameof(IsClosable), false,
        propertyChanged: static (owner, _, _) => owner.RefreshClose(), options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingAlert, bool> IsClosedProperty = BindableProperty<DrawingAlert, bool>.Create(nameof(IsClosed), false,
        propertyChanged: static (owner, _, _) => owner.RefreshClose(), defaultBindingMode: BindingMode.TwoWay, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingAlert, ICommand?> CloseCommandProperty = BindableProperty<DrawingAlert, ICommand?>.Create(nameof(CloseCommand), null,
        propertyChanged: static (owner, _, value) => owner.ObserveClose(value));
    public static readonly BindableProperty<DrawingAlert, object?> CloseCommandParameterProperty = BindableProperty<DrawingAlert, object?>.Create(nameof(CloseCommandParameter), null,
        propertyChanged: static (owner, _, _) => owner.RefreshClose());
    public AlertStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public bool IsClosable { get => GetValue(IsClosableProperty); set => SetValue(IsClosableProperty, value); }
    public bool IsClosed { get => GetValue(IsClosedProperty); set => SetValue(IsClosedProperty, value); }
    public ICommand? CloseCommand { get => GetValue(CloseCommandProperty); set => SetValue(CloseCommandProperty, value); }
    public object? CloseCommandParameter { get => GetValue(CloseCommandParameterProperty); set => SetValue(CloseCommandParameterProperty, value); }
    public bool CanClose => !IsDisposed && IsInputEnabled && IsClosable && !IsClosed && (CloseCommand?.CanExecute(CloseCommandParameter) ?? true);
    public override bool IsInputEnabled => !IsClosed && base.IsInputEnabled;
    public ICommand CloseAction => _closeAction ??= new Command(() => Close(), () => CanClose);
    public event EventHandler<DrawingAlertClosingEventArgs>? Closing;
    public event EventHandler? Closed;
    private Command? _closeAction;
    private IDisposable? _closeSubscription;
    public bool Close()
    {
        if (!CanClose) return false;
        var args = new DrawingAlertClosingEventArgs(); Closing?.Invoke(this, args);
        if (args.Cancel || !CanClose) return false;
        var command = CloseCommand; var parameter = CloseCommandParameter;
        IsClosed = true;
        if (!IsClosed || IsDisposed) return false;
        command?.Execute(parameter); Closed?.Invoke(this, EventArgs.Empty); return true;
    }
    private void RefreshClose() { _closeAction?.RaiseCanExecuteChanged(); RaisePropertyChanged(nameof(CanClose)); InvalidateVisual(); }
    private void ObserveClose(ICommand? command)
    {
        _closeSubscription?.Dispose(); _closeSubscription = null;
        if (command is not null) _closeSubscription = new WeakEventSubscription<ICommand, DrawingAlert>(command, this,
            static (source, handler) => source.CanExecuteChanged += handler, static (source, handler) => source.CanExecuteChanged -= handler,
            static (owner, _, _) => owner.RefreshClose());
        RefreshClose();
    }
    protected override void OnEffectiveInputStateChanged() { base.OnEffectiveInputStateChanged(); RefreshClose(); }
    protected override void OnDispose() { _closeSubscription?.Dispose(); _closeSubscription = null; Closing = null; Closed = null; base.OnDispose(); }
}
