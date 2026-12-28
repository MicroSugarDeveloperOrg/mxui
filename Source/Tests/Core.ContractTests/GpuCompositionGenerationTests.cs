using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class GpuCompositionGenerationTests
{
    private sealed class Surface : IRenderSurface, ICompositionSurfaceInteropFeature
    {
        internal readonly Guid Device = Guid.NewGuid(), Queue = Guid.NewGuid();
        internal long DeviceGeneration = 3;
        public bool IsAvailable { get; set; } = true;
        public RenderSurfaceInfo Info { get; set; } = new(new Size(16, 16), 16, 16, 1, 9);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public bool CanImport(GpuSurfaceDescriptor descriptor)
            => new GraphicsDeviceIdentity(GpuBackend.Direct3D, Device, Queue, DeviceGeneration).Owns(descriptor);
        internal IGpuSurfaceLease Lease(long? generation = null, Guid? queue = null)
            => new GpuSurfaceLease<object>(new(GpuBackend.Direct3D, Device, generation ?? DeviceGeneration, 16, 16,
                GpuPixelFormat.Bgra8, GpuAlphaMode.Premultiplied, GpuColorSpace.Srgb, GpuSurfaceOrigin.TopLeft, 1, 1, queue ?? Queue),
                new(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
    }
    [TestMethod]
    public void IndependentHostAndDeviceGenerationsDoNotRejectAValidTexture()
    {
        var surface = new Surface();
        var feature = new SharedSurfaceCompositionFeature(surface, "Test GPU", gpuSurfaceImport: true);
        using var compositor = feature.CreateCompositor();
        using var texture = surface.Lease();
        var visual = compositor.CreateGpuSurfaceVisual(); visual.Surface = texture;
        Assert.AreEqual(9L, compositor.Generation); Assert.AreEqual(3L, texture.Descriptor.Generation);
        using var otherQueue = surface.Lease(queue: Guid.NewGuid());
        Assert.ThrowsExactly<InvalidOperationException>(() => visual.Surface = otherQueue);
        surface.DeviceGeneration++;
        Assert.ThrowsExactly<InvalidOperationException>(() => visual.Surface = texture);
        using var next = surface.Lease(); visual.Surface = next;
    }
    [TestMethod]
    public void ExpiredOrUnavailablePresentationStillRejectsImportOnAnUnchangedDevice()
    {
        var surface = new Surface();
        var feature = new SharedSurfaceCompositionFeature(surface, "Test GPU", gpuSurfaceImport: true);
        using var compositor = feature.CreateCompositor(); using var texture = surface.Lease();
        var visual = compositor.CreateGpuSurfaceVisual(); visual.Surface = texture;
        surface.IsAvailable = false;
        Assert.ThrowsExactly<InvalidOperationException>(() => visual.Surface = texture);
        surface.IsAvailable = true;
        surface.Info = new(new Size(16, 16), 16, 16, 1, 10);
        Assert.ThrowsExactly<InvalidOperationException>(() => visual.Surface = texture);
        using var next = feature.CreateCompositor(); next.CreateGpuSurfaceVisual().Surface = texture;
    }
}
