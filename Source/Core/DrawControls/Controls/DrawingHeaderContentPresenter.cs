using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Theme-independent slot projection. Data and template are read together from the current context.</summary>
public class DrawingHeaderContentPresenter : DrawingContentPresenter, IDrawingHeaderContentPresenter
{
    public static readonly BindableProperty<DrawingHeaderContentPresenter, TextLayoutTrimming> TextTrimmingProperty = BindableProperty<DrawingHeaderContentPresenter, TextLayoutTrimming>.Create(nameof(TextTrimming), TextLayoutTrimming.None, propertyChanged: static (part, _, _) => part.UpdateTextTrimming());
    public TextLayoutTrimming TextTrimming { get => GetValue(TextTrimmingProperty); set => SetValue(TextTrimmingProperty, value); }
    private readonly object _textFormat = new();
    private IDrawingHeaderContentPresentationContext? _context;
    protected override object? PresentationContent => _context?.IsActive == true ? _context.Content : null;
    protected override IDrawingDataTemplate? PresentationTemplate => _context?.IsActive == true ? _context.ContentTemplate : null;
    public IDisposable Attach(IDrawingHeaderContentPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingHeaderContentPresenter));
        Clear(); _context = context;
        try { Synchronize(); return new Lease(this, context); } catch { _context = null; Clear(); throw; }
    }
    private sealed class Lease(DrawingHeaderContentPresenter owner, IDrawingHeaderContentPresentationContext context) : IDisposable
    { public void Dispose() { if (ReferenceEquals(owner._context, context)) { owner._context = null; owner.Clear(); } } }
    public void Clear() => Present(null);
    public void Synchronize() { if (!IsDisposed && _context?.IsActive == true) { RefreshPresentation(); UpdateTextTrimming(); } }
    private void UpdateTextTrimming()
    {
        if (_context?.IsActive == true && _context.ContentTemplate is null && _context.Content is not IDrawingElement && PresentedContent is DrawingTextBlock text)
            text.SetValueFromProvider(DrawingTextBlock.TrimmingProperty, TextTrimming, BindableValuePriority.Template, _textFormat);
    }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
