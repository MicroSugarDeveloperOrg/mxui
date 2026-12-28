namespace MicroSugar.Mxui.Data;

/// <summary>Form-level aggregate of borrowed validation hosts. Dispose releases subscriptions, never the fields.</summary>
public sealed partial class DataValidationGroup : IAsyncDataValidationHost, IDisposable
{
    readonly List<HostSubscription> _hosts = new();
    readonly List<(BindableObject Field, BindableProperty Property)> _valueFields = new();
    bool _disposed;
    public bool HasValidationErrors => ValidationErrors.Count != 0;
    public IReadOnlyList<DataValidationError> ValidationErrors { get; private set; } = Array.Empty<DataValidationError>();
    public string? ValidationMessage { get; private set; }
    public event EventHandler? ValidationErrorsChanged;
    /// <summary>Track an editor's value as well as its errors. Valid-to-valid edits
    /// invalidate an in-flight submission without watching unrelated layout properties.</summary>
    public void Add(BindableObject field, BindableProperty valueProperty)
    {
        if (field is null) throw new ArgumentNullException(nameof(field));
        if (valueProperty is null) throw new ArgumentNullException(nameof(valueProperty));
        valueProperty.ValidateOwner(field);
        Add((IDataValidationHost)field);
        if (_disposed || FindHost((IDataValidationHost)field) < 0) return;
        var tracked = false;
        foreach (var entry in _valueFields)
        {
            if (!ReferenceEquals(entry.Field, field)) continue;
            if (ReferenceEquals(entry.Property, valueProperty)) return;
            tracked = true;
        }
        _valueFields.Add((field, valueProperty));
        if (!tracked) field.PropertyChanged += ValueChanged;
    }
    void ValueChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        foreach (var entry in _valueFields)
            if (ReferenceEquals(entry.Field, sender) &&
                (string.IsNullOrEmpty(args.PropertyName) || entry.Property.Name == args.PropertyName))
            { Changed(sender, EventArgs.Empty); return; }
    }
    int FindHost(IDataValidationHost host)
    {
        for (var i = 0; i < _hosts.Count; i++)
            if (ReferenceEquals(_hosts[i].Host, host)) return i;
        return -1;
    }
    public void Add(IDataValidationHost host)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DataValidationGroup));
        if (host is null) throw new ArgumentNullException(nameof(host));
        if (ReferenceEquals(host, this)) throw new ArgumentException("A form cannot aggregate itself.", nameof(host));
        if (FindHost(host) >= 0) return;
        var subscription = new HostSubscription(this, host);
        _hosts.Add(subscription); ++_membershipVersion;
        try { subscription.Subscribe(); }
        catch
        {
            if (_hosts.Remove(subscription))
            {
                ++_membershipVersion;
                try { subscription.Dispose(); } finally { Changed(this, EventArgs.Empty); }
            }
            else subscription.Dispose();
            throw;
        }
        if (!_disposed && _hosts.Contains(subscription)) Changed(this, EventArgs.Empty);
    }
    public void Remove(IDataValidationHost host)
    {
        var index = FindHost(host);
        if (index < 0) return;
        var subscription = _hosts[index];
        _hosts.RemoveAt(index); ++_membershipVersion;
        if (host is BindableObject field)
        {
            for (var i = _valueFields.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_valueFields[i].Field, field)) _valueFields.RemoveAt(i);
            field.PropertyChanged -= ValueChanged;
        }
        try { subscription.Dispose(); } finally { Changed(this, EventArgs.Empty); }
    }
    void Changed(object? sender, EventArgs args)
    {
        if (_disposed) return;
        ++ValidationVersion; ++_pendingStateNotifications; _aggregateDirty = true;
        WakeValidationWaiters();
        if (_refreshing)
        { _activeSubmit?.Cancel(); return; }
        _refreshing = true;
        try
        {
            _activeSubmit?.Cancel();
            DrainChanges();
        }
        finally { _refreshing = false; ClearAggregateWork(); }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true;
        ++ValidationVersion; ++_membershipVersion;
        var subscriptions = _hosts.ToArray(); _hosts.Clear();
        // Publish ownership removal before external cancellation/event accessors reenter.
        foreach (var entry in _valueFields) entry.Field.PropertyChanged -= ValueChanged;
        _valueFields.Clear(); _aggregateDirty = false; _pendingStateNotifications = 0;
        try { _lifetime.Cancel(); _activeSubmit?.Cancel(); }
        finally
        {
            WakeValidationWaiters();
            try
            {
                Exception? failure = null;
                foreach (var subscription in subscriptions)
                    try { subscription.Dispose(); } catch (Exception error) { failure ??= error; }
                if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
            finally
            {
                ClearAggregateWork();
                _aggregateWork = null; _seenErrors = null;
                try { PublishEmptyErrors(); }
                finally { ValidationErrorsChanged = null; ValidationStateChanged = null; _lifetime.Dispose(); }
            }
        }
    }

    sealed class HostSubscription(DataValidationGroup owner, IDataValidationHost host) : IDisposable
    {
        internal readonly IDataValidationHost Host = host;
        bool _disposed, _errors, _state;
        internal void Subscribe()
        {
            _errors = true; Host.ValidationErrorsChanged += Notify;
            if (_disposed) { Host.ValidationErrorsChanged -= Notify; return; }
            if (Host is IDataValidationPendingHost pending)
            {
                _state = true; pending.ValidationStateChanged += Notify;
                if (_disposed) pending.ValidationStateChanged -= Notify;
            }
        }
        void Notify(object? sender, EventArgs args)
        { if (!_disposed && !owner._disposed) owner.Changed(sender, args); }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            try { if (_errors) Host.ValidationErrorsChanged -= Notify; }
            finally { if (_state && Host is IDataValidationPendingHost pending) pending.ValidationStateChanged -= Notify; }
        }
    }
}
