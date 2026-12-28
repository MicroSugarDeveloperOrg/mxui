namespace MicroSugar.Mxui.Data;

/// <summary>Immutable property binding syntax. An omitted mode uses the target's effective metadata.</summary>
public sealed class BindingIndexerDescriptor
{
    internal BindingIndexerDescriptor(BindableProperty property, BindingMode? mode)
    { Property = property ?? throw new ArgumentNullException(nameof(property)); Mode = mode; }
    public BindableProperty Property { get; }
    public BindingMode? Mode { get; }
    public BindingIndexerDescriptor WithMode(BindingMode mode)
    {
        if (mode is not (BindingMode.OneWay or BindingMode.TwoWay or BindingMode.OneTime or BindingMode.OneWayToSource))
            throw new ArgumentOutOfRangeException(nameof(mode));
        return new(Property, mode);
    }
}
