using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct2D;
using MicroSugar.Mxui.Rendering.Direct3D11;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TerraFX.Interop.DirectX;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed unsafe class HdrCompositionTests
{
    [TestMethod]
    public void NativeHdrTargetAndEffectsKeepSyntheticHighlightsAboveOne()
    {
        using var device = new Direct3D11Device(); using var native = new D2DDevice(device, true);
        using var source = device.CreateGpuSurface(8, 8, GpuPixelFormat.Rgba16Float, GpuColorSpace.ExtendedLinearSrgb);
        Assert.IsTrue(source.TryBeginWrite(out var writing));
        using (writing)
        using (var image = native.Import(writing!.GetResource<Direct3D11Texture>()))
        {
            // Synthetic color target only; no decoder/video frame is read by this test.
            using (var draw = image.CreateDrawingSession()) { DXGI_RGBA value = new() { r = 4, g = 2, b = 1, a = 1 }; draw.Native->Clear(&value); }
            writing.Publish();
        }
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((frame, _) => output = frame, device, colorSpace: GpuColorSpace.ExtendedLinearSrgb);
        var info = new RenderSurfaceInfo(new Size(32, 32), 64, 64, 2, 1);
        using (var session = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            Assert.AreEqual(GpuColorSpace.ExtendedLinearSrgb, ((IAdvancedColorDrawingContext)session.Context).WorkingColorSpace);
            using (((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5))
            using (((IBoundedRasterEffectLayerDrawingContext)session.Context).PushBlur(1, 65536, new Rect(4, 4, 16, 16)))
                Assert.IsTrue(((IGpuSurfaceDrawingContext)session.Context).DrawGpuSurface(source, new Rect(4, 4, 16, 16)));
        }
        Assert.IsNotNull(output); Assert.AreEqual(GpuPixelFormat.Rgba16Float, output.Descriptor.Format);
        var pixels = GpuPixelProbe.Read(device, output, GpuPixelFormat.Rgba16Float); var center = (24 * 64 + 24) * 8;
        Assert.AreEqual(2f, Channel(pixels, center), .03f); Assert.AreEqual(1f, Channel(pixels, center + 2), .03f);
        Assert.AreEqual(.5f, Channel(pixels, center + 6), .03f);
    }
    [TestMethod]
    public void ThemeSrgbIsDecodedOnceAndAdvancedTargetsDoNotChangeTheDefaultSdrPath()
    {
        using var device = new Direct3D11Device(); IGpuSurfaceLease? output = null;
        using (var hdr = new Direct2DGpuDrawingBackend((frame, _) => output = frame, device, colorSpace: GpuColorSpace.ExtendedLinearSrgb))
        {
            var info = new RenderSurfaceInfo(new Size(48, 16), 48, 16, 1, 1);
            using (var session = hdr.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            {
                var gray = new Color(255, 128, 128, 128);
                session.Context.FillRectangle(new Rect(0, 0, 16, 16), gray);
                ((IImageDrawingContext)session.Context).DrawImage(DrawingImage.FromRgba32(1, 1, [128, 128, 128, 255]), new(0, 0, 1, 1), new(16, 0, 16, 16));
                ((IBrushDrawingContext)session.Context).FillRectangle(new(32, 0, 16, 16), new LinearGradientBrush(gray, gray));
            }
            var pixels = GpuPixelProbe.Read(device, output!, GpuPixelFormat.Rgba16Float);
            foreach (var x in new[] { 8, 24, 40 }) Assert.AreEqual(.21586f, Channel(pixels, (8 * 48 + x) * 8), .002f);
        }
        Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
        using var sdr = new Direct2DGpuDrawingBackend((frame, _) => output = frame, device);
        using (var session = sdr.BeginGpuDraw(new(new Size(16, 16), 16, 16, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            Assert.AreEqual(GpuColorSpace.Srgb, ((IAdvancedColorDrawingContext)session.Context).WorkingColorSpace);
        Assert.AreEqual(GpuPixelFormat.Bgra8, output!.Descriptor.Format);
    }
    [TestMethod]
    public void OwnedHdrRecoveryReleasesOldFloatTargetsAndKeepsItsColorProfile()
    {
        IGpuSurfaceLease? output = null;
        using var hdr = new Direct2DGpuDrawingBackend((frame, _) => output = frame, colorSpace: GpuColorSpace.ExtendedLinearSrgb);
        var info = new RenderSurfaceInfo(new Size(16, 16), 16, 16, 1, 1);
        using (hdr.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero))) { }
        var old = output!; Assert.IsTrue(old.IsValid);
        Assert.IsTrue(hdr.RequestRecovery()); Assert.IsFalse(old.IsValid);
        using (hdr.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero))) { }
        Assert.AreEqual(GpuPixelFormat.Rgba16Float, output!.Descriptor.Format); Assert.AreEqual(GpuColorSpace.ExtendedLinearSrgb, output.Descriptor.ColorSpace);
    }
    [TestMethod]
    public void SyntheticHdr10GpuImageIsConvertedOnGpuToUnclippedScRgb()
    {
        using var device = new Direct3D11Device();
        using var image = device.CreateGpuSurface(8, 8, GpuPixelFormat.Rgb10A2, GpuColorSpace.Hdr10Pq);
        Assert.IsTrue(image.TryBeginWrite(out var writing));
        using (writing)
        {
            var texture = writing!.GetResource<Direct3D11Texture>(); ID3D11RenderTargetView* view = null;
            var gpu = (ID3D11Device*)device.Device; var context = (ID3D11DeviceContext*)device.Context;
            System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(gpu->CreateRenderTargetView((ID3D11Resource*)texture.Native, null, &view));
            try { float* value = stackalloc float[] { .7518271f, .7518271f, .7518271f, 1 }; context->ClearRenderTargetView(view, value); }
            finally { view->Release(); }
            writing.Publish();
        }
        IGpuSurfaceLease? output = null;
        using var drawing = new Direct2DGpuDrawingBackend((frame, _) => output = frame, device, colorSpace: GpuColorSpace.ExtendedLinearSrgb);
        using (var session = drawing.BeginGpuDraw(new(new Size(8, 8), 8, 8, 1, 1), new(1, TimeSpan.Zero, TimeSpan.Zero)))
            Assert.IsTrue(((IGpuSurfaceDrawingContext)session.Context).DrawGpuSurface(image, new(0, 0, 8, 8)));
        var pixels = GpuPixelProbe.Read(device, output!, GpuPixelFormat.Rgba16Float);
        Assert.AreEqual(12.5f, Channel(pixels, (4 * 8 + 4) * 8), .15f, "PQ 1000 nits must remain about 12.5 scRGB units (80 nits), not clip to SDR white.");
    }
    private static float Channel(byte[] pixels, int offset) => (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(pixels, offset));
}
