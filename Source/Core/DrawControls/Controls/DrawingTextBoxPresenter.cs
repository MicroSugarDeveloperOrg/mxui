using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The text box side of a hosted presenter: the text extent and the offsets the scroll viewer applies.</summary>
internal interface IDrawingTextBoxScrollSource
{
    Size ScrollExtent { get; }
    void SetScrollOffset(double horizontal, double vertical);
}

/// <summary>
/// Optional visual part for an editor template; text services remain on its owner. As the direct Content of the
/// template's PART_ScrollViewer it is a spatial viewport: the viewer reads the owner's text extent and drives the
/// owner's own scroll offsets, so the editor keeps laying out, scrolling and revealing the caret itself.
/// </summary>
public class DrawingTextBoxPresenter : DrawingElement, IDrawingTextBoxPresenter, IDrawingSpatialViewport
{
    static DrawingTextBoxPresenter() => ClipToBoundsProperty.OverrideMetadata<DrawingTextBoxPresenter, bool>(false);
    private IDrawingTextBoxPresentationContext? _context;
    internal IDrawingTextBoxScrollSource? ScrollSource { get; set; }
    protected override Rect? DefaultLocalInkBounds => _context is IDrawingPresentationInkBounds bounds &&
        bounds.GetLocalInkBounds(this) is { } ink
        ? DrawingEffectBounds.Union(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), ink) : null;
    public DrawingTextBoxPresenter() => IsHitTestVisible = false;

    /// <summary>The owner's text extent while hosted by a scroll viewer; otherwise empty.</summary>
    public Size Extent => ScrollSource?.ScrollExtent ?? Size.Zero;
    public Rect Viewport { get; private set; }
    public void SetViewport(Rect viewport)
    {
        if (Viewport == viewport) return;
        Viewport = viewport;
        ScrollSource?.SetScrollOffset(viewport.X, viewport.Y);
    }

    protected override void OnDraw(IDrawingContext context)
    {
        _context?.Present(this, context, frame =>
        {
            if (!DrawingScene.IsPaintingSnapshot && context is IDrawingNativeTextPresentationContext native && native.TryPresentText(this, frame)) return;
            DrawingTextBoxPainting.Paint(context, frame);
        });
    }
    public IDisposable Attach(IDrawingTextBoxPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingTextBoxPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context; return new Attachment(this, context);
    }
    private sealed class Attachment(DrawingTextBoxPresenter presenter, IDrawingTextBoxPresentationContext context) : IDisposable
    {
        private DrawingTextBoxPresenter? _presenter = presenter;
        public void Dispose()
        { var current = _presenter; _presenter = null; if (current is not null && ReferenceEquals(current._context, context)) current._context = null; }
    }
    protected override void OnDispose() { _context = null; ScrollSource = null; base.OnDispose(); }
}
