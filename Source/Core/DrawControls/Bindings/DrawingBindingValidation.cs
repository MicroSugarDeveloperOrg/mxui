using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;

/// <summary>Validation follows the terminal path object; unloading suspends error subscriptions, not the binding.</summary>
internal sealed class DrawingBindingValidation : IDisposable
{
    readonly DrawingElement _target;
    readonly BindableObject _valueTarget;
    readonly BindableProperty _property;
    DataValidationObserver? _observer;
    object? _source;
    string? _name;
    bool _suspended, _disposed;
    internal DrawingBindingValidation(DrawingElement target, BindableProperty property, BindableObject? valueTarget = null)
    { _target = target; _valueTarget = valueTarget ?? target; _property = property; target.VisualRootChanged += RootChanged; }
    internal void Observe(object? source, string? name)
    {
        if (_disposed) return;
        _source = source; _name = name;
        if (_suspended) return;
        if (!DataValidationObserver.CanObserve(source)) { ReleaseObserver(); return; }
        using var timing = Rendering.RenderPerformanceDiagnostics.Begin("Validation.Binding.Observe", nameof(DrawingBindingValidation));
        if (_observer is null)
        {
            using var storageTiming = Rendering.RenderPerformanceDiagnostics.Begin("Validation.Binding.Observer", nameof(DrawingBindingValidation));
            _observer = new(_valueTarget, _property);
        }
        if (!_disposed && !_suspended && ReferenceEquals(_source, source) && _name == name)
            _observer?.Observe(source, name);
    }
    void RootChanged(object? sender, DrawingRootChangedEventArgs args)
    {
        _suspended = args.NewRoot is null;
        if (_suspended) ReleaseObserver();
        else Observe(_source, _name);
    }
    void ReleaseObserver()
    { var observer = _observer; _observer = null; observer?.Dispose(); }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        _target.VisualRootChanged -= RootChanged; _source = null; _name = null; ReleaseObserver();
    }
}
