namespace MicroSugar.Mxui.DrawControls;

/// <summary>A statically supplied factory, rebind and reset contract for reusable item trees.</summary>
public sealed class DrawingRecyclingDataTemplate : IDrawingRecyclingDataTemplate
{
    private readonly Func<object?, IDrawingElement> _create;
    private readonly Action<IDrawingElement, object?> _rebind;
    private readonly Action<IDrawingElement> _reset;
    public DrawingRecyclingDataTemplate(Func<object?, IDrawingElement> create,
        Action<IDrawingElement, object?> rebind, Action<IDrawingElement> reset)
    {
        _create = create ?? throw new ArgumentNullException(nameof(create));
        _rebind = rebind ?? throw new ArgumentNullException(nameof(rebind));
        _reset = reset ?? throw new ArgumentNullException(nameof(reset));
    }
    public IDrawingElement Create(object? item) => _create(item) ?? throw new InvalidOperationException("A recycling template returned null.");
    public void Rebind(IDrawingElement root, object? item) => _rebind(root, item);
    public void Reset(IDrawingElement root) => _reset(root);
}
