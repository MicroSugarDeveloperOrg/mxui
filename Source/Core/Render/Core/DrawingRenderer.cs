namespace MicroSugar.Mxui.Rendering;

/// <summary>Adapts platform-independent drawing code to the surface lifecycle.
/// Does not own the borrowed feature. Draw exceptions flow to the existing RenderFailed mechanism.</summary>
public sealed class DrawingRenderer : IRenderSurfaceRenderer
{
    private readonly Action<IDrawingContext, RenderSurfaceInfo, RenderFrame> _draw;
    private IDrawingSurfaceFeature? _feature;
    private RenderSurfaceInfo? _info;
    private bool _rendering;

    public DrawingRenderer(Action<IDrawingContext, RenderSurfaceInfo, RenderFrame> draw)
        => _draw = draw ?? throw new ArgumentNullException(nameof(draw));

    public void Attach(IRenderSurface surface)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (_feature != null) throw new InvalidOperationException("Renderer is already attached.");
        _feature = surface.GetFeature<IDrawingSurfaceFeature>()
            ?? throw new NotSupportedException("Surface does not provide a 2D drawing backend.");
    }

    public void Resize(RenderSurfaceInfo info)
    {
        if (_rendering) throw new InvalidOperationException("Cannot resize during drawing.");
        if (_feature is null) throw new InvalidOperationException("Renderer is not attached.");
        _info = info ?? throw new ArgumentNullException(nameof(info));
    }

    public void Render(RenderFrame frame)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        if (_feature is null || _info is null) throw new InvalidOperationException("Attach and Resize must precede Render.");
        if (_rendering) throw new InvalidOperationException("Drawing cannot be reentered.");
        _rendering = true;
        try
        {
            IDrawingSession session;
            using (RenderPerformanceDiagnostics.Begin("Drawing.Session.Begin", nameof(DrawingRenderer)))
                session = _feature.BeginDraw();
            try
            {
                // A retained native buffer can expand damage while being locked (Android).
                // Rebuild every pixel in that repair region, not just the caller's original clip.
                if (frame.Damage is not null && session is IDrawingSessionDamage repair &&
                    repair.RepaintBounds != frame.Damage)
                    frame = new RenderFrame(frame.Number, frame.Timestamp, frame.Delta, repair.RepaintBounds, frame.DisplayTiming);
                _draw(session.Context, _info, frame);
            }
            catch (Exception drawError)
            {
                try
                {
                    if (session is IAbortableDrawingSession abortable) abortable.Abort();
                    else session.Dispose();
                }
                catch (Exception endError)
                {
                    throw new AggregateException("Drawing and session completion both failed.", drawError, endError);
                }
                throw;
            }
            // Do not retry a failed submission: some backends may already have presented it.
            using (RenderPerformanceDiagnostics.Begin("Drawing.Session.End", nameof(DrawingRenderer)))
                session.Dispose();
        }
        finally { _rendering = false; }
    }

    public void Detach()
    {
        if (_rendering) throw new InvalidOperationException("Cannot detach during drawing.");
        _feature = null;
        _info = null;
    }
}
