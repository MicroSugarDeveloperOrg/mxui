using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Independent tree presentation composed from a generic ListBox; it neither derives from
/// nor embeds DrawingTreeViewPresenter. The owner automatically supplies/retires its session.</summary>
public class RenderSampleTreePresenter : DrawingListBox, IDrawingTreeViewPresenter
{
    private DrawingTreeViewListPresentation? _session;
    public IDisposable Attach(IDrawingTreeViewPresentationContext context)
    {
        if (_session is not null) throw new InvalidOperationException("Already attached.");
        var session = new DrawingTreeViewListPresentation(this, context); _session = session;
        return new RenderSamplePresenterLease(() =>
        { if (ReferenceEquals(_session, session)) _session = null; session.Dispose(); });
    }
    public void Synchronize() => _session?.Synchronize();
    public void SynchronizeSelection() => _session?.SynchronizeSelection();
    protected override void HandleKey(KeyEventArgs key)
    { if (_session is not null) _session.HandleKey(key); else base.HandleKey(key); }
    public IDrawingItemsViewport? ItemsViewport => _session?.ItemsViewport;
    IDrawingSemanticSelectionItemElement? IDrawingTreeViewPresenter.GetSemanticItem(int index) => _session?.GetSemanticItem(index);
    protected override void OnDispose()
    { var session = _session; _session = null; try { session?.Dispose(); } finally { base.OnDispose(); } }
}
