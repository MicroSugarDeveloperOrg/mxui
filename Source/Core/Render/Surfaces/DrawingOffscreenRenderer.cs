namespace MicroSugar.Mxui.Rendering;

/// <summary>Headless, single-frame rendering. The caller supplies an unattached renderer and an explicit
/// snapshot backend; no native window, GL context, host presentation or renderer-mode switch is performed.</summary>
public static class DrawingOffscreenRenderer
{
    /// <summary>Wraps a snapshot backend for bounded glass sampling without enabling full surface
    /// snapshots. Return this feature when its exact runtime type is requested by the scene.</summary>
    public static IRenderSurfaceFeature CreateBackdropFeature(IDrawingSnapshotFeature backend) =>
        new GlassSnapshotFeature(backend ?? throw new ArgumentNullException(nameof(backend)));

    public static DrawingImage Render(IRenderSurfaceRenderer renderer, IDrawingSnapshotFeature backend,
        DrawingSnapshotOptions options)
    {
        if (renderer is null) throw new ArgumentNullException(nameof(renderer));
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        if (options is null) throw new ArgumentNullException(nameof(options));
        var surface = new Surface(options.SurfaceInfo, backend);
        // Attach failure belongs to the renderer's partial-allocation contract. Do not detach
        // an already mounted renderer when Attach rejects this surface.
        renderer.Attach(surface);
        Exception? renderingError = null;
        try
        {
            renderer.Resize(surface.Info);
            var image = backend.Capture(surface.Info, context =>
            {
                surface.Context = context;
                try { renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero)); }
                finally { surface.Context = null; }
            });
            if (image.PixelWidth != surface.Info.PixelWidth || image.PixelHeight != surface.Info.PixelHeight)
                throw new InvalidOperationException("Snapshot backend returned unexpected dimensions.");
            return image;
        }
        catch (Exception error) { renderingError = error; throw; }
        finally
        {
            try { renderer.Detach(); }
            catch when (renderingError is not null) { /* Preserve the original paint failure after attempting cleanup. */ }
        }
    }
    /// <summary>Render an unattached renderer to a borrowed vector/recording context. No pixels are allocated or returned.</summary>
    public static void Draw(IRenderSurfaceRenderer renderer,IDrawingContext context,RenderSurfaceInfo info)
    {
        if(renderer is null||context is null||info is null)throw new ArgumentNullException();var surface=new Surface(info);renderer.Attach(surface);Exception? failure=null;
        try{renderer.Resize(info);using var state=context.Save();context.ClipRectangle(new Rect(info.LogicalSize));surface.Context=context;renderer.Render(new RenderFrame(1,TimeSpan.Zero,TimeSpan.Zero));}
        catch(Exception error){failure=error;throw;}
        finally{surface.Context=null;try{renderer.Detach();}catch when(failure is not null){}}
    }
    private sealed class Surface(RenderSurfaceInfo info, IDrawingSnapshotFeature? snapshot = null) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly GlassSnapshotFeature? _backdrop = snapshot is null ? null : new(snapshot);
        public IDrawingContext? Context;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature
            => typeof(TFeature) == typeof(IDrawingSurfaceFeature) ? (TFeature)(object)this :
               typeof(TFeature) == typeof(GlassSnapshotFeature) ? _backdrop as TFeature : null;
        public IDrawingSession BeginDraw() => new Session(Context ?? throw new InvalidOperationException("Capture is not active."));
    }
    private sealed class Session(IDrawingContext context) : IDrawingSession
    {
        // The snapshot backend owns and completes the enclosing session.
        public IDrawingContext Context => context;
        public void Dispose() { }
    }
}
