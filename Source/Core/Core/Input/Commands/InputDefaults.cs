namespace MicroSugar.Mxui.Input;

/// <summary>
/// Default input bindings per control type, for native views and drawn elements alike. A control declares which gestures trigger which of its commands;
/// every instance starts with the defaults of its type and base types (most derived first), and the application can
/// clear, remove, rebind or add bindings, or restore them with <see cref="InputBindingCollection.ResetToDefaults"/>.
/// Replacing a registration changes the defaults of new and reset instances application-wide.
/// </summary>
public static class InputDefaults
{
    private static readonly Dictionary<Type, Func<IEnumerable<InputBinding>>> Registrations = new();

    /// <summary>Declares (or replaces) the default bindings of <paramref name="controlType"/>. The factory must
    /// return new binding instances on every call.</summary>
    public static void Register(Type controlType, Func<IEnumerable<InputBinding>> factory)
    {
        if (controlType is null) throw new ArgumentNullException(nameof(controlType));
        if (!typeof(ICommandTarget).IsAssignableFrom(controlType)) throw new ArgumentException("Defaults belong to command target types (views and drawing elements).", nameof(controlType));
        lock (Registrations) Registrations[controlType] = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    /// <summary>Removes the defaults of <paramref name="controlType"/> (its base types' defaults still apply).</summary>
    public static bool Unregister(Type controlType) { lock (Registrations) return Registrations.Remove(controlType); }

    public static bool HasDefaults(Type controlType)
    {
        lock (Registrations)
            for (var type = controlType; type is not null; type = type.BaseType)
                if (Registrations.ContainsKey(type)) return true;
        return false;
    }

    /// <summary>New default bindings for an instance of <paramref name="controlType"/>, most derived type first.</summary>
    public static IEnumerable<InputBinding> Create(Type controlType)
    {
        var factories = new List<Func<IEnumerable<InputBinding>>>();
        lock (Registrations)
            for (var type = controlType; type is not null; type = type.BaseType)
                if (Registrations.TryGetValue(type, out var factory)) factories.Add(factory);
        foreach (var factory in factories)
            foreach (var binding in factory())
                yield return binding ?? throw new InvalidOperationException("A default binding factory returned null.");
    }
}
