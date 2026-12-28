using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    /// <summary>Layout and render an unmounted scene without a native host. Does not own this scene or backend.
    /// UI-thread only. By default each root fills the viewport (use a layout panel for multiple children).
    /// Pass arrangeRoots=false to preserve explicitly positioned root rectangles. Detaching the renderer
    /// closes open popups and notices and ends input sessions. Controls, data and styles remain owned by
    /// the caller. Use <see cref="CaptureToImage"/> for an already mounted scene. The scene then lays out text
    /// with this backend and scale until it is mounted; see <see cref="SetDetachedTextBackend"/>.</summary>
    public DrawingImage RenderToImage(IDrawingSnapshotFeature backend, DrawingSnapshotOptions options, bool arrangeRoots = true)
    {
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        if (options is null) throw new ArgumentNullException(nameof(options));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (_rendererAttached) throw new InvalidOperationException("Use CaptureToImage for a mounted scene.");
        if (_renderingToImage) throw new InvalidOperationException("RenderToImage cannot be nested in the same scene.");
        RetireDetachedText();
        DrawingImage image;
        _renderingToImage = true;
        try
        {
            if (arrangeRoots)
                foreach (var root in Children)
                {
                    root.Measure(options.SurfaceInfo.LogicalSize.Width, options.SurfaceInfo.LogicalSize.Height);
                    root.Arrange(new Rect(options.SurfaceInfo.LogicalSize));
                }
            image = DrawingOffscreenRenderer.Render(CreateRenderer(), backend, options);
        }
        finally { _renderingToImage = false; }
        // Text queries on the unmounted scene keep using the backend and scale of this image.
        if (!IsDisposed && !_rendererAttached) SetDetachedTextBackend(backend, options.SurfaceInfo.ScaleX);
        return image;
    }

    /// <summary>Render an unmounted scene into a borrowed vector destination. UI-thread only; does not own the context.</summary>
    public void DrawToContext(IDrawingContext context,Size size,bool arrangeRoots=true)
    {
        if(context is null)throw new ArgumentNullException(nameof(context));if(IsDisposed)throw new ObjectDisposedException(nameof(DrawingScene));if(_rendererAttached)throw new InvalidOperationException("A vector export requires an unmounted scene.");
        if(double.IsNaN(size.Width)||double.IsNaN(size.Height)||size.Width<=0||size.Height<=0||size.Width>int.MaxValue||size.Height>int.MaxValue)throw new ArgumentOutOfRangeException(nameof(size));
        if(arrangeRoots)foreach(var root in Children){root.Measure(size.Width,size.Height);root.Arrange(new Rect(size));}
        DrawingOffscreenRenderer.Draw(CreateRenderer(),context,new RenderSurfaceInfo(size,(int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height),1,0));
    }

    /// <summary>Capture a region of an already laid-out scene. Does not resize, detach, advance time,
    /// change focus or present the live host. Coordinates are scene DIPs. Native child views are excluded.</summary>
    public DrawingImage CaptureToImage(IDrawingSnapshotFeature backend, Rect region,
        double scaleX = 1, double scaleY = 1, long maximumPixelBytes = 256L * 1024 * 1024)
    {
        if (backend is null) throw new ArgumentNullException(nameof(backend));
        if (IsDisposed) throw new ObjectDisposedException(nameof(DrawingScene));
        if (_activeSceneRenderer is not { } renderer) throw new InvalidOperationException("A mounted, laid-out scene is required.");
        if (IsRendering || _detachingRenderer || _pendingRendererCleanup) throw new InvalidOperationException("Cannot capture during rendering or cleanup.");
        if (double.IsNaN(region.X) || double.IsInfinity(region.X) || double.IsNaN(region.Y) || double.IsInfinity(region.Y) ||
            double.IsInfinity(region.Right) || double.IsInfinity(region.Bottom)) throw new ArgumentOutOfRangeException(nameof(region));
        var options = new DrawingSnapshotOptions(new Size(region.Width, region.Height), scaleX, scaleY, maximumPixelBytes);
        return renderer.CaptureRegion(backend, region, options.SurfaceInfo);
    }
}
