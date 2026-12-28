namespace MicroSugar.Mxui.Rendering.Hosting;

/// <summary>Drawing content that can show native views above its surface (DrawingScene).</summary>
public interface IDrawingNativeOverlaySource
{
    void SetNativeOverlayHost(IDrawingNativeOverlayHost? host);
}

/// <summary>Supplied by the DrawingContentView adapter while its surface is attached and loaded.</summary>
public interface IDrawingNativeOverlayHost
{
    /// <summary>The native view that owns the surface. Native content inside the drawing tree uses it as
    /// its native ancestor, so window/root lookups along the IVirtualView parent chain keep working.</summary>
    IView OwnerView { get; }

    INativeOverlaySlot CreateSlot();
}

internal sealed class DrawingNativeOverlayHost(IView owner, IRenderSurfaceNativeOverlayFeature feature) : IDrawingNativeOverlayHost
{
    public IView OwnerView { get; } = owner;
    public INativeOverlaySlot CreateSlot() => feature.CreateSlot();
}
