using System.Collections;
using System.ComponentModel;

namespace MicroSugar.Mxui.Data;

public enum DataValidationErrorKind { Model, Conversion, SourceWrite, Custom }
public sealed class DataValidationError(string message, DataValidationErrorKind kind = DataValidationErrorKind.Custom)
{
    public string Message { get; } = message ?? throw new ArgumentNullException(nameof(message));
    public DataValidationErrorKind Kind { get; } = kind;
    public override string ToString() => Message;
}
public interface IDataValidationHost
{
    bool HasValidationErrors { get; }
    IReadOnlyList<DataValidationError> ValidationErrors { get; }
    string? ValidationMessage { get; }
    event EventHandler? ValidationErrorsChanged;
}
/// <summary>Reflection-free model validation; owns only its own error contribution and subscription.</summary>
public sealed class DataValidationObserver : IDisposable
{
    readonly BindableObject _target;
    readonly BindableProperty _property;
    readonly object _token = new();
    readonly Action<Action> _dispatch;
    object? _source;
    string? _name;
    long _version;
    bool _disposed, _refreshing, _dirty;
    SourceSubscription? _subscription;
    // Protocol availability is immutable for an object's runtime type. This is
    // not a cache of errors or pending state; replacement sources are rechecked.
    internal static bool CanObserve(object? source)
        => source is INotifyDataErrorInfo or IDataErrorInfo or IDataValidationPendingHost;

    private sealed class SourceSubscription(DataValidationObserver owner, object source) : IDisposable
    {
        readonly WeakReference<DataValidationObserver> _owner = new(owner);
        bool _disposed, _errors, _pending;
        internal void Subscribe()
        {
            if (_disposed) return;
            if (source is INotifyDataErrorInfo errors)
            {
                _errors = true; errors.ErrorsChanged += ErrorsChanged;
                if (_disposed) errors.ErrorsChanged -= ErrorsChanged;
            }
            if (!_disposed && source is IDataValidationPendingHost pending)
            {
                _pending = true; pending.ValidationStateChanged += StateChanged;
                if (_disposed) pending.ValidationStateChanged -= StateChanged;
            }
        }
        void ErrorsChanged(object? sender, DataErrorsChangedEventArgs args)
        { if (_owner.TryGetTarget(out var target)) { if (!_disposed && ReferenceEquals(target._subscription, this)) target.ErrorsChanged(sender, args); } else Dispose(); }
        void StateChanged(object? sender, EventArgs args)
        { if (_owner.TryGetTarget(out var target)) { if (!_disposed && ReferenceEquals(target._subscription, this)) target.StateChanged(sender, args); } else Dispose(); }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            try { if (_errors && source is INotifyDataErrorInfo errors) errors.ErrorsChanged -= ErrorsChanged; }
            finally { if (_pending && source is IDataValidationPendingHost pending) pending.ValidationStateChanged -= StateChanged; }
        }
    }
    public DataValidationObserver(BindableObject target, BindableProperty property, Action<Action>? dispatch = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _property = property ?? throw new ArgumentNullException(nameof(property)); property.ValidateOwner(target);
        _dispatch = dispatch ?? (action =>
        { var d = MxuiApplication.SharedApplication?.Dispatcher; if (d?.IsInvokeRequired == true) d.Invoke(action); else action(); });
    }
    public void Observe(object? source, string? propertyName)
    {
        if (_disposed) return;
        if (!ReferenceEquals(source, _source) || _name != propertyName ||
            _subscription is null && source is (INotifyDataErrorInfo or IDataValidationPendingHost))
        {
            var changedSource = !ReferenceEquals(source, _source);
            _source = source; _name = propertyName; var version = ++_version;
            if (changedSource)
            {
                var previous = _subscription; _subscription = null;
                previous?.Dispose();
                if (_disposed || version != _version) return;
            }
            if (_subscription is null && source is (INotifyDataErrorInfo or IDataValidationPendingHost))
            {
                var current = _subscription = new SourceSubscription(this, source);
                try { current.Subscribe(); }
                catch
                {
                    if (ReferenceEquals(_subscription, current)) _subscription = null;
                    current.Dispose(); throw;
                }
            }
            if (_disposed || version != _version) return;
        }
        Refresh();
    }
    void ErrorsChanged(object? sender, DataErrorsChangedEventArgs args)
    {
        if (!ReferenceEquals(sender, _source) || !string.IsNullOrEmpty(args.PropertyName) && args.PropertyName != _name) return;
        var version = _version;
        _dispatch(() => { if (!_disposed && version == _version) Refresh(); });
    }
    void StateChanged(object? sender, EventArgs args)
    {
        if (!ReferenceEquals(sender, _source)) return;
        var version = _version;
        _dispatch(() => { if (!_disposed && version == _version) Refresh(); });
    }
    public void Refresh()
    {
        if (_disposed) return;
        if (_refreshing) { _dirty = true; return; }
        _refreshing = true;
        try
        {
            var passes = 0;
            do
            {
                _dirty = false;
                var version = _version; var source = _source; var name = _name;
                var errors = ReadErrors(source, name);
                if (_disposed) break;
                if (!_disposed && version == _version && !_dirty)
                {
                    var pending = (source as IDataValidationPendingHost)?.IsValidationPending == true;
                    if (!_disposed && version == _version && !_dirty)
                    {
                        _target.SetValidationErrors(_property, _token, errors);
                        if (!_disposed && version == _version && !_dirty) _target.SetValidationPending(_token, pending);
                    }
                }
                if (!_disposed && version != _version) _dirty = true;
                if (++passes > 16 && _dirty && !_disposed)
                    throw new InvalidOperationException("Model validation did not settle after 16 passes.");
            } while (_dirty && !_disposed);
        }
        finally { _refreshing = false; }
    }
    public static IReadOnlyList<DataValidationError> ReadErrors(object? source, string? name)
    {
        if (source is not (INotifyDataErrorInfo or IDataErrorInfo)) return Array.Empty<DataValidationError>();
        List<DataValidationError>? errors = null;
        void Add(IEnumerable? values)
        {
            if (values is null or Array { Length: 0 }) return;
            if (values is string text) { AddMessage(text); return; }
            foreach (var value in values) if (value is not null) AddMessage(value.ToString());
        }
        void AddMessage(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            if (errors is not null)
                foreach (var error in errors) if (error.Message == text) return;
            (errors ??= new()).Add(new(text!, DataValidationErrorKind.Model));
        }
        try
        {
            if (source is INotifyDataErrorInfo notifying)
            { Add(notifying.GetErrors(name)); if (!string.IsNullOrEmpty(name)) Add(notifying.GetErrors(null)); }
            else if (source is IDataErrorInfo synchronous)
            { if (!string.IsNullOrEmpty(name)) AddMessage(synchronous[name!]); AddMessage(synchronous.Error); }
        }
        catch (Exception error) { (errors ??= new()).Add(new(error.Message, DataValidationErrorKind.Model)); }
        return errors is null ? Array.Empty<DataValidationError>() : errors.AsReadOnly();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; ++_version;
        var subscription = _subscription; _subscription = null; _source = null; _name = null;
        try { subscription?.Dispose(); }
        finally
        {
            try { _target.ClearValidationErrors(_property, _token); }
            finally { _target.SetValidationPending(_token, false); }
        }
    }
}
