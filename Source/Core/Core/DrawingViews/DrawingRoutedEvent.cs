namespace MicroSugar.Mxui.DrawControls;

/// <summary>Statically registered drawing event metadata; no assembly scanning is required.</summary>
public abstract class DrawingRoutedEvent
{
    private static readonly Dictionary<(Type Owner, string Name), DrawingRoutedEvent> Registry = new();

    private protected DrawingRoutedEvent(string name, Type ownerType, DrawingRoutingStrategy strategy, Type argsType)
    {
        Name = name;
        OwnerType = ownerType;
        Strategy = strategy;
        ArgsType = argsType;
    }

    public string Name { get; }
    public Type OwnerType { get; }
    public DrawingRoutingStrategy Strategy { get; }
    public Type ArgsType { get; }

    public static DrawingRoutedEvent<TArgs> Register<TArgs>(string name, Type ownerType,
        DrawingRoutingStrategy strategy) where TArgs : DrawingRoutedEventArgs
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("An event name is required.", nameof(name));
        if (ownerType is null) throw new ArgumentNullException(nameof(ownerType));
        if (!typeof(IDrawingElement).IsAssignableFrom(ownerType))
            throw new ArgumentException("Owner type must implement IDrawingElement.", nameof(ownerType));
        const DrawingRoutingStrategy all = DrawingRoutingStrategy.Direct | DrawingRoutingStrategy.Tunnel | DrawingRoutingStrategy.Bubble;
        // Direct stands alone; Tunnel and Bubble may be combined.
        if (strategy == 0 || (strategy & ~all) != 0 || (strategy & DrawingRoutingStrategy.Direct) != 0 && strategy != DrawingRoutingStrategy.Direct)
            throw new ArgumentOutOfRangeException(nameof(strategy));
        lock (Registry)
        {
            var key = (ownerType, name);
            if (Registry.ContainsKey(key))
                throw new InvalidOperationException($"Routed event '{ownerType.FullName}.{name}' is already registered.");
            var routedEvent = new DrawingRoutedEvent<TArgs>(name, ownerType, strategy);
            Registry.Add(key, routedEvent);
            return routedEvent;
        }
    }
}

public sealed class DrawingRoutedEvent<TArgs> : DrawingRoutedEvent where TArgs : DrawingRoutedEventArgs
{
    internal DrawingRoutedEvent(string name, Type ownerType, DrawingRoutingStrategy strategy)
        : base(name, ownerType, strategy, typeof(TArgs)) { }
}
