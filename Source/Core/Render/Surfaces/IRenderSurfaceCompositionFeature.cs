using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional platform composition session factory. Caller owns each returned session.</summary>
public interface IRenderSurfaceCompositionFeature : IRenderSurfaceFeature
{
    CompositionCapabilities CompositionCapabilities { get; }
    MxuiCompositor CreateCompositor();
}

/// <summary>Shared retained command backend, bound to the host's current generation.</summary>
public sealed class SharedSurfaceCompositionFeature : IRenderSurfaceCompositionFeature
{
    private readonly IRenderSurface _surface;
    public CompositionCapabilities CompositionCapabilities { get; }
    public SharedSurfaceCompositionFeature(IRenderSurface surface, string backend, bool directPresentation = false, bool gpuSurfaceImport = false)
    { _surface = surface ?? throw new ArgumentNullException(nameof(surface)); CompositionCapabilities = new(backend, directPresentation: directPresentation, gpuSurfaceImport: gpuSurfaceImport); }
    public MxuiCompositor CreateCompositor()
    {
        if (!_surface.IsAvailable) throw new InvalidOperationException("Composition requires an available surface.");
        var interop = _surface.GetFeature<ICompositionSurfaceInteropFeature>();
        var generation = _surface.Info.Generation;
        return new(generation, new Backend(CompositionCapabilities), interop is null ? null : descriptor =>
            _surface.IsAvailable && _surface.Info.Generation == generation && interop.CanImport(descriptor));
    }
    private sealed class Backend(CompositionCapabilities capabilities) : ICompositionBackend
    {
        public CompositionCapabilities Capabilities => capabilities;
        // Presentation is driven by the existing drawing renderer; no second presenter.
        public void Commit(CompositionFrame frame) { }
        public void Dispose() { }
    }
}
