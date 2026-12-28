using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.WinUI.Rendering;

public sealed partial class Win2DRasterRenderer
{
    private sealed partial class RasterSurface : IRenderSurfaceGpuFeature, ICompositionSurfaceInteropFeature
    {
        private readonly int _gpuThreadId = Environment.CurrentManagedThreadId;
        private Guid _gpuDeviceId = Guid.NewGuid();
        private readonly HashSet<IGpuSurfaceLease> _gpuSurfaces = new();
        private long _gpuBytes;
        private bool _gpuDisposed;
        public GpuBackend GpuBackend => GpuBackend.Direct3D;
        public Guid DeviceId => _gpuDeviceId;
        private void CheckGpuThread()
        { if (_gpuThreadId != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Win2D device belongs to its UI thread."); }
        public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight)
        {
            CheckGpuThread();
            if (_gpuDisposed) throw new ObjectDisposedException(nameof(RasterSurface));
            var info = Info;
            var descriptor = new GpuSurfaceDescriptor(GpuBackend, DeviceId, info.Generation, pixelWidth, pixelHeight,
                scaleX: info.ScaleX, scaleY: info.ScaleY);
            if (_gpuSurfaces.Count >= 64 || descriptor.EstimatedBytes > _maximumFrameBytes - _gpuBytes)
                throw new InvalidOperationException("GPU surface budget exceeded.");
            var target = new CanvasRenderTarget(_device, pixelWidth, pixelHeight, 96,
                Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized, CanvasAlphaMode.Premultiplied);
            GpuSurfaceLease<CanvasRenderTarget>? lease = null;
            lease = new(descriptor, target, resource =>
            {
                try { resource.Dispose(); }
                finally { _gpuSurfaces.Remove(lease!); _gpuBytes -= descriptor.EstimatedBytes; }
            }, () => !_gpuDisposed && IsAvailable && CanImport(descriptor), new OrderedGpuQueueSynchronization());
            _gpuSurfaces.Add(lease); _gpuBytes += descriptor.EstimatedBytes; return lease;
        }
        public bool CanImport(GpuSurfaceDescriptor descriptor)
        {
            CheckGpuThread();
            return !_gpuDisposed && descriptor.Backend == GpuBackend && descriptor.DeviceId == DeviceId && descriptor.QueueId == DeviceId &&
                descriptor.Generation == Info.Generation && descriptor.Format == GpuPixelFormat.Bgra8 &&
                descriptor.AlphaMode == GpuAlphaMode.Premultiplied && descriptor.ColorSpace == GpuColorSpace.Srgb &&
                descriptor.Origin == GpuSurfaceOrigin.TopLeft;
        }
        private void ReleaseGpuSurfaces()
        {
            CheckGpuThread();
            foreach (var lease in _gpuSurfaces.ToArray()) lease.Dispose();
        }
        private void DisposeGpuResources() { _gpuDisposed = true; ReleaseGpuSurfaces(); }
    }
}
