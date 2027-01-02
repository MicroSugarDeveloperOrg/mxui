namespace MicroSugar.Mxui.Rendering;

/// <summary>Routes an entire existing renderer (including DrawingScene) through an explicitly
/// registered GPU 2D backend. Input, layout and frame scheduling remain platform-owned.
/// Absence of the backend is an error, not implicit software fallback or 3D initialization.</summary>
public sealed class GpuDrawingRenderer : IRenderSurfaceRenderer, IRenderSurfaceContentChangeSource
{
    private readonly IRenderSurfaceRenderer _inner;
    event EventHandler? IRenderSurfaceContentChangeSource.ContentChanged
    {
        add { if (_inner is IRenderSurfaceContentChangeSource source) source.ContentChanged += value; }
        remove { if (_inner is IRenderSurfaceContentChangeSource source) source.ContentChanged -= value; }
    }
    internal void EnsureFallbackChangeSubscribed()
    {
        if (_inner is GpuSurfaceRenderer gpu) gpu.EnsureFallbackChangeSubscribed();
        else if (_inner is GpuDrawingRenderer nested) nested.EnsureFallbackChangeSubscribed();
    }
    private DrawingSurface? _surface;
    public GpuDrawingRenderer(IRenderSurfaceRenderer inner)
        => _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    public void Attach(IRenderSurface surface)
    {
        if (surface is null) throw new ArgumentNullException(nameof(surface));
        if (_surface is not null) throw new InvalidOperationException("GPU renderer is already attached.");
        var feature = surface.GetFeature<IRenderSurfaceGpuDrawingFeature>()
            ?? throw new NotSupportedException("This host has no explicit GPU 2D drawing backend.");
        var adapted = new DrawingSurface(surface, feature);
        try { _inner.Attach(adapted); _surface = adapted; }
        catch (Exception attachError)
        {
            try { _inner.Detach(); }
            catch (Exception detachError) { throw new AggregateException("GPU attach and rollback both failed.", attachError, detachError); }
            throw;
        }
    }
    public void Resize(RenderSurfaceInfo info)
    {
        var surface = _surface ?? throw new InvalidOperationException("GPU renderer is not attached.");
        if (surface.Frame is not null) throw new InvalidOperationException("Cannot resize during GPU drawing.");
        surface.InfoOverride = info ?? throw new ArgumentNullException(nameof(info));
        surface.Feature.ResizeGpuDrawing(info);
        _inner.Resize(info);
    }
    public void Render(RenderFrame frame)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        var surface = _surface ?? throw new InvalidOperationException("GPU renderer is not attached.");
        if (surface.Frame is not null) throw new InvalidOperationException("GPU drawing cannot be reentered.");
        // Culling and clearing must use the same retention promise. HardwareCanvas requires
        // complete frames; forwarding partial damage would permanently erase untouched controls.
        var actual = !surface.Feature.PreservesContents && frame.Damage is not null
            ? new RenderFrame(frame.Number, frame.Timestamp, frame.Delta, null) : frame;
        surface.Frame = actual;
        try { _inner.Render(actual); }
        finally { surface.Frame = null; }
    }
    public void Detach()
    {
        var surface = _surface;
        if (surface is null) return;
        if (surface.Frame is not null) throw new InvalidOperationException("Cannot detach during GPU drawing.");
        try { _inner.Detach(); }
        finally { _surface = null; }
    }
    private sealed class DrawingSurface(IRenderSurface host, IRenderSurfaceGpuDrawingFeature feature)
        : IRenderSurface, IDrawingSurfaceFeature
    {
        internal readonly IRenderSurfaceGpuDrawingFeature Feature = feature;
        internal RenderFrame? Frame;
        internal RenderSurfaceInfo? InfoOverride;
        public bool IsAvailable => host.IsAvailable;
        public RenderSurfaceInfo Info => InfoOverride ?? host.Info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => typeof(TFeature) == typeof(IDrawingSurfaceFeature) ? (TFeature)(object)this :
                typeof(TFeature) == typeof(IRenderSurfaceTextLayoutFeature) ? Feature as TFeature : host.GetFeature<TFeature>();
        public IDrawingSession BeginDraw()
            => Feature.BeginGpuDraw(Info, Frame ?? throw new InvalidOperationException("Draw only during a GPU frame."));
    }
}

public static class GpuDrawingRenderExtensions
{
    public static IRenderSurfaceRenderer UseGpu2DRender(this IRenderSurfaceRenderer renderer)
        => new GpuDrawingRenderer(renderer);
}
