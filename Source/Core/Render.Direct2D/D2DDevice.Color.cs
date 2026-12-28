using MicroSugar.Mxui.Rendering.Composition;
using TerraFX.Interop.DirectX;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
namespace MicroSugar.Mxui.Rendering.Direct2D;

internal sealed unsafe partial class D2DDevice
{
    internal bool ExtendedColor { get; }
    internal DXGI_RGBA RenderColor(MicroSugar.Mxui.Media.Color color)
    {
        var value = D2DDrawing.Color(color);
        if (ExtendedColor) { value.r = Linear(value.r); value.g = Linear(value.g); value.b = Linear(value.b); }
        return value;
    }
    internal static float Linear(float value) => value <= .04045f ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);

    internal D2DBitmap ConvertToLinear(D2DBitmap source)
    {
        if (!ExtendedColor) throw new NotSupportedException("HDR images need an explicitly selected advanced-color drawing target.");
        if (checked((long)source.Width * source.Height * 8) > 128L * 1024 * 1024) throw new InvalidOperationException("High-precision image conversion exceeds its 128 MiB GPU target budget.");
        if (source.ColorSpace is not (GpuColorSpace.Hdr10Pq or GpuColorSpace.Srgb)) throw new NotSupportedException("Unsupported source image color space.");
        var result = CreateBitmap(source.Width, source.Height);
        try { ConvertToLinear(source, result); return result; }
        catch { result.Dispose(); throw; }
    }
    internal void ConvertToLinear(D2DBitmap source, D2DBitmap target)
    {
        Check();
        if (!ExtendedColor || source.Device != this || target.Device != this || source.Width != target.Width || source.Height != target.Height ||
            source.ColorSpace is not (GpuColorSpace.Srgb or GpuColorSpace.Hdr10Pq) ||
            target.Format != GpuPixelFormat.Rgba16Float || target.ColorSpace != GpuColorSpace.ExtendedLinearSrgb)
            throw new NotSupportedException("Color conversion requires a same-device source and matching FP16 linear target.");
        var context = CreateContext(); nint modern = 0; ID2D1ColorContext* from = null; ID2D1ColorContext1* to = null;
        try
        {
            modern = QI((nint)context, TerraFX.Interop.Windows.IID.IID_ID2D1DeviceContext5);
            if (source.ColorSpace == GpuColorSpace.Srgb)
                HR(context->CreateColorContext(D2D1_COLOR_SPACE.D2D1_COLOR_SPACE_SRGB, null, 0, &from));
            else
            {
                ID2D1ColorContext1* pq = null;
                HR(((ID2D1DeviceContext5*)modern)->CreateColorContextFromDxgiColorSpace(DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020, &pq));
                from = (ID2D1ColorContext*)pq;
            }
            HR(((ID2D1DeviceContext5*)modern)->CreateColorContextFromDxgiColorSpace(DXGI_COLOR_SPACE_TYPE.DXGI_COLOR_SPACE_RGB_FULL_G10_NONE_P709, &to));
            using var effect = Effect(TerraFX.Interop.Windows.CLSID.CLSID_D2D1ColorManagement, source);
            effect.ColorContext(0, (nint)from); effect.ColorContext(2, (nint)to);
            // Floating-point / DXGI color contexts require BEST, preserving negative and >1 values.
            effect.Set(1, 1u); effect.Set(3, 1u); effect.Set(5, 2u);
            using (var drawing = target.CreateDrawingSession()) { drawing.Clear(new(0, 0, 0, 0)); drawing.DrawImage(effect, 0, 0); }
        }
        finally { if (from != null) from->Release(); if (to != null) to->Release(); Release(ref modern); context->Release(); }
    }
}
