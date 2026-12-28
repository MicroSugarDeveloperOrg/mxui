namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Actual session capabilities, not theoretical platform capabilities.</summary>
public sealed class CompositionCapabilities
{
    public static CompositionCapabilities Shared { get; } = new("Shared command replay");
    public string Backend { get; }
    public bool RetainedContent { get; }
    public bool DirectPresentation { get; }
    public bool IndependentAnimations { get; }
    public bool GpuSurfaceImport { get; }
    public CompositionCapabilities(string backend, bool retainedContent = true,
        bool directPresentation = false, bool independentAnimations = false, bool gpuSurfaceImport = false)
    {
        Backend = backend ?? throw new ArgumentNullException(nameof(backend));
        RetainedContent = retainedContent; DirectPresentation = directPresentation;
        IndependentAnimations = independentAnimations; GpuSurfaceImport = gpuSurfaceImport;
    }
}

/// <summary>Optional native consumer. Must not read controls or retain drawing sessions.
/// Commit replaces the previous pending frame; implementations must bound their queues.</summary>
public interface ICompositionBackend : IDisposable
{
    CompositionCapabilities Capabilities { get; }
    void Commit(CompositionFrame frame);
}
