namespace MicroSugar.Mxui.Input;

/// <summary>
/// Something a <see cref="RoutedCommand"/> can run against: a native <see cref="View"/> or a drawn element.
/// Routing goes from the target outward through <see cref="CommandParent"/>.
/// </summary>
public interface ICommandTarget
{
    /// <summary>The next target outward: the parent view or visual parent; a drawing scene continues at the native
    /// view hosting it. Null at the root.</summary>
    ICommandTarget? CommandParent { get; }
    bool IsDisposed { get; }
    /// <summary>Application handlers on this target; they run before the class bindings of the target's type.</summary>
    CommandBindingCollection CommandBindings { get; }
}

// Lets routing skip targets whose binding list was never created, without allocating one.
internal interface ICommandBindingSource
{
    CommandBindingCollection? CommandBindingsIfCreated { get; }
}
