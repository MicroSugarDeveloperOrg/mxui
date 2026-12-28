namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional template layer for a retiring page. It never participates in input or natural sizing.</summary>
public sealed class DrawingTransitionLayer : DrawingPanel, IDrawingTransitionLayer
{
    private Rect _bounds;
    public IDrawingElement? PresentedContent => Children.Count == 0 ? null : Children[0];
    public override bool IsInputEnabled => false;
    public void Present(IDrawingElement content, Rect bounds, object? dataContext)
    {
        Clear();
        if (content.IsDisposed) return;
        _bounds = bounds; DataContext = dataContext;
        try { Children.Add(content); }
        catch { Clear(); throw; }
    }
    public void Clear()
    {
        Children.Clear(); ClearValue(DataContextProperty);
    }
    protected override Size MeasureOverride(Size constraint)
    { if (PresentedContent is { IsDisposed: false } content) content.Measure(constraint.Width, constraint.Height); return new Size(0, 0); }
    protected override void ArrangeOverride(Size size)
    { if (PresentedContent is { IsDisposed: false } content) content.Arrange(_bounds); }
    protected override void OnDispose() { Clear(); base.OnDispose(); }
}

internal sealed class DrawingRetainedPresentation(IDrawingElement element, bool owned, Rect bounds, object? dataContext) : IDisposable
{
    public IDrawingElement Element { get; } = element;
    public Rect Bounds { get; } = bounds;
    public object? DataContext { get; } = dataContext;
    private bool _disposed;
    private bool _retireOwnedRoot;
    internal void RetireOwnedRoot() => _retireOwnedRoot = true;
    public void Dispose()
    { if (_disposed) return; _disposed = true; if (Element.IsDisposed) return; if (owned) DrawingContentPresenter.DisposeGenerated(Element); else if (_retireOwnedRoot) Element.Dispose(); }
}
