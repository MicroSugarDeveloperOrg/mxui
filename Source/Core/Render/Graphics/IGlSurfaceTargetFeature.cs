using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional current-context GPU import hook. The backend flushes pending draws,
/// binds its target and restores native state afterwards. The callback must not read pixels
/// or retain the target. Owned native resources retire with the context, including context loss.</summary>
public interface IGlSurfaceTargetFeature : IRenderSurfaceFeature
{
    bool IsOpenGles { get; }
    /// <summary>Resolves against this backend's native GL implementation. Call only with its context current.
    /// Returns zero for unavailable functions; never load a different GL implementation for interop.</summary>
    nint GetProcAddress(string name);
    void WithTarget(GpuSurfaceWriteFrame target, Action<int, int> draw);
    IDisposable OwnResources(Action releaseWithContext, Action abandonWithoutContext);
}
