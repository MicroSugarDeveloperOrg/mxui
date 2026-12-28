namespace MicroSugar.Mxui.DrawControls;

public static partial class DrawingTree
{
    [ThreadStatic] private static Stack<HashSet<IDrawingElement>>? _dataTemplateWalks;
    internal static IEnumerable<IDrawingDataTemplateHost> DataTemplateHosts(IDrawingElement element)
    {
        var visited = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        for (IDrawingElement? current = element; current is not null && visited.Add(current);
             current = current.LogicalParent ?? current.TemplatedParent)
        {
            if (current is IDrawingDataTemplateHost host) yield return host;
            if (current is IDrawingDataTemplateFallbackHost scene)
                foreach (var fallback in scene.DataTemplateFallbackHosts) yield return fallback;
        }
    }

    /// <summary>Explicit matching template, nearest logical/template host, then page/application.</summary>
    public static IDrawingDataTemplate? FindDataTemplate(IDrawingElement element, object? item,
        IDrawingDataTemplate? primary = null)
    {
        if (element is null) throw new ArgumentNullException(nameof(element));
        if (primary is not null && (primary is not IDrawingTypedDataTemplate typed || typed.Match(item))) return primary;
        var pool = _dataTemplateWalks ??= new();
        var seen = pool.Count == 0 ? new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance) : pool.Pop();
        try
        {
            // Follow the live chain after callbacks, retaining the same nearest
            // host/fallback ordering as DataTemplateHosts. Reentrant lookups own
            // separate scratch; neither matches nor nodes survive this call.
            for (IDrawingElement? current = element; current is not null && seen.Add(current);
                current = current.LogicalParent ?? current.TemplatedParent)
            {
                if (current is IDrawingDataTemplateHost host && host.DataTemplates.Find(item) is { } match) return match;
                if (current is IDrawingDataTemplateFallbackHost scene)
                    foreach (var fallback in scene.DataTemplateFallbackHosts)
                        if (fallback.DataTemplates.Find(item) is { } template) return template;
            }
            return null;
        }
        finally
        {
            var retain = seen.Count <= 256 && pool.Count < 4;
            seen.Clear();
            if (retain) pool.Push(seen);
        }
    }

    internal static IDrawingElement CreateDataTemplate(IDrawingDataTemplate template, object? item, IDrawingElement host)
        => template is IDrawingContextualDataTemplate contextual ? contextual.Create(item, host) : template.Create(item);
}
