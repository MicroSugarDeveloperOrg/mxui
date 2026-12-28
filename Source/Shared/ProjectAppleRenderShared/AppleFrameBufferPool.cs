using System.Runtime.InteropServices;
using CoreGraphics;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Keeps one idle software bitmap. Published images may still be read by Core Animation.</summary>
internal sealed class AppleFrameBufferPool : IDisposable
{
    private readonly object _gate = new();
    private IntPtr _idle;
    private int _length;
    private bool _disposed;

    internal CGDataProvider Rent(int length, out IntPtr pixels)
    {
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AppleFrameBufferPool));
            if (_length != length)
            {
                FreeIdle();
                _length = length;
            }
            pixels = _idle;
            _idle = IntPtr.Zero;
        }
        if (pixels == IntPtr.Zero) pixels = Marshal.AllocHGlobal(length);
        try
        {
            // The provider keeps the address alive through both rasterization and
            // publication. Its release callback may run on a compositor thread.
            return new CGDataProvider(pixels, length, data => Return(data, length));
        }
        catch
        {
            Return(pixels, length);
            throw;
        }
    }

    internal unsafe CGImage CopyRgbaFrame(RenderSurfaceInfo info, IntPtr pixels, int rowBytes)
    {
        var length = checked(rowBytes * info.PixelHeight);
        // Quartz can retain the provider after the drawing command returns.
        // Give it an immutable copy of the renderer's borrowed pixels.
        using var provider = Rent(length, out var storage);
        Buffer.MemoryCopy((void*)pixels, (void*)storage, length, length);
        using var colorSpace = CGColorSpace.CreateSrgb();
        return new CGImage(info.PixelWidth, info.PixelHeight, 8, 32, rowBytes, colorSpace,
            CGImageAlphaInfo.PremultipliedLast, provider, null, true, CGColorRenderingIntent.Default);
    }

    private void Return(IntPtr pixels, int length)
    {
        lock (_gate)
        {
            if (!_disposed && _length == length && _idle == IntPtr.Zero)
            {
                _idle = pixels;
                return;
            }
        }
        Marshal.FreeHGlobal(pixels);
    }

    private void FreeIdle()
    {
        if (_idle == IntPtr.Zero) return;
        Marshal.FreeHGlobal(_idle);
        _idle = IntPtr.Zero;
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _length = 0;
            FreeIdle();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            FreeIdle();
        }
    }
}
