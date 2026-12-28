using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui;

/// <summary>Immutable metadata only; inspection does not retain a source object or binding expression.</summary>
public sealed record BindableBindingInfo(string ExpressionType, BindingMode Mode, ValueSource EffectiveSource);
public partial class BindableObject
{
    public BindableBindingInfo? GetBindingInfo(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        return _properties is not null && _properties.TryGetValue(property, out var context) && context.BindingExpression is { } binding
            ? new(binding.GetType().FullName ?? binding.GetType().Name, binding.Mode, GetValueSource(property)) : null;
    }

    /// <summary>Writes the target value of <paramref name="property"/> back to its binding source now (standard
    /// UpdateSource for an Explicit or pending LostFocus binding). Returns false when no source-writing binding is attached.</summary>
    public bool UpdateSource(BindableProperty property)
    {
        if (property is null) throw new ArgumentNullException(nameof(property));
        property.ValidateOwner(this);
        return _properties is not null && _properties.TryGetValue(property, out var context) && context.BindingExpression is { } binding && binding.UpdateSource();
    }
}
