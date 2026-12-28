using MicroSugar.Mxui.Animations;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene
{
    internal List<DrawingConnectedFlight> ConnectedFlights { get; } = new();

    // A moving element is drawn by its flight, not at its place.
    private bool IsInFlight(IDrawingElement element)
    {
        foreach (var flight in ConnectedFlights) if (flight.Hides(element)) return true;
        return false;
    }

    internal bool IsConnectedTarget(DrawingElement element)
    {
        if (element.IsDisposed || element.LayoutRect.Width <= 0 || element.LayoutRect.Height <= 0) return false;
        for (IDrawingElement? node = element; node is not null; node = node.VisualParent)
        {
            if (!node.IsVisible || node.IsDisposed) return false;
            if (ReferenceEquals(node, this)) return true;
        }
        return false;
    }

    internal Rect ConnectedBounds(DrawingElement element)
    {
        var transform = DrawingTransform.Identity;
        for (IDrawingElement? node = element; node is not null && !ReferenceEquals(node, this); node = node.VisualParent)
            transform = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y).Concat(TransformOf(node)).Concat(transform);
        return DrawingEffectBounds.Transform(transform, new Rect(0, 0, element.LayoutRect.Width, element.LayoutRect.Height));
    }

    internal (DrawingImage? Image, Rect Bounds)? CaptureConnected(DrawingElement source)
    {
        if (IsDisposed || IsRendering || _detachingRenderer || _pendingRendererCleanup || _activeSceneRenderer is not { } renderer ||
            SurfaceInfo is not { } surface || !IsConnectedTarget(source)) return null;
        var bounds = ConnectedBounds(source);
        if (GetRenderFeature<GlassSnapshotFeature>()?.Backend is not { } backend) return (null, bounds);
        var size = new Size(source.LayoutRect.Width, source.LayoutRect.Height);
        var info = new RenderSurfaceInfo(size, Math.Max(1, (int)Math.Ceiling(size.Width * surface.ScaleX)),
            Math.Max(1, (int)Math.Ceiling(size.Height * surface.ScaleY)), surface.ScaleX, surface.ScaleY, surface.Generation);
        // A picture larger than the window is not what a connected animation is for.
        if ((long)info.PixelWidth * info.PixelHeight > 4L * Math.Max(1, surface.PixelWidth) * Math.Max(1, surface.PixelHeight)) return (null, bounds);
        return (renderer.CaptureElement(backend, source, info), bounds);
    }

    internal bool TryStartConnected(string key, DrawingImage? image, Rect from, DrawingElement target, TimeSpan duration,
        IAnimationEasing easing, IReadOnlyList<DrawingElement>? others)
    {
        if (IsDisposed || IsRendering || _activeSceneRenderer is null || !IsConnectedTarget(target)) return false;
        var moving = others?.Where(element => !ReferenceEquals(element, target) && ReferenceEquals(element.VisualRoot, this)).Distinct().ToArray() ?? [];
        new DrawingConnectedFlight(this, key, image, from, target, duration, easing, moving).Start();
        return true;
    }

    internal void PaintConnected(IDrawingContext context, DrawingElement element)
    {
        if (SurfaceInfo is { } info) _activeSceneRenderer?.PaintInline(context, element, info);
    }
}
