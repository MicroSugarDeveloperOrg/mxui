using System.Runtime.ExceptionServices;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class BindableObject
{
    private BindableObject? _observedInheritanceParent;
    private Dictionary<BindableProperty, object?>? _inheritedValues;
    // Most framework inheritance slots fit in one bounded array. Arbitrary
    // property equality and later registrations keep the dictionary path.
    private object?[]? _fastInheritedValues;
    private ulong _knownInheritedValues;
    private bool TryReadInheritedValue(BindableProperty property, out object? value)
    {
        var index = property.InheritanceStorageIndex;
        if (index >= 0)
        {
            if ((_knownInheritedValues & (1UL << index)) != 0)
            { value = _fastInheritedValues![index]; return true; }
            value = null; return false;
        }
        if (_inheritedValues is not null) return _inheritedValues.TryGetValue(property, out value);
        value = null; return false;
    }
    private void StoreInheritedValue(BindableProperty property, object? value)
    {
        var index = property.InheritanceStorageIndex;
        if (index >= 0)
        {
            (_fastInheritedValues ??= new object?[BindableProperty.InheritedValueStorageCapacity])[index] = value;
            _knownInheritedValues |= 1UL << index;
        }
        else (_inheritedValues ??= new())[property] = value;
    }
    private BindableProperty[]? _preparedInheritanceProperties;
    private Action<BindableProperty>? _inheritanceInvalidated;
    private Delegate[]? _inheritanceObservers;
    private event Action<BindableProperty> InheritanceInvalidated
    {
        add { _inheritanceInvalidated += value; _inheritanceObservers = null; }
        remove { _inheritanceInvalidated -= value; _inheritanceObservers = null; }
    }
    private long _inheritanceVersion;
    private Dictionary<BindableProperty, long>? _inheritancePropertyVersions;
    private bool _inheritanceDisconnected;

    /// <summary>Capture effective values before a committed inheritance-parent change.
    /// Captures currently registered properties without raising public notifications.</summary>
    protected void PrepareInheritanceChange()
    {
        if (_inheritanceDisconnected) return;
        var properties = BindableProperty.GetInheritableProperties(GetType());
        if (ReferenceEquals(_preparedInheritanceProperties, properties)) return;
        foreach (var property in properties)
            CaptureInheritedValue(property);
        // Publish only a fully captured set. Registration/AddOwner invalidates
        // this identity; failures and reentrant registration cannot hide new fields.
        _preparedInheritanceProperties = properties;
    }

    // A consumer can start watching an inheritable property after the tree's initial capture.
    // Preserve any earlier capture so the next change can still compare against its old value.
    internal void CaptureInheritedValue(BindableProperty property)
    {
        if (!_inheritanceDisconnected && !TryReadInheritedValue(property, out _))
            StoreInheritedValue(property, GetValue(property));
    }

    /// <summary>Call after tree links have committed and outside the structural mutation guard.</summary>
    protected void RefreshInheritanceParent()
    {
        if (_inheritanceDisconnected) return;
        var parent = GetInheritedParent();
        if (ReferenceEquals(parent, _observedInheritanceParent)) return;
        if (_observedInheritanceParent is not null)
            _observedInheritanceParent.InheritanceInvalidated -= ParentInheritanceInvalidated;
        _observedInheritanceParent = parent;
        if (parent is not null) parent.InheritanceInvalidated += ParentInheritanceInvalidated;
        _inheritanceVersion++;
        BindableInheritedReadScope.Invalidate();
        Exception? error = null;
        foreach (var property in BindableProperty.GetInheritableProperties())
        {
            // No object holds a value for it: every reader keeps its own default.
            if (!property.HasInheritanceContext) continue;
            try { ParentInheritanceInvalidated(property); }
            catch (Exception exception) { error ??= exception; }
        }
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    /// <summary>Stop inheritance notifications when the node is disposed.</summary>
    protected void DisconnectInheritance()
    {
        _inheritanceDisconnected = true;
        _inheritanceVersion++;
        BindableInheritedReadScope.Invalidate();
        if (_observedInheritanceParent is not null)
            _observedInheritanceParent.InheritanceInvalidated -= ParentInheritanceInvalidated;
        _observedInheritanceParent = null;
        _inheritedValues = null;
        _fastInheritedValues = null; _knownInheritedValues = 0;
        _preparedInheritanceProperties = null;
    }

    private bool HasOwnInheritanceValue(BindableProperty property)
        => _properties is not null && _properties.TryGetValue(property, out var context) &&
            TryResolveOwnValue(context, null, null, out _, out _);

    private void PublishInheritanceChange(BindableProperty property)
    {
        if (!property.Inherits || _inheritanceDisconnected) return;
        NextInheritanceVersion(property);
        if ((_inheritedValues is not null || _fastInheritedValues is not null) && property.IsValidOwner(GetType()))
            StoreInheritedValue(property, GetValue(property));
        // Propagate even if our effective value is unchanged: adding/removing a contribution
        // equal to our default can change descendants with different metadata defaults.
        NotifyInheritanceObservers(property);
    }

    private void ParentInheritanceInvalidated(BindableProperty property)
    {
        if (_inheritanceDisconnected) return;
        // A logical/native bridge need not own every inheritable property. It
        // must relay the invalidation to eligible descendants, but cannot report
        // a value contribution/write for a property it is not allowed to use.
        // In particular, drawing hooks may schedule transitions and layout work.
        if (!property.IsValidOwner(GetType()))
        { NotifyInheritanceObservers(property); return; }
        // An old parent's invocation-list snapshot may outlive a callback that reparents us.
        // Always resolve from the currently committed tree, never from event payload values.
        // A temporary Animation entry must not hide changes to the inherited base value.
        OnBindablePropertyContributorsChanged(property);
        OnBindablePropertySetCompleted(property);
        if (HasOwnInheritanceValue(property)) return;
        try
        {
            var value = GetValue(property);
            if (!TryReadInheritedValue(property, out var oldValue))
            {
                // A property registered after attachment had no contribution before
                // its first write. Each owner starts at its own metadata default.
                var initial = property.GetEffectiveMetadata(GetType());
                oldValue = initial.DefaultValueCreator is { } create ? create(this) : initial.DefaultValue;
                if (AreValuesEqual(oldValue, value))
                {
                    StoreInheritedValue(property, value);
                    return;
                }
            }
            else if (AreValuesEqual(oldValue, value)) return;
            StoreInheritedValue(property, value);
            var version = NextInheritanceVersion(property);
            var ancestryVersion = _inheritanceVersion;
            bool IsCurrent() => !_inheritanceDisconnected && ancestryVersion == _inheritanceVersion &&
                _inheritancePropertyVersions![property] == version;
            var metadata = property.GetEffectiveMetadata(GetType());
            // Inheritance changes are committed notifications, like tree notifications.
            // Do not write a Local value or run coercion/validation a second time.
            try
            {
                metadata.PropertyChanging?.Invoke(this, oldValue, value);
                if (!IsCurrent()) return;
                RaisePropertyChanging(property.Name);
                if (!IsCurrent()) return;
                metadata.PropertyChanged?.Invoke(this, oldValue, value);
                if (!IsCurrent()) return;
                RaisePropertyChanged(property.Name);
            }
            finally
            {
                if (IsCurrent())
                    OnBindablePropertyValueChanged(property, oldValue, value);
            }
        }
        finally { NotifyInheritanceObservers(property); }
    }

    private void NotifyInheritanceObservers(BindableProperty property)
    {
        if (_inheritanceDisconnected || _inheritanceInvalidated is not { } handlers) return;
        // Each publish keeps its original invocation snapshot through reentrant
        // add/remove. The next publish sees the newly committed subscription set.
        var observers = _inheritanceObservers ??= handlers.GetInvocationList();
        Exception? error = null;
        foreach (Action<BindableProperty> observer in observers)
        {
            try { observer(property); }
            catch (Exception exception) { error ??= exception; }
        }
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    private long NextInheritanceVersion(BindableProperty property)
    {
        _inheritancePropertyVersions ??= new Dictionary<BindableProperty, long>();
        _inheritancePropertyVersions.TryGetValue(property, out var version);
        return _inheritancePropertyVersions[property] = version + 1;
    }
}
