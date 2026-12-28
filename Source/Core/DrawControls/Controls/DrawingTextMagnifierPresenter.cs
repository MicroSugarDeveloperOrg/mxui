using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Borrowed text replay. The template owns its dimensions, clip and marker appearance.</summary>
public class DrawingTextMagnifierPresenter : DrawingControl, IDrawingTextMagnifierPresenter
{
    public static readonly BindableProperty<DrawingTextMagnifierPresenter, Brush?> CaretBrushProperty =
        BindableProperty<DrawingTextMagnifierPresenter, Brush?>.Create(nameof(CaretBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? CaretBrush { get => GetValue(CaretBrushProperty); set => SetValue(CaretBrushProperty, value); }
    private IDrawingTextMagnifierPresentationContext? _context;
    public DrawingTextMagnifierPresenter() => IsHitTestVisible = false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (_context is not { IsActive: true } presentation) return;
        using var state = context.Save();
        var viewport = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        context.ClipRectangle(viewport);
        if (presentation.TryDraw(context, this, viewport, out var caret) && !IsDisposed && presentation.IsActive && CaretBrush is { } brush)
            DrawingBrushPainter.FillRectangle(context, caret, brush);
    }
    public IDisposable Attach(IDrawingTextMagnifierPresentationContext context)
    {
        if (context is null) throw new ArgumentNullException(nameof(context));
        if (IsDisposed || !context.IsActive) throw new ObjectDisposedException(nameof(DrawingTextMagnifierPresenter));
        if (_context is not null) throw new InvalidOperationException("Presenter is already attached.");
        _context = context; return new Attachment(this, context);
    }
    private sealed class Attachment(DrawingTextMagnifierPresenter presenter, IDrawingTextMagnifierPresentationContext context) : IDisposable
    {
        private DrawingTextMagnifierPresenter? _presenter = presenter;
        public void Dispose()
        { var current = _presenter; _presenter = null; if (current is not null && ReferenceEquals(current._context, context)) current._context = null; }
    }
    protected override void OnDispose() { _context = null; base.OnDispose(); }
}
