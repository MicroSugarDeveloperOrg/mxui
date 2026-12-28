namespace MicroSugar.Mxui.Rendering;

public interface IRenderSurfaceFeature { }

// Hosts whose independent target is attached asynchronously report readiness on the UI thread.
internal interface IDeferredCompositionSurface : IRenderSurface
{
    bool IsCompositionPending { get; }
    event EventHandler? StateChanged;
}

/// <summary>Features are borrowed and valid only while the surface's generation is current.</summary>
public interface IRenderSurface
{
    bool IsAvailable { get; }
    RenderSurfaceInfo Info { get; }
    TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature;
}
