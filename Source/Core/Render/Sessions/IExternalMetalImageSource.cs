namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional immutable BGRA8 Metal image import, without referencing an Apple binding assembly.</summary>
public interface IExternalMetalImageSource
{
    IExternalMetalImageLease Acquire(nint nativeDevice);
}
/// <summary>Optional producer-queue dependency. Called before submitting consumer sampling.
/// Implementations enqueue GPU waits and never block the CPU for producer completion.</summary>
public interface IExternalMetalImageSynchronization
{
    void PrepareForQueue(nint nativeCommandQueue);
}
/// <summary>Keeps the decoder image alive while Metal samples it. NativeTexture is borrowed.
/// RetireAfterQueue enqueues release after all preceding work on that same native queue;
/// it transfers ownership and never waits on the CPU. Dispose is for unsubmitted work only.</summary>
public interface IExternalMetalImageLease : IDisposable
{
    nint NativeTexture { get; }
    void RetireAfterQueue(nint nativeCommandQueue);
}
