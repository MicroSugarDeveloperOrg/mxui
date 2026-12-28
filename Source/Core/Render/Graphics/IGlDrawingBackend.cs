namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional 2D commands against the host's current GL/GLES context.
/// The host owns current-context selection and presentation; the backend owns
/// its resources. This base interface does not advertise texture interop; query an optional IGpuTriangleSurfaceFeature separately.</summary>
public interface IGlDrawingBackend : IDisposable
{
    string BackendName { get; }
    string Renderer { get; }
    long TextureBytes { get; }
    IAbortableDrawingSession BeginDraw(RenderSurfaceInfo info, IDrawingGlyphRasterizer text, object layoutOwner);
    /// <summary>Forget old handles without making GL calls after context loss.</summary>
    void Abandon();
}

/// <summary>A backend which seals sessions before the host publishes the frame.
/// CompleteFrame(false) cancels a sealed frame after a later callback failure.</summary>
public interface IDeferredGlDrawingBackend : IGlDrawingBackend
{
    void CompleteFrame(bool publish);
}

/// <summary>Host-verified publication target. Zero explicitly selects the current native
/// window framebuffer; its actual storage precision must still be checked by the backend.</summary>
public interface IExplicitGlFramePublisher : IDeferredGlDrawingBackend
{
    void CompleteFrame(bool publish, uint framebuffer, bool topLeft);
}
