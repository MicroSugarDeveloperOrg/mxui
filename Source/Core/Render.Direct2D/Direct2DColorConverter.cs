using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;

namespace MicroSugar.Mxui.Rendering.Direct2D;

/// <summary>GPU-only PQ/Rec.2020 to FP16 scRGB conversion on the consumer's actual D3D11 device.
/// Owns source/target surfaces and COM references; the caller retains ownership of the native device.
/// Use and dispose on the creating thread, outside any GL ownership lock on the output texture.</summary>
public sealed class Direct2DColorConverter : IDisposable
{
    private readonly Direct3D11Device _device;
    private readonly D2DDevice _drawing;
    private bool _disposed;
    /// <summary>Borrowed R10/PQ producer surface. Do not dispose it independently.</summary>
    public Direct2DImageSurface Source { get; }
    /// <summary>Borrowed FP16 linear output; 1.0 represents 80 cd/m². Do not dispose independently.</summary>
    public Direct2DImageSurface Output { get; }

    public Direct2DColorConverter(nint nativeDevice, int width, int height, long maximumBytes = 128L * 1024 * 1024)
        : this(nativeDevice, width, height, GpuColorSpace.Hdr10Pq, maximumBytes) { }
    public Direct2DColorConverter(nint nativeDevice, int width, int height, GpuColorSpace sourceSpace, long maximumBytes = 128L * 1024 * 1024)
    {
        if (sourceSpace is not (GpuColorSpace.Hdr10Pq or GpuColorSpace.ExtendedLinearSrgb)) throw new ArgumentOutOfRangeException(nameof(sourceSpace));
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (maximumBytes <= 0 || checked((long)width * height * 12) > maximumBytes)
            throw new InvalidOperationException("PQ source and FP16 conversion target exceed the GPU budget.");
        _device = Direct3D11Device.BorrowNativeDevice(nativeDevice);
        try
        {
            _drawing = new(_device, extendedColor: true);
            try
            {
                Source = new(_drawing.CreateBitmap(width, height, format: sourceSpace == GpuColorSpace.Hdr10Pq ? GpuPixelFormat.Rgb10A2 : GpuPixelFormat.Rgba16Float, colorSpace: sourceSpace));
                try { Output = sourceSpace == GpuColorSpace.ExtendedLinearSrgb ? Source : new(_drawing.CreateBitmap(width, height)); }
                catch { Source.Dispose(); throw; }
            }
            catch { _drawing.Dispose(); throw; }
        }
        catch { _device.Dispose(); throw; }
    }
    /// <summary>Call after the producer has submitted its GPU copy into Source. No CPU pixel access.</summary>
    public void Convert()
    {
        _device.Check(); ObjectDisposedException.ThrowIf(_disposed, this);
        _device.CheckDeviceStatus(); if (!ReferenceEquals(Source, Output)) _drawing.ConvertToLinear(Source.Bitmap, Output.Bitmap);
    }
    public void Dispose()
    {
        if (_disposed) return; _drawing.CheckThread();
        DrawingSessionCleanup.Run(() => { if (!ReferenceEquals(Source, Output)) Output.Dispose(); }, Source.Dispose, _drawing.Dispose, _device.Dispose, () => _disposed = true);
    }
}
