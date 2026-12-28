using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using static MicroSugar.Mxui.Tests.TestD3D11Native;

namespace MicroSugar.Mxui.Graphics.Tests;

// TEST ONLY: small staging readback to assert real pixels, never linked to a runtime backend.
internal static unsafe class GpuPixelProbe
{
    internal static byte[] Read(Direct3D11Device device, IGpuSurfaceLease lease, GpuPixelFormat format = GpuPixelFormat.Bgra8)
    {
        AssertReady(lease, out var read);
        using (read)
        {
            var texture = read!.GetResource<Direct3D11Texture>(); var desc = texture.Descriptor;
            if (desc.Format != format || format is not (GpuPixelFormat.Bgra8 or GpuPixelFormat.Rgba16Float)) throw new NotSupportedException("The test probe requires an explicit matching pixel format.");
            var bytesPerPixel = format == GpuPixelFormat.Rgba16Float ? 8 : 4;
            byte[] output = null!;
            device.WithDevice((native, context) => texture.WithTexture(resource =>
            {
                var stagingDesc = new TextureDesc { Width = (uint)desc.PixelWidth, Height = (uint)desc.PixelHeight,
                    MipLevels = 1, ArraySize = 1, Format = format == GpuPixelFormat.Rgba16Float ? 10u : 87u, SampleCount = 1, Usage = 3, CpuAccess = 0x20000 };
                nint staging = 0;
                try
                {
                    HR(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Table(native)[5])(native, &stagingDesc, null, &staging));
                    ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)Table(context)[47])(context, staging, resource);
                    Mapped mapped = default;
                    HR(((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, Mapped*, int>)Table(context)[14])(context, staging, 0, 1, 0, &mapped));
                    try
                    {
                        var pixels = new byte[desc.PixelWidth * desc.PixelHeight * bytesPerPixel];
                        for (var row = 0; row < desc.PixelHeight; row++)
                            Marshal.Copy(mapped.Data + (int)(row * mapped.RowPitch), pixels, row * desc.PixelWidth * bytesPerPixel, desc.PixelWidth * bytesPerPixel);
                        output = pixels;
                    }
                    finally { ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(context)[15])(context, staging, 0); }
                }
                finally { Release(ref staging); }
            }));
            return output;
        }
    }
    private static void AssertReady(IGpuSurfaceLease lease, out GpuSurfaceReadFrame? read)
    { if (!lease.TryAcquireRead(out read)) throw new InvalidOperationException("Test texture has no published frame."); }
    [StructLayout(LayoutKind.Sequential)] private struct Mapped { public nint Data; public uint RowPitch, DepthPitch; }
}
