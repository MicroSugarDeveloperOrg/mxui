namespace MicroSugar.Mxui.Data;

/// <summary>A per-target value factory shared by native and drawing property consumers.</summary>
public interface IBindableValueFactory
{
    object? Evaluate(BindableObject target, BindableProperty property);
}

/// <summary>An immutable, target-independent declaration that may be retained with its value contribution.</summary>
public interface IBindableValueDeclaration : IBindableValueFactory { }

/// <summary>Optional typed storage for a factory whose used value depends on layout constraints.</summary>
public interface IBindableValuePropertyMapper
{
    BindableProperty MapProperty(BindableObject target, BindableProperty requestedProperty);
}

/// <summary>A value stream. An unset publication withdraws only this stream's contribution.
/// Implementations must clean up partial subscriptions if Subscribe throws.</summary>
public interface IBindableValueSource
{
    IDisposable Subscribe(Action<bool, object?> publish);
}

/// <summary>Applies factory values without reflection or a dependency on any XAML library.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class BindableValueSubscription : IDisposable
{
    internal IBindableValueFactory? Factory { get; private set; }
    private readonly BindableObject _target;
    private readonly BindableProperty _property;
    private readonly BindableValuePriority _priority;
    private BindableValuePublication? _publication;
    private IDisposable? _subscription;
    private object? _value;
    private bool _hasValue, _disposed;
    private long _order;

    private BindableValueSubscription(BindableObject target, BindableProperty property,
        BindableValuePriority priority, long order)
    { _target = target; _property = property; _priority = priority; _order = order; }

    public static BindableValueSubscription Attach(BindableObject target, BindableProperty property,
        IBindableValueFactory factory, BindableValuePriority priority, long order = 0)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        if (factory is IBindableValuePropertyMapper mapper) property = mapper.MapProperty(target, property);
        if (priority is not (BindableValuePriority.Style or BindableValuePriority.StyleTrigger or
            BindableValuePriority.Theme or BindableValuePriority.ThemeTrigger or BindableValuePriority.Template))
            throw new ArgumentOutOfRangeException(nameof(priority));
        property.ValidateOwner(target);
        if (property.IsReadOnly) throw new ArgumentException("A factory cannot set a read-only property.", nameof(property));
        var lease = new BindableValueSubscription(target, property, priority, order) { Factory = factory is IBindableValueDeclaration ? factory : null };
        try
        {
            var result = factory.Evaluate(target, property);
            if (result is BindingBase)
                throw new InvalidOperationException("BindingBase results require a local property; use IBindableValueSource for style/template values.");
            if (result is IBindableValueSource source)
            {
                lease._publication = new(target, property, lease.Apply);
                var subscription = source.Subscribe(lease.Publish) ?? throw new InvalidOperationException("A value source must return a subscription lease.");
                if (lease._disposed) subscription.Dispose(); else lease._subscription = subscription;
            }
            else lease.Publish(true, result);
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    internal static void ValidateValue(BindableProperty property, object? value)
    {
        if (value is null ? property.PropertyType.IsValueType && Nullable.GetUnderlyingType(property.PropertyType) is null :
            !property.PropertyType.IsInstanceOfType(value))
            throw new ArgumentException($"Factory value does not match '{property.Name}' ({property.PropertyType}).", nameof(value));
    }

    private void Publish(bool hasValue, object? value)
    {
        if (_disposed) return;
        if (hasValue) ValidateValue(_property, value);
        _hasValue = hasValue; _value = value;
        if (_publication is not null) _publication.Publish(hasValue, value); else Apply(hasValue, value);
    }

    private void Apply(bool hasValue, object? value)
    {
        if (hasValue) _target.SetValueFromProvider(_property, value, _priority, this, _order);
        else _target.ClearValueFromProvider(_property, this);
    }

    public void UpdateOrder(long order)
    {
        if (_disposed || order == _order) return;
        _order = order;
        if (_hasValue)
        { if (_publication is not null) _publication.Publish(true, _value); else Apply(true, _value); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _publication?.Dispose(); _publication = null;
        try { _subscription?.Dispose(); }
        finally { _subscription = null; _target.ClearValueFromProvider(_property, this); _value = null; Factory = null; }
    }

    public static void ApplyLocal(BindableObject target, BindableProperty property, IBindableValueFactory factory)
    {
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (property is null) throw new ArgumentNullException(nameof(property));
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        if (factory is IBindableValuePropertyMapper mapper) property = mapper.MapProperty(target, property);
        property.ValidateOwner(target);
        if (property.IsReadOnly) throw new ArgumentException("A factory cannot set a read-only property.", nameof(property));
        if (target is DrawControls.DrawingDataGridColumn { DataGrid: not null } column)
            column.SetMarkupValue(property, factory);
        else if (target is Input.InputBinding inputBinding && inputBinding.DrawingOwner?.TryGetTarget(out var inputOwner) == true)
            inputOwner.BindInputBindingValue(inputBinding, property, factory);
        else
            ApplyLocalValue(target, property, factory);
    }

    internal static BindingBase? ApplyLocalValue(BindableObject target, BindableProperty property, IBindableValueFactory factory)
    {
        var result = factory.Evaluate(target, property);
        if (result is BindingBase binding)
        {
            target.SetBinding(property, binding);
            return binding;
        }
        if (result is IBindableValueSource source)
        {
            var expression = new SourceBinding(source);
            try { expression.Prepare(property); target.SetBinding(property, expression); }
            catch { expression.Dispose(); throw; }
            return expression;
        }
        ValidateValue(property, result);
        target.SetValue(property, result);
        return null;
    }

    internal static BindingBase FromSource(IBindableValueSource source) => new SourceBinding(source);

    private sealed class SourceBinding(IBindableValueSource source) : BindingBase
    {
        private IDisposable? _subscription;
        private BindableObject? _target;
        private BindableProperty? _property;
        private BindableValuePublication? _publication;
        private bool _hasValue, _published;
        private object? _value;
        private bool _disposed;
        internal void Prepare(BindableProperty property)
        {
            _property = property;
            var subscription = source.Subscribe((hasValue, value) =>
            {
                if (_disposed) return;
                if (hasValue) ValidateValue(property, value);
                _published = true; _hasValue = hasValue; _value = value;
                Publish();
            }) ?? throw new InvalidOperationException("A value source must return a subscription lease.");
            if (_disposed) subscription.Dispose(); else _subscription = subscription;
        }
        private void Publish()
        {
            if (_disposed || _target is null || _property is null || !_published) return;
            _publication?.Publish(_hasValue, _value);
        }
        internal override void ValidateTarget(BindableObject target, BindableProperty property)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SourceBinding));
            property.ValidateOwner(target);
            if (property.IsReadOnly) throw new ArgumentException("A value stream cannot bind a read-only property.", nameof(property));
        }
        internal override void Attach(BindableObject target, BindableProperty property)
        {
            ValidateTarget(target, property);
            if (_subscription is null) Prepare(property);
            if (_disposed) throw new ObjectDisposedException(nameof(SourceBinding));
            _target = target; _property = property;
            _publication ??= new(target, property, (hasValue, value) =>
            {
                if (_disposed) return;
                if (hasValue) target.SetValueFromBinding(property, value, this);
                else target.ResetValueFromBinding(property, this);
            });
            Publish();
        }
        public override void Dispose()
        {
            if (_disposed) return;
            if (_target is not null && _property is not null && _target.ReleaseBinding(_property, this)) return;
            _disposed = true;
            _publication?.Dispose(); _publication = null;
            try { _subscription?.Dispose(); }
            finally { _subscription = null; _target = null; _property = null; _value = null; }
        }
    }
}

// The property store intentionally rejects writes while its callbacks are running.
// A live value source instead retains the latest publication and retries after that
// write completes. Both local bindings and style/template contributors use this gate.
internal sealed class BindableValuePublication : IDisposable
{
    private readonly BindableObject _target;
    private readonly BindableProperty _property;
    private readonly Action<bool, object?> _apply;
    private bool _disposed, _publishing, _pending, _hasValue;
    private object? _value;
    internal BindableValuePublication(BindableObject target, BindableProperty property, Action<bool, object?> apply)
    {
        _target = target; _property = property; _apply = apply;
        target.BindableValueWriteCompleted += Written;
    }
    internal void Publish(bool hasValue, object? value)
    {
        if (_disposed) return;
        _pending = true; _hasValue = hasValue; _value = value; Drain();
    }
    private void Written(BindableProperty property) { if (ReferenceEquals(property, _property)) Drain(); }
    private void Drain()
    {
        if (_disposed || _publishing || _target.IsPropertySetting(_property)) return;
        _publishing = true;
        try
        {
            var remaining = 32;
            while (_pending && !_disposed && !_target.IsPropertySetting(_property))
            {
                if (--remaining < 0)
                {
                    _pending = false; _value = null;
                    throw new InvalidOperationException("Value source publications did not converge after 32 updates.");
                }
                var hasValue = _hasValue; var value = _value; _pending = false; _value = null;
                _apply(hasValue, value);
            }
        }
        finally { _publishing = false; }
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; _pending = false; _value = null;
        _target.BindableValueWriteCompleted -= Written;
    }
}
