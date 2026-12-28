namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional bounded alpha-mask capability. Paint any supported Brush through the
/// ordinary fill APIs inside the returned scope; disposing intersects the paint with the mask.
/// The scope preserves the existing transform/clip and is owned by the current drawing session.</summary>
public interface ITextMaskDrawingContext : IDrawingContext
{
    DrawingPaintMask PushTextMask(TextLayout layout, Point origin, Rect bounds);
}

/// <summary>Backend-owned paint target for a mask. The context may be a compatible
/// offscreen target; callers must paint through this context and close the scope in LIFO order.</summary>
public sealed class DrawingPaintMask : IDrawingState
{
    private readonly IDrawingContext _context;
    private IDrawingState? _state;
    public IDrawingContext Context => _state is null ? throw new ObjectDisposedException(nameof(DrawingPaintMask)) : _context;
    public DrawingPaintMask(IDrawingContext context,IDrawingState state)
    { _context=context??throw new ArgumentNullException(nameof(context));_state=state??throw new ArgumentNullException(nameof(state)); }
    public void Dispose(){if(_state is not { } state)return;state.Dispose();_state=null;}
}
