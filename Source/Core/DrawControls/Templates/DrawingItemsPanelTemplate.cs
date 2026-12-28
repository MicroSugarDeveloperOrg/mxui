namespace MicroSugar.Mxui.DrawControls;

/// <summary>Static, delegate-backed panel factory. Each consumer owns its generated panel.</summary>
public sealed class DrawingItemsPanelTemplate : IDrawingItemsPanelTemplate
{
    private readonly Func<IDrawingContainer> _factory;
    public DrawingItemsPanelTemplate(Func<IDrawingContainer> factory)
        => _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    public IDrawingContainer Create()
    {
        var panel = _factory() ?? throw new InvalidOperationException("An items panel template returned null.");
        if (panel.IsDisposed || panel is IDrawingRoot || panel.VisualParent is not null ||
            panel.LogicalParent is not null || panel.TemplatedParent is not null)
            throw new InvalidOperationException("An items panel template must return a fresh detached panel.");
        if (panel.Children.Count != 0)
        {
            panel.Dispose();
            throw new InvalidOperationException("An items panel template must return an empty panel.");
        }
        return panel;
    }
}
