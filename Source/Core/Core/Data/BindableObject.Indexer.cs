using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

public partial class BindableObject
{
    /// <summary>Read or write a local property value using the normal property pipeline.</summary>
    public object? this[BindableProperty property]
    {
        get => GetValue(property);
        set => SetValue(property, value);
    }

    /// <summary>Create a property source, or attach a binding owned by this target.</summary>
    public BindingBase this[BindingIndexerDescriptor descriptor]
    {
        get
        {
            if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
            descriptor.Property.ValidateOwner(this);
            return new PropertyIndexerBinding(this, descriptor);
        }
        set
        {
            if (descriptor is null) throw new ArgumentNullException(nameof(descriptor));
            SetBinding(descriptor.Property, value);
        }
    }

    // A source declaration is reusable; each target gets its own ordinary binding
    // expression and weak subscription. No runtime member/path reflection is used.
    private sealed class PropertyIndexerBinding : BindingBase
    {
        private readonly BindableObject source;
        private readonly BindingIndexerDescriptor descriptor;
        internal PropertyIndexerBinding(BindableObject source, BindingIndexerDescriptor descriptor)
        { this.source = source; this.descriptor = descriptor; Mode = descriptor.Mode ?? BindingMode.OneWay; }
        internal BindingBase CreateExpression(BindableObject target, BindableProperty property)
        {
            var mode = descriptor.Mode ?? property.GetEffectiveMetadata(target.GetType()).DefaultBindingMode;
            if (mode != BindingMode.OneWayToSource && !property.PropertyType.IsAssignableFrom(descriptor.Property.PropertyType))
                throw new ArgumentException("Property binding value types are incompatible.");
            if (mode is BindingMode.TwoWay or BindingMode.OneWayToSource &&
                (descriptor.Property.IsReadOnly || !descriptor.Property.PropertyType.IsAssignableFrom(property.PropertyType)))
                throw new ArgumentException("Property binding requires a compatible writable source.");
            return new TypedBinding<BindableObject, object?>(source, owner => owner.GetValue(descriptor.Property),
                descriptor.Property.Name, mode, mode is BindingMode.TwoWay or BindingMode.OneWayToSource
                    ? (owner, value) => owner.SetValue(descriptor.Property, value) : null);
        }
    }
}
