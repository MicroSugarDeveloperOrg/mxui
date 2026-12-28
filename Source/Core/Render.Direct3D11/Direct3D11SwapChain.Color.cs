using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
namespace MicroSugar.Mxui.Rendering.Direct3D11;

public sealed unsafe partial class Direct3D11SwapChain
{
    private nint _window;
    public GpuColorSpace ColorSpace { get; private set; } = GpuColorSpace.Srgb;
    public GpuPixelFormat PixelFormat => ColorSpace == GpuColorSpace.Hdr10Pq ? GpuPixelFormat.Rgb10A2 : ColorSpace == GpuColorSpace.ExtendedLinearSrgb ? GpuPixelFormat.Rgba16Float : GpuPixelFormat.Bgra8;
    private bool Hdr => ColorSpace is GpuColorSpace.Hdr10Pq or GpuColorSpace.ExtendedLinearSrgb;
    private void ApplyColorSpace()
    {
        if (!Hdr) return;
        RequireHdrDisplay();
        nint swap = QI(_swapChain, new("94d99bdb-f1f8-4ab0-b236-7da0170edab1"));
        try
        {
            uint support = 0; var space = ColorSpace == GpuColorSpace.Hdr10Pq ? 12u : 1u; // PQ/BT.2020 or linear scRGB/BT.709.
            HR(((delegate* unmanaged[Stdcall]<nint, uint, uint*, int>)Table(swap)[37])(swap, space, &support));
            if ((support & 1) == 0) throw new NotSupportedException("The selected swap chain cannot present this HDR color space; no SDR fallback is selected.");
            HR(((delegate* unmanaged[Stdcall]<nint, uint, int>)Table(swap)[38])(swap, space));
        }
        finally { Release(ref swap); }
    }
    private void RequireHdrDisplay()
    {
        nint dxgi = 0, adapter = 0, output = 0, extended = 0;
        var monitor = MonitorFromWindow(_window, 2);
        try
        {
            dxgi = QI(_device.Device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(dxgi)[7])(dxgi, &adapter));
            for (uint index = 0; index < 64; index++)
            {
                var result = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Table(adapter)[7])(adapter, index, &output);
                if (unchecked((uint)result) == 0x887a0002) break; HR(result);
                try
                {
                    extended = QI(output, new("068346e8-aaec-4b84-add7-137f513f77a1")); OutputDescription description = default;
                    HR(((delegate* unmanaged[Stdcall]<nint, OutputDescription*, int>)Table(extended)[27])(extended, &description));
                    if (description.Monitor != monitor) continue;
                    RequireHdrOutput(description.Attached, description.BitsPerColor, description.ColorSpace, description.MaximumLuminance);
                    return;
                }
                finally { Release(ref extended); Release(ref output); }
            }
            throw new NotSupportedException("No HDR-enabled display on the current GPU adapter owns this window.");
        }
        finally { Release(ref extended); Release(ref output); Release(ref adapter); Release(ref dxgi); }
    }
    internal static void RequireHdrOutput(int attached, uint bits, uint space, float maximumLuminance)
    {
        if (attached == 0 || bits < 10 || space != 12 || !float.IsFinite(maximumLuminance) || maximumLuminance <= 0)
            throw new NotSupportedException("HDR is not enabled on the selected display/output; presentation must not silently become SDR.");
    }
    // DXGI_OUTPUT_DESC1 from the Windows SDK. No pixel data is accessed.
    [StructLayout(LayoutKind.Sequential)]
    private struct OutputDescription
    {
        internal fixed char Name[32]; internal int Left, Top, Right, Bottom, Attached; internal uint Rotation;
        internal nint Monitor; internal uint BitsPerColor, ColorSpace;
        internal float RedX, RedY, GreenX, GreenY, BlueX, BlueY, WhiteX, WhiteY, MinimumLuminance, MaximumLuminance, MaximumFullFrameLuminance;
    }
    [DllImport("user32.dll", ExactSpelling = true)] private static extern nint MonitorFromWindow(nint window, uint flags);
}
