using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>What a control's interaction may use: the element it belongs to.</summary>
public sealed class DrawingInteractionContext
{
    internal DrawingInteractionContext(DrawingElement element) => Element = element;
    public DrawingElement Element { get; }
}

/// <summary>
/// Default stateful interactions per control type: behaviours that span several inputs (a key held until
/// release, a drag) and so cannot be a single binding. Each instance starts with fresh defaults of its type and base
/// types (most derived first); the application can remove, reorder, reconfigure or add interactions on
/// <see cref="DrawingElement.Interactions"/>, or call <see cref="InteractionCollection{TContext}.Reset"/>.
/// </summary>
public static class DrawingInteractionDefaults
{
    private static readonly Dictionary<Type, Func<IEnumerable<Interaction<DrawingInteractionContext>>>> Registrations = new();

    /// <summary>Declares (or replaces) the default interactions of <paramref name="controlType"/>; the factory must
    /// return new instances on every call.</summary>
    public static void Register(Type controlType, Func<IEnumerable<Interaction<DrawingInteractionContext>>> factory)
    {
        if (controlType is null) throw new ArgumentNullException(nameof(controlType));
        if (!typeof(DrawingElement).IsAssignableFrom(controlType)) throw new ArgumentException("Interactions belong to drawing element types.", nameof(controlType));
        lock (Registrations) Registrations[controlType] = factory ?? throw new ArgumentNullException(nameof(factory));
    }
    public static bool Unregister(Type controlType) { lock (Registrations) return Registrations.Remove(controlType); }
    public static bool HasDefaults(Type controlType)
    {
        lock (Registrations)
            for (var type = controlType; type is not null; type = type.BaseType)
                if (Registrations.ContainsKey(type)) return true;
        return false;
    }
    public static IEnumerable<Interaction<DrawingInteractionContext>> Create(Type controlType)
    {
        var factories = new List<Func<IEnumerable<Interaction<DrawingInteractionContext>>>>();
        lock (Registrations)
            for (var type = controlType; type is not null; type = type.BaseType)
                if (Registrations.TryGetValue(type, out var factory)) factories.Add(factory);
        foreach (var factory in factories)
            foreach (var interaction in factory())
                yield return interaction ?? throw new InvalidOperationException("A default interaction factory returned null.");
    }
}

public abstract partial class DrawingElement
{
    private InteractionCollection<DrawingInteractionContext>? _interactions;
    private InteractionDispatcher<DrawingInteractionContext>? _interactionDispatcher;
    /// <summary>Ordered, replaceable stateful behaviours of this control. Edits end an interaction in progress.</summary>
    public InteractionCollection<DrawingInteractionContext> Interactions
    {
        get
        {
            if (_interactions is null)
            {
                _interactions = new(() => DrawingInteractionDefaults.Create(GetType()));
                _interactions.Changed += (_, _) => _interactionDispatcher?.Cancel();
            }
            return _interactions;
        }
    }
    /// <summary>The dispatcher, created on first input for elements that have (default) interactions.</summary>
    internal InteractionDispatcher<DrawingInteractionContext>? InteractionDispatcher
    {
        get
        {
            if (_interactionDispatcher is not null) return _interactionDispatcher;
            if (_interactions is null && !DrawingInteractionDefaults.HasDefaults(GetType())) return null;
            return _interactionDispatcher = new(Interactions, new DrawingInteractionContext(this));
        }
    }
    /// <summary>Ends an interaction that owns a pointer or key (focus loss, disable, unload).</summary>
    protected void CancelInteractions() => _interactionDispatcher?.Cancel();
}
