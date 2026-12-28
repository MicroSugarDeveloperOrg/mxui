// Test-local COM readback helpers derived from Render.Direct3D11/D3D11Native.cs.
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Tests;

internal static unsafe class TestD3D11Native
{
    internal static void** Table(nint instance) => (void**)*(void**)instance;
    internal static void HR(int result) => Marshal.ThrowExceptionForHR(result);
    internal static nint QI(nint instance, Guid id)
    { nint result = 0; HR(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Table(instance)[0])(instance, &id, &result)); return result; }
    internal static void Release(ref nint value)
    { var p = value; value = 0; if (p != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Table(p)[2])(p); }
    internal static readonly Guid TextureId = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    internal static readonly Guid SurfaceId = new("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
    [StructLayout(LayoutKind.Sequential)] internal struct TextureDesc
    { public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc; }
}
