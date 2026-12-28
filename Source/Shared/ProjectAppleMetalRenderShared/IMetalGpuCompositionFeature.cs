using Metal;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;

/// <summary>Optional native Metal 2D interop on the owning UI thread. Native
/// handles, textures and command buffers are borrowed and must not be disposed.
/// Writes are encoded in the enclosing frame, after preceding 2D draws. The
/// publication callback runs once after native submission or discard; encoding
/// alone is not submission. Owned interop is retired after that decision.</summary>
public interface IMetalGpuCompositionFeature : IRenderSurfaceFeature
{
    nint NativeDevice { get; }
    nint NativeQueue { get; }
    /// <summary>Inspect a live output on its owner without encoding or observing a frame.</summary>
    (int Width, int Height) GetGpuSurfaceSize(GpuSurfaceWriteFrame target);
    void WithGpuSurfaceTarget(GpuSurfaceWriteFrame target,
        Action<IMTLCommandBuffer, IMTLTexture> encode, Action<bool> publication);
    IDisposable OwnGpuInterop(Action release);
}
