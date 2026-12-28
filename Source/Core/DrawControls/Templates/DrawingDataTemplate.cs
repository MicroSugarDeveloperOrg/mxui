namespace MicroSugar.Mxui.DrawControls;

/// <summary>Delegate-backed drawing data template; no reflection or runtime compilation.</summary>
public sealed class DrawingDataTemplate : IDrawingTypedDataTemplate, IDrawingContextualDataTemplate
{
    private readonly Func<object?, IDrawingElement> _factory;
    private readonly Func<object?, IDrawingElement?, IDrawingElement>? _contextualFactory;

    public DrawingDataTemplate(Func<object?, IDrawingElement> factory)
        : this(factory, null) { }

    public DrawingDataTemplate(Func<object?, IDrawingElement> factory, Type? dataType)
    { _factory = factory ?? throw new ArgumentNullException(nameof(factory)); DataType = dataType; }

    public DrawingDataTemplate(Func<object?, IDrawingElement?, IDrawingElement> factory, Type? dataType)
    {
        _contextualFactory = factory ?? throw new ArgumentNullException(nameof(factory));
        _factory = item => factory(item, null);
        DataType = dataType;
    }

    internal DrawingControlTemplate? ControlTemplate { get; init; }
    public Type? DataType { get; }
    /// <summary>Optional compiled passive layout, consumed only by a compatible surface.</summary>
    public DrawingDataTemplateLayoutPlan? LayoutPlan { get; set; }
    /// <summary>Allows a virtualized display slot to keep the generated visual when all item-dependent state follows DataContext.</summary>
    public bool CanRebindDataContext { get; init; }
    public bool Match(object? item) => DataType is null || DataType.IsInstanceOfType(item);

    public IDrawingElement Create(object? item)
        => _factory(item) ?? throw new InvalidOperationException("A drawing data template returned null.");

    public IDrawingElement Create(object? item, IDrawingElement host)
        => (_contextualFactory is null ? _factory(item) : _contextualFactory(item, host))
            ?? throw new InvalidOperationException("A drawing data template returned null.");
}
