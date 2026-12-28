namespace MicroSugar.Mxui.DrawControls;

/// <summary>Generates DataGrid columns for this model at build time (Mxui DataGrid generator): one typed column per public
/// readable property of a supported type. Hide a property with [Browsable(false)] or [Display(AutoGenerateField = false)];
/// [Display(Name, Order)] sets the header and order. No member reflection happens at run time.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class DrawingDataGridColumnsAttribute : Attribute { }

/// <summary>Column factories registered by generated code for <see cref="DrawingDataGridColumnsAttribute"/> models.
/// DataGrid.AutoGenerateColumns looks up the item type (and its base types) here.</summary>
public static class DrawingDataGridColumnRegistry
{
    private static readonly Dictionary<Type, Func<IEnumerable<DrawingDataGridColumn>>> Factories = new();
    // Typed source checks recorded with each registration, so an empty source names its item type without reflection.
    private static readonly Dictionary<Type, Func<System.Collections.IEnumerable, bool>> Sources = new();
    private static readonly object Gate = new();
    public static void Register<TItem>(Func<IEnumerable<DrawingDataGridColumn>> factory)
    {
        if (factory is null) throw new ArgumentNullException(nameof(factory));
        lock (Gate) { Factories[typeof(TItem)] = factory; Sources[typeof(TItem)] = static source => source is IEnumerable<TItem>; }
    }
    /// <summary>The most derived registered item type <paramref name="source"/> declares through IEnumerable&lt;T&gt;
    /// (covariance includes base types); null when none. Used for sources without items.</summary>
    public static Type? FindItemType(System.Collections.IEnumerable source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        Type? best = null;
        lock (Gate)
            foreach (var pair in Sources)
                if (pair.Value(source) && (best is null || best.IsAssignableFrom(pair.Key))) best = pair.Key;
        return best;
    }
    /// <summary>Fresh columns for <paramref name="itemType"/> or its nearest registered base type.</summary>
    public static bool TryCreate(Type itemType, out IReadOnlyList<DrawingDataGridColumn> columns)
    {
        if (itemType is null) throw new ArgumentNullException(nameof(itemType));
        for (var type = itemType; type is not null; type = type.BaseType)
        {
            Func<IEnumerable<DrawingDataGridColumn>>? factory;
            lock (Gate) Factories.TryGetValue(type, out factory);
            if (factory is not null) { columns = factory().ToArray(); return true; }
        }
        columns = Array.Empty<DrawingDataGridColumn>();
        return false;
    }
}
