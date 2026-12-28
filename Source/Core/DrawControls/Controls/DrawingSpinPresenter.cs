namespace MicroSugar.Mxui.DrawControls;

/// <summary>Template-scoped projection; generated content is owned, visual content is borrowed.</summary>
public class DrawingSpinPresenter : DrawingContentPresenter, IDrawingSpinPresenter
{
    private IDrawingSpinPresentationContext? _context;
    protected override object? PresentationContent => _context?.IsActive == true ? _context.Content : null;
    protected override IDrawingDataTemplate? PresentationTemplate => _context?.IsActive == true ? _context.ContentTemplate : null;
    public IDisposable Attach(IDrawingSpinPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingSpinPresenter));
        Clear(); _context = context;
        try { Synchronize(); return new Lease(this, context); }
        catch { _context = null; Clear(); throw; }
    }
    private sealed class Lease(DrawingSpinPresenter owner, IDrawingSpinPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) { owner._context = null; owner.Clear(); } } }
    public void Clear() => Present(null);
    public void Synchronize() { if (!IsDisposed && _context?.IsActive == true) RefreshPresentation(); }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
