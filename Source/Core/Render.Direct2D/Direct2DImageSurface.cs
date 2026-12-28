using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct2D;

/// <summary>Device-owned native bitmap for external producers. Upload premultiplied BGRA pixels on the drawing thread.</summary>
public sealed unsafe class Direct2DImageSurface : IDisposable
{
    internal readonly D2DBitmap Bitmap;
    internal Direct2DImageSurface(D2DBitmap bitmap) => Bitmap = bitmap;
    public Composition.GpuPixelFormat PixelFormat => Bitmap.Format;
    public Composition.GpuColorSpace ColorSpace => Bitmap.ColorSpace;
    /// <summary>Returns an owned IDXGISurface COM reference for platform adapters. Caller must release it.</summary>
    public nint AcquireDxgiSurface()
    {
        Check(); Bitmap.InvalidateConversion(); IDXGISurface* surface=null;HR(Bitmap.Bitmap->GetSurface(&surface));return (nint)surface;
    }
    public void SetPixels(ReadOnlySpan<byte> premultipliedBgra, int stride)
    {
        Check();
        if (Bitmap.Format != Composition.GpuPixelFormat.Bgra8) throw new NotSupportedException("SetPixels accepts BGRA8 uploads only; HDR video must use its GPU surface producer.");
        if(stride < checked(Bitmap.Width*4) || premultipliedBgra.Length < checked((Bitmap.Height-1)*stride+Bitmap.Width*4))throw new ArgumentOutOfRangeException(nameof(stride));
        Bitmap.InvalidateConversion();
        fixed(byte* data = premultipliedBgra)HR(Bitmap.Bitmap->CopyFromMemory(null,data,(uint)stride));
    }
    public void Dispose()=>Bitmap.Dispose();
    private void Check()
    {
        Bitmap.Device.Check();
        if(Bitmap.Native==null)throw new ObjectDisposedException(nameof(Direct2DImageSurface));
    }
}
