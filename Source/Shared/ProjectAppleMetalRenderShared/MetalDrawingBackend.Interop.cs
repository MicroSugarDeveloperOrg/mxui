using Metal;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;

internal sealed unsafe partial class MetalDrawingBackend : IMetalGpuCompositionFeature
{
    private readonly MetalInteropLifetimes _interop = new();
    public nint NativeDevice { get { Check(); return Device.Handle; } }
    public nint NativeQueue { get { Check(); return Queue.Handle; } }
    public IDisposable OwnGpuInterop(Action release) { Check(); return _interop.Own(release); }
    internal void DrainGpuInterop() { if (Frame is null) _interop.Drain(); }
    public (int Width, int Height) GetGpuSurfaceSize(GpuSurfaceWriteFrame writing)
    {
        Check(); ArgumentNullException.ThrowIfNull(writing);
        var target = writing.GetResource<MetalTriangleDevice.Target>();
        if (target.Owner != Triangles || target.Retired || target.Aborted) throw new NotSupportedException("Use a live native Metal output lease.");
        return (checked((int)target.Color.Width), checked((int)target.Color.Height));
    }
    public void WithGpuSurfaceTarget(GpuSurfaceWriteFrame writing,
        Action<IMTLCommandBuffer, IMTLTexture> encode, Action<bool> publication)
    {
        Check(); ArgumentNullException.ThrowIfNull(writing);
        ArgumentNullException.ThrowIfNull(encode); ArgumentNullException.ThrowIfNull(publication);
        var frame = Frame ?? throw new InvalidOperationException("Encode inside the native Metal frame.");
        var target = writing.GetResource<MetalTriangleDevice.Target>();
        if (target.Owner != Triangles || target.Retired || target.Aborted ||
            target.Color.Device.Handle != Device.Handle || target.Color.PixelFormat != MTLPixelFormat.BGRA8Unorm)
            throw new NotSupportedException("Use a current same-device native Metal output lease.");
        Active?.Flush();
        // Observe before encoding: partial encoder/producer failure must also
        // discard the output and resolve any already-produced Vulkan handoff.
        frame.ObserveSubmission(submitted =>
        {
            if (!submitted) target.Aborted = true;
            publication(submitted);
        });
        try { encode(frame.PrepareExternalEncoding(), target.Color); }
        catch { target.Aborted = true; frame.Publication.Abort(); throw; }
    }
}
