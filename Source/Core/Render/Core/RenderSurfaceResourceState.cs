namespace MicroSugar.Mxui.Rendering;

// Geometry changes resize the renderer; only resource-lifetime changes detach it.
// Native bindings remain in the host; this shared policy is tested without a device.
internal sealed class RenderSurfaceResourceState
{
    private long _nativeGeneration = -1;
    private bool _available;
    internal RenderSurfaceInfo Info { get; private set; } = new(Size.Zero, 0, 0, 1, 0);

    internal bool Update(RenderSurfaceInfo next, bool available, bool invalidate = false)
    {
        var reset = invalidate || _nativeGeneration != next.Generation || _available != available ||
            Info.ScaleX != next.ScaleX || Info.ScaleY != next.ScaleY;
        var changed = reset || Info.LogicalSize != next.LogicalSize ||
            Info.PixelWidth != next.PixelWidth || Info.PixelHeight != next.PixelHeight;
        if (!changed) return false;
        _nativeGeneration = next.Generation;
        _available = available;
        Info = new(next.LogicalSize, next.PixelWidth, next.PixelHeight, next.ScaleX, next.ScaleY,
            reset ? checked(Info.Generation + 1) : Info.Generation);
        return true;
    }
}
