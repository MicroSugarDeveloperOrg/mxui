#if MXUI_SKIA_GPU_TEST
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Skia.Gpu;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.SkiaGpu.Tests;

public sealed unsafe partial class Gpu2DPixelTests
{
    private static SkiaGlDrawingBackend HdrDevice(WglTestContext native) => new(GpuColorSpace.ExtendedLinearSrgb,
#if MXUI_GLES
        openGles: true,
#endif
        getProcAddress: native.GetProcAddress);
    // Synthetic GPU colors only; no video pixels or HDR-display acceptance.
    [TestMethod]
    public void HdrSkiaOpacityBlurAndPublicationKeepHighlights() => Run((native, _) =>
    {
        using var device = HdrDevice(native);
        using var input = device.CreateGpuSurface(8, 8, GpuPixelFormat.Rgba16Float, GpuColorSpace.ExtendedLinearSrgb);
        Assert.IsTrue(input.TryBeginWrite(out var write));
        using (write)
        {
            ((IGlSurfaceTargetFeature)device).WithTarget(write!, (_, _) => { native.Gl.ClearColor(4, 2, .25f, 1); native.Gl.Clear(0x4000); });
            write!.Publish();
        }
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
        {
            Assert.AreEqual(GpuColorSpace.ExtendedLinearSrgb, ((IAdvancedColorDrawingContext)session.Context).WorkingColorSpace);
            using (((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5))
            using (((IRasterEffectLayerDrawingContext)session.Context).PushBlur(1, 1_000_000))
                Assert.IsTrue(((IGpuSurfaceDrawingContext)session.Context).DrawGpuSurface(input, new(0, 0, 32, 32)));
        }
        var pixel = PublishHdrPixel(native, device, 10, 10);
        Assert.AreEqual(2f, pixel[0], .01f); Assert.AreEqual(1f, pixel[1], .01f);
        Assert.AreEqual(.125f, pixel[2], .005f); Assert.AreEqual(.5f, pixel[3], .005f);
        Assert.AreEqual((long)128 * 128 * 8, device.TextureBytes);
    });

    [TestMethod]
    public void HdrSkiaDecodesThemeImageAndGradientOnceAndKeepsSdrAllocation() => Run((native, _) =>
    {
        using var device = HdrDevice(native);
        var gray = new Media.Color(255, 128, 128, 128);
        var image = DrawingImage.FromRgba32(1, 1, [128, 128, 128, 255]);
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
        {
            session.Context.FillRectangle(new(0, 0, 20, 20), gray);
            ((IImageDrawingContext)session.Context).DrawImage(image, new(0, 0, 1, 1), new(30, 0, 20, 20));
            ((IBrushDrawingContext)session.Context).FillRectangle(new(60, 0, 20, 20), new Media.LinearGradientBrush(gray, gray));
            ((IBrushDrawingContext)session.Context).FillRectangle(new(90, 0, 20, 20), new Media.LinearGradientBrush(new Media.Color(255, 0, 0, 0), new Media.Color(255, 255, 255, 255)));
            ((IBrushDrawingContext)session.Context).FillRectangle(new(60, 30, 20, 20), new Media.RadialGradientBrush(gray, gray));
            var text = (ITextLayoutContext)session.Context;
            using var layout = text.CreateTextLayout(new("mask")); text.DrawTextLayout(layout, new(0, 30), gray);
        }
        Assert.AreEqual(.21586f, PublishHdrPixel(native, device, 10, 10)[0], .003f);
        Assert.AreEqual(.21586f, ReadHdrPixel(native, 40, 10)[0], .003f);
        Assert.AreEqual(.21586f, ReadHdrPixel(native, 70, 10)[0], .003f);
        Assert.AreEqual(MathF.Pow((.525f + .055f) / 1.055f, 2.4f), ReadHdrPixel(native, 100, 10)[0], .004f);
        Assert.AreEqual(.21586f * 128 / 255, ReadHdrPixel(native, 2, 32)[0], .003f);
        Assert.AreEqual(.21586f, ReadHdrPixel(native, 70, 40)[0], .003f);
        // New accepted frames use the same retained root; cached upload color space remains sRGB.
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
            ((IImageDrawingContext)session.Context).DrawImage(image, new(0, 0, 1, 1), new(0, 0, 20, 20));
        Assert.AreEqual(.21586f, PublishHdrPixel(native, device, 10, 10)[0], .003f);
        using var sdr = device.CreateGpuSurface(8, 8);
        Assert.AreEqual(GpuPixelFormat.Rgba8, sdr.Descriptor.Format);
        Assert.AreEqual(GpuColorSpace.Srgb, sdr.Descriptor.ColorSpace);
    });

    [TestMethod]
    public void HdrSkiaRejectsImplicitEightBitPublicationAndRecoversAfterAbort() => Run((native, _) =>
    {
        using var sdr = CreateDevice(native);
        Assert.ThrowsExactly<NotSupportedException>(() => sdr.CreateGpuSurface(8, 8, GpuPixelFormat.Rgba16Float, GpuColorSpace.ExtendedLinearSrgb));
        using var device = HdrDevice(native);
        using (var session = device.BeginDraw(Info, new MaskText(), Owner)) session.Context.FillRectangle(new(0, 0, 20, 20), Red);
        Assert.ThrowsExactly<NotSupportedException>(() => device.CompleteFrame(true));
        using (var session = device.BeginDraw(Info, new MaskText(), Owner)) session.Context.FillRectangle(new(0, 0, 20, 20), Red);
        Assert.ThrowsExactly<NotSupportedException>(() => device.CompleteFrame(true, native.Framebuffer), "An explicit framebuffer id must not disguise an 8-bit target as HDR.");
        var aborted = device.BeginDraw(Info, new MaskText(), Owner);
        ((IOpacityLayerDrawingContext)aborted.Context).PushOpacity(.5);
        aborted.Abort(); aborted.Dispose(); device.CompleteFrame(false);
        using (var session = device.BeginDraw(Info, new MaskText(), Owner)) session.Context.FillRectangle(new(0, 0, 20, 20), Green);
        var pixel = PublishHdrPixel(native, device, 10, 10);
        Assert.AreEqual(1f, pixel[1], .002f); Assert.AreEqual(0f, pixel[0], .002f);
    });

    private static float[] PublishHdrPixel(WglTestContext native, SkiaGlDrawingBackend device, int x, int y)
    {
        // Explicit FP16 presentation target; production hosts import the same format from DXGI.
        native.Gl.BindTexture(0x0de1, native.Texture);
        native.Gl.TexImage2D(0x0de1, 0, 0x881a, 128, 128, 0, 0x1908, 0x140b, null);
        native.Gl.BindFramebuffer(0x8d40, native.Framebuffer);
        device.CompleteFrame(true, native.Framebuffer);
        return ReadHdrPixel(native, x, y);
    }
    private static float[] ReadHdrPixel(WglTestContext native, int x, int y)
    {
        var values = new float[4]; native.Gl.PixelStorei(0x0d05, 4);
        fixed (float* p = values) ((delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)native.GetProcAddress("glReadPixels"))(x, 127 - y, 1, 1, 0x1908, 0x1406, p);
        native.Gl.CheckError(); return values;
    }
}
#endif
