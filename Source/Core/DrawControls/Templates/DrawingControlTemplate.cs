namespace MicroSugar.Mxui.DrawControls;

/// <summary>AOT-safe factory for a fresh, detached visual root owned by a templated control.</summary>
public sealed class DrawingControlTemplate : IDrawingTemplate
{
    private readonly Func<IDrawingTemplatedControl, IDrawingElement> _factory;
    private readonly Action<DrawingTemplateContext>? _initialize;
    private DrawingDataTemplate? _layoutAdapter;
    /// <summary>Optional complete passive factory/initializer description. Omit for custom initialization,
    /// names, parts, borrowed content or interactive descendants. Explicit ApplyTemplate still builds the real tree.</summary>
    public DrawingDataTemplateLayoutPlan? LayoutPlan { get; init; }
    internal DrawingDataTemplate LayoutAdapter => _layoutAdapter ??= new DrawingDataTemplate(
        item => Create((IDrawingTemplatedControl)item!), typeof(IDrawingTemplatedControl))
        { LayoutPlan = LayoutPlan, ControlTemplate = this };


    /// <summary>Delay the first automatic instance while the control's IsVisible is false.
    /// Hidden measurement uses base control sizing. Explicit ApplyTemplate and live
    /// replacement still build synchronously; an existing instance is never discarded.</summary>
    public bool DeferUntilVisible { get; init; }

    /// <summary>Complete build-time assembly dependency set, including the factory owner.
    /// Null means unknown; development tools must conservatively refresh this template.</summary>
    public IReadOnlyCollection<string>? CodeDependencyAssemblies { get; }

    /// <param name="factory">Creates a fresh detached root.</param>
    /// <param name="initialize">Runs before visual publication, with the template owner and private name scope
    /// already available. Borrowed content is presented only after the previous instance is removed.</param>
    public DrawingControlTemplate(Func<IDrawingTemplatedControl, IDrawingElement> factory,
        Action<DrawingTemplateContext>? initialize = null)
    { _factory = factory ?? throw new ArgumentNullException(nameof(factory)); _initialize = initialize; }

    /// <summary>Declare the complete reference set without scanning runtime assemblies.
    /// Generated templates supply the compiler's resolved references; ordinary factories may omit it.</summary>
    public DrawingControlTemplate(Func<IDrawingTemplatedControl, IDrawingElement> factory,
        Action<DrawingTemplateContext>? initialize, Type codeOwner, IEnumerable<string> codeDependencies)
        : this(factory, initialize)
    {
        if (codeOwner is null) throw new ArgumentNullException(nameof(codeOwner));
        if (codeDependencies is null) throw new ArgumentNullException(nameof(codeDependencies));
        var names = new HashSet<string>(codeDependencies, StringComparer.OrdinalIgnoreCase);
        if (names.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("Assembly names must not be empty.", nameof(codeDependencies));
        names.Add(codeOwner.Assembly.GetName().Name!);
        CodeDependencyAssemblies = Array.AsReadOnly(names.OrderBy(name => name, StringComparer.Ordinal).ToArray());
    }

    public IDrawingElement Create(IDrawingTemplatedControl owner)
        => _factory(owner) ?? throw new InvalidOperationException("A control template returned null.");

    /// <summary>Keep a detached template's declaration resources available to each fresh instance.
    /// Values are borrowed, not cloned, and the consumer's ancestry remains live.</summary>
    public DrawingControlTemplate WithResources(DrawingResourceDictionary resources)
        => new(this, resources ?? throw new ArgumentNullException(nameof(resources)));

    private DrawingControlTemplate(DrawingControlTemplate source, DrawingResourceDictionary resources)
    {
        _initialize = source._initialize;
        DeferUntilVisible = source.DeferUntilVisible;
        LayoutPlan = source.LayoutPlan;
        CodeDependencyAssemblies = source.CodeDependencyAssemblies;
        _factory = owner => DrawingTemplateResources.Build(resources, owner, scope =>
        {
            var root = source.Create(owner);
            // Reject borrowed nodes before attaching a declaration scope to them.
            if (root.IsDisposed || root is IDrawingRoot || root.VisualParent is not null ||
                root.LogicalParent is not null || root.TemplatedParent is not null || ReferenceEquals(root, owner))
                throw new InvalidOperationException("A control template must create a fresh detached root.");
            try { root.Resources.MergedDictionaries.Insert(0, scope); return root; }
            catch (Exception error)
            {
                var cleanup = new DrawingNotificationBatch();
                cleanup.Run(() => throw error);
                cleanup.Run(() => DrawingTemplatedControl.DisposeGeneratedContent(root));
                cleanup.ThrowIfAny();
                throw;
            }
        });
    }

    internal void Initialize(DrawingTemplateContext context) => _initialize?.Invoke(context);
}
