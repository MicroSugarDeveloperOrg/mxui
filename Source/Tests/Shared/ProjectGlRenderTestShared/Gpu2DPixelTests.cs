using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
#if MXUI_SKIA_GPU_TEST
using MicroSugar.Mxui.Rendering.Skia.Gpu;
#if MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif
using OpenGlDrawingBackend = MicroSugar.Mxui.Rendering.Skia.Gpu.SkiaGlDrawingBackend;
#elif MXUI_GLES
using MicroSugar.Mxui.Rendering.OpenGLES;
#else
using MicroSugar.Mxui.Rendering.OpenGL;
#endif
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

#if MXUI_SKIA_GPU_TEST
namespace MicroSugar.Mxui.SkiaGpu.Tests;
#elif MXUI_GLES
namespace MicroSugar.Mxui.OpenGles.Tests;
#else
namespace MicroSugar.Mxui.OpenGl.Tests;
#endif

[TestClass]
public sealed unsafe partial class Gpu2DPixelTests
{
#if !MXUI_SKIA_GPU_TEST
    // Synthetic color targets only, never decoded video. These tests check the shared
    // FP16 renderer; they do not claim an Android EGL window/display has been tested.
    [TestMethod]
    public void HdrTargetsOpacityAndBlurRetainValuesAboveOne() => Run((native, unused) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, maximumTextureBytes: 64 * 1024 * 1024, workingColorSpace: Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb);
        using var video = device.CreateGpuSurface(8, 8, Rendering.Composition.GpuPixelFormat.Rgba16Float, Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb);
        Assert.IsTrue(video.TryBeginWrite(out var write));
        using (write)
        {
            ((IGlSurfaceTargetFeature)device).WithTarget(write!, (_, _) => { native.Gl.ClearColor(4, 2, .25f, 1); native.Gl.Clear(0x4000); });
            write!.Publish();
        }
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
        {
            Assert.AreEqual(Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb, ((Rendering.Composition.IAdvancedColorDrawingContext)session.Context).WorkingColorSpace);
            using (((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5))
            using (((IRasterEffectLayerDrawingContext)session.Context).PushBlur(0, 1_000_000))
                Assert.IsTrue(((IGpuSurfaceDrawingContext)session.Context).DrawGpuSurface(video, new(0, 0, 32, 32)));
        }
        var pixel = HdrPixel(native, device, 10, 10);
        Assert.AreEqual(2f, pixel[0], .005f); Assert.AreEqual(1f, pixel[1], .005f); Assert.AreEqual(.125f, pixel[2], .005f); Assert.AreEqual(.5f, pixel[3], .005f);
    });
    [TestMethod]
    public void HdrThemeColorsImagesAndGradientsDecodeSrgbOnlyOnce() => Run((native, unused) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, maximumTextureBytes: 64 * 1024 * 1024, workingColorSpace: Rendering.Composition.GpuColorSpace.ExtendedLinearSrgb);
        var gray = new Color(255, 128, 128, 128); var image = DrawingImage.FromRgba32(1, 1, [128, 128, 128, 255]);
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
        {
            session.Context.FillRectangle(new(0, 0, 20, 20), gray);
            ((IImageSamplingDrawingContext)session.Context).DrawImage(image, new(0, 0, 1, 1), new(30, 0, 20, 20), ImageSampling.Linear);
            ((IBrushDrawingContext)session.Context).FillRectangle(new(60, 0, 20, 20), new LinearGradientBrush(gray, gray));
        }
        foreach (var x in new[] { 10, 40, 70 }) Assert.AreEqual(.21586f, HdrPixel(native, device, x, 10)[0], .002f);
        using var sdr = device.CreateGpuSurface(8, 8);
        Assert.AreEqual(Rendering.Composition.GpuPixelFormat.Rgba8, sdr.Descriptor.Format);
        Assert.AreEqual(Rendering.Composition.GpuColorSpace.Srgb, sdr.Descriptor.ColorSpace);
    });
    private static float[] HdrPixel(WglTestContext native, OpenGlDrawingBackend device, int x, int y)
    {
        var root = device.Root!; Assert.AreEqual((long)Info.PixelWidth * Info.PixelHeight * 8, root.Texture.Bytes);
        native.Gl.BindFramebuffer(0x8d40, root.Framebuffer); var result = new float[4];
        fixed (float* p = result) ((delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)native.GetProcAddress("glReadPixels"))(x, Info.PixelHeight - 1 - y, 1, 1, 0x1908, 0x1406, p);
        native.Gl.CheckError(); native.Gl.BindFramebuffer(0x8d40, native.Framebuffer); return result;
    }
#endif
    private static readonly Color Red = new(255, 255, 0, 0), Blue = new(255, 0, 0, 255), Green = new(255, 0, 255, 0), White = new(255, 255, 255, 255);
    private static readonly RenderSurfaceInfo Info = new(new Size(128, 128), 128, 128, 1, 1);
    private static readonly object Owner = new();
    private static OpenGlDrawingBackend CreateDevice(WglTestContext native)
    {
#if MXUI_SKIA_GPU_TEST
#if MXUI_GLES
        return new(openGles: true, getProcAddress: native.GetProcAddress);
#else
        return new(getProcAddress: native.GetProcAddress);
#endif
#else
        return new(native.GetProcAddress);
#endif
    }
    [TestMethod]
    public void PixelEffectPixelsMatchReference() => Run((native, device) =>
        MicroSugar.Mxui.ContractTests.PixelEffectPixelContract.Run(Straight(native, device, MicroSugar.Mxui.ContractTests.PixelEffectPixelContract.Size)));

    [TestMethod]
    public void ColorFilterPixelsMatchReference() => Run((native, device) =>
        MicroSugar.Mxui.ContractTests.ColorFilterPixelContract.Run(Straight(native, device, MicroSugar.Mxui.ContractTests.ColorFilterPixelContract.Size)));

    /// <summary>Renders into a transparent square and returns its straight, top-down pixels.</summary>
    private static Func<Action<IDrawingContext>, DrawingImage> Straight(WglTestContext native, OpenGlDrawingBackend device, int size)
    {
        var info = new RenderSurfaceInfo(new Size(size, size), size, size, 1, 1);
        var text = new MaskText();
        return paint =>
        {
            using (var session = device.BeginDraw(info, text, Owner)) paint(session.Context);
            Publish(device);
            var pixels = new byte[size * size * 4];
            fixed (byte* data = pixels)
                ((delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)native.GetProcAddress("glReadPixels"))(
                    0, 0, size, size, 0x1908, 0x1401, data);
            var rgba = new byte[pixels.Length];
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var offset = (size - 1 - i / (size * 4)) * size * 4 + i % (size * 4);
                var alpha = rgba[offset + 3] = pixels[i + 3];
                if (alpha == 0) continue;
                for (var c = 0; c < 3; c++)
                    rgba[offset + c] = (byte)Math.Min(255, (pixels[i + c] * 255 + alpha / 2) / alpha);
            }
            return DrawingImage.FromRgba32(size, size, rgba);
        };
    }

    // the OpenGL ES profile that AMD's Windows desktop driver offers loses nonzero winding in Skia's path fills.
    // Applications on Windows get OpenGL ES from ANGLE, where AngleGpu.Tests fills the same paths correctly.
    private static void RequireNativeWinding(OpenGlDrawingBackend device)
    {
#if MXUI_SKIA_GPU_TEST && MXUI_GLES
        if (OperatingSystem.IsWindows() && device.Renderer.Contains("AMD", StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive("The desktop driver's OpenGL ES profile is not used by applications: " + device.Renderer);
#endif
    }
    private static void Publish(OpenGlDrawingBackend device)
    {
#if MXUI_SKIA_GPU_TEST
        device.CompleteFrame(true);
#endif
    }
    private static void Run(Action<WglTestContext, OpenGlDrawingBackend> action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { using var native = new WglTestContext(); using var device = CreateDevice(native); action(native, device); }
            catch (Exception error) { failure = error; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "GPU 2D test timed out.");
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static byte[] Draw(WglTestContext native, OpenGlDrawingBackend device, Action<IDrawingContext> draw, RenderSurfaceInfo? info = null)
    {
        using (var session = device.BeginDraw(info ?? Info, new MaskText(), Owner)) draw(session.Context);
        Publish(device); return native.Read();
    }
    private static void Pixel(byte[] pixels, int x, int y, params int[] expected)
    {
        var actual = WglTestContext.Pixel(pixels, x, y);
        for (var i = 0; i < 4; i++) Assert.IsTrue(Math.Abs(actual[i] - expected[i]) <= 5,
            $"({x},{y}) channel {i}: actual [{string.Join(',', actual)}], expected [{string.Join(',', expected)}]");
    }
    [TestMethod]
    public void RetainedGlyphMaskModulatesFullGradientAndRestoresParentClip() => Run((native,device)=>
    {
        var pixels=Draw(native,device,c=>
        {
            var text=(ITextLayoutContext)c;
            using var layout=text.CreateTextLayout(new("masked"));
            using(c.Save())
            {
                c.ConcatTransform(DrawingTransform.Translation(10,20));c.ClipRectangle(new(0,0,16,10));
                using(var mask=((ITextMaskDrawingContext)c).PushTextMask(layout,Point.Zero,new(0,0,20,10)))
                    ((IBrushDrawingContext)mask.Context).FillRectangle(new(0,0,20,10),new LinearGradientBrush(Red,Blue));
            }
            c.FillRectangle(new(100,100,10,10),Green);
        });
        var left=WglTestContext.Pixel(pixels,12,25);var right=WglTestContext.Pixel(pixels,24,25);
        Assert.IsTrue(left[0]>left[2]+50&&right[2]>right[0]+30,$"Full gradient under retained half-alpha glyphs: {string.Join(',',left)} / {string.Join(',',right)}");
        Assert.IsTrue(Math.Abs(left[3]-128)<=2&&Math.Abs(right[3]-128)<=2);
        Pixel(pixels,28,25,0,0,0,0);Pixel(pixels,105,105,0,255,0,255);
    });
    [TestMethod]
    public void EffectCompositeRestoresEntryTransformAndClipAfterChildScopes() => Run((native, device) =>
    {
        foreach (var kind in new[] { 0, 1, 2 })
        {
            var pixels = Draw(native, device, c =>
            {
                using (c.Save())
                {
                    c.ConcatTransform(DrawingTransform.Translation(10, 10));
                    c.ClipRectangle(new(0, 0, 90, 90));
                    var effects = (IRasterEffectLayerDrawingContext)c;
                    using (kind == 0 ? effects.PushBlur(0, 1_000_000) :
                        kind == 1 ? effects.PushDropShadow(0, 5, 0, Blue, 1_000_000) :
                        ((IOpacityLayerDrawingContext)c).PushOpacity(.5))
                    {
                        c.FillRectangle(new(0, 0, 80, 60), Red);
                        using (c.Save())
                        {
                            c.ConcatTransform(DrawingTransform.Translation(8, 4));
                            c.ClipRectangle(new(0, 0, 12, 12));
                            c.FillRectangle(new(0, 0, 80, 60), Green);
                        }
                    }
                }
                c.FillRectangle(new(105, 105, 10, 10), Blue);
            });
            var alpha = kind == 2 ? 128 : 255;
            Pixel(pixels, 60, 40, alpha, 0, 0, alpha);
            Pixel(pixels, 20, 20, 0, alpha, 0, alpha);
            Pixel(pixels, 110, 110, 0, 0, 255, 255);
        }
    });
#if !MXUI_SKIA_GPU_TEST
    [TestMethod]
    [DataRow(6)] [DataRow(8)] [DataRow(12)] [DataRow(16)] [DataRow(24)]
    public void BlurKeepsTheBrightnessOfThinLinesAtEveryPosition(int sigma) => Run((native, device) =>
    {
        // What a full-size Gaussian leaves on the surface, in units of fully white pixels.
        double Expected(int position)
        {
            double inside = 0, total = 0;
            for (var offset = -3 * sigma; offset <= 3 * sigma; offset++) total += Math.Exp(-offset * offset / (2d * sigma * sigma));
            for (var line = position; line < position + 2; line++)
                for (var pixel = 0; pixel < 128; pixel++)
                    if (Math.Abs(pixel - line) <= 3 * sigma) inside += Math.Exp(-(pixel - line) * (pixel - line) / (2d * sigma * sigma));
            return inside / total * 128;
        }
        foreach (var horizontal in new[] { true, false })
            for (var position = 60; position < 64; position++)
            {
                var line = horizontal ? new Rect(-128, position, 384, 2) : new Rect(position, -128, 2, 384);
                var pixels = Draw(native, device, c =>
                {
                    c.FillRectangle(new(0, 0, 128, 128), Color.FromRgb(0, 0, 0));
                    using (((IBoundedRasterEffectLayerDrawingContext)c).PushBlur(sigma, 64_000_000, line)) c.FillRectangle(line, White);
                });
                double brightness = 0;
                for (var y = 0; y < 128; y++) for (var x = 0; x < 128; x++) brightness += WglTestContext.Pixel(pixels, x, y)[0] / 255d;
                Assert.AreEqual(Expected(position), brightness, Expected(position) * .06,
                    $"sigma {sigma}, {(horizontal ? "horizontal" : "vertical")} line at {position}");
            }
    });

    [TestMethod]
    [DataRow(4)] [DataRow(8)] [DataRow(16)]
    public void ShadowOffsetDoesNotDependOnTheBlurRadius(int sigma) => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            c.FillRectangle(new(0, 0, 128, 128), Color.FromRgb(0, 0, 0));
            // Only the shadow of the source reaches the surface.
            using (((IBoundedRasterEffectLayerDrawingContext)c).PushDropShadow(sigma, 200, 10, White, 64_000_000, new Rect(-146, 44, 20, 20)))
                c.FillRectangle(new(-146, 44, 20, 20), White);
        });
        double sum = 0, sumX = 0, sumY = 0;
        for (var y = 0; y < 128; y++)
            for (var x = 0; x < 128; x++)
            {
                double value = WglTestContext.Pixel(pixels, x, y)[0];
                sum += value; sumX += value * (x + .5); sumY += value * (y + .5);
            }
        Assert.IsTrue(sum > 0, "The shadow is missing.");
        Assert.AreEqual(64, sumX / sum, 1, "x");
        Assert.AreEqual(64, sumY / sum, 1, "y");
    });

    [TestMethod]
    public void FullyClippedFiltersSkipTargetsAndPreserveFollowingSiblings() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            var effects = (IBoundedRasterEffectLayerDrawingContext)c;
            var allocations = device.TargetAllocations;
            c.FillRectangle(new(0, 0, 128, 128), Blue);
            using (c.Save())
            {
                c.ClipRectangle(new(0, 32, 128, 96));
                using (effects.PushBlur(2, 1_000_000, new Rect(8, 4, 24, 16)))
                    c.FillRectangle(new(8, 4, 24, 16), Red);
                c.FillRectangle(new(8, 24, 24, 24), Red);
                c.ConcatTransform(DrawingTransform.Translation(0, 800));
                using (effects.PushDropShadow(4, 0, 6, Blue, 1_000_000, new Rect(0, 0, 64, 32)))
                    c.FillRectangle(new(0, 0, 64, 32), Red);
            }
            Assert.AreEqual(allocations, device.TargetAllocations);
            c.FillRectangle(new(8, 4, 24, 16), Green);
        });
        Pixel(pixels, 16, 12, 0, 255, 0, 255);
        Pixel(pixels, 16, 28, 0, 0, 255, 255);
        Pixel(pixels, 16, 36, 255, 0, 0, 255);
        Pixel(pixels, 16, 64, 0, 0, 255, 255);
    });

    [TestMethod]
    public void BoundedOpacityLayersOnlyAllocateTheElement() => Run((native, unused) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, maximumTextureBytes: 64 * 1024 * 1024);
        var info = new RenderSurfaceInfo(new Size(3120, 2080), 3120, 2080, 1, 1, 1);
        using var session = device.BeginDraw(info, new MaskText(), Owner);
        var before = device.TextureBytes;
        var context = (IBoundedOpacityLayerDrawingContext)session.Context;
        context.ConcatTransform(DrawingTransform.Translation(100, 50));
        using (context.PushOpacity(.5, new(0, 0, 80, 32)))
        {
            Assert.AreEqual(80 * 32 * 4L, device.TextureBytes - before);
            // Overlapping fills fade once as a group; ink outside the declared bounds is dropped.
            context.FillRectangle(new(0, 0, 80, 32), Red); context.FillRectangle(new(0, 0, 80, 32), Blue);
        }
        // The next layer of this frame reuses the texture.
        using (context.PushOpacity(.5, new(0, 0, 80, 32))) Assert.AreEqual(80 * 32 * 4L, device.TextureBytes - before);
        var inside = RootPixel(native, device, 120, 60); Assert.AreEqual(0, inside[0]); Assert.AreEqual(128, inside[2], 1); Assert.AreEqual(128, inside[3], 1);
        CollectionAssert.AreEqual(new byte[4], RootPixel(native, device, 181, 60));
        session.Dispose();
        Assert.AreEqual(before, device.TextureBytes, "Layers do not outlive their frame.");
    });
    [TestMethod]
    public void FullSurfaceOpacityLayersScaleWithTheSurface() => Run((native, unused) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, maximumTextureBytes: 64 * 1024 * 1024);
        var info = new RenderSurfaceInfo(new Size(3120, 2080), 3120, 2080, 1, 1, 1);
        using var session = device.BeginDraw(info, new MaskText(), Owner);
        var context = (IOpacityLayerDrawingContext)session.Context;
        using (context.PushOpacity(.5)) using (context.PushOpacity(.5)) using (context.PushOpacity(.5))
            context.FillRectangle(new(0, 0, 3120, 2080), Blue);
        Assert.AreEqual(32, RootPixel(native, device, 3000, 2000)[2], 1);
    });
    private static byte[] RootPixel(WglTestContext native, OpenGlDrawingBackend device, int x, int y)
    {
        device.Active!.Flush();
        var root = device.Root!; var result = new byte[4];
        native.Gl.BindFramebuffer(0x8d40, root.Framebuffer);
        fixed (byte* p = result) ((delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)native.GetProcAddress("glReadPixels"))(x, root.Texture.Height - 1 - y, 1, 1, 0x1908, 0x1401, p);
        native.Gl.CheckError(); return result;
    }
    [TestMethod]
    public void SmallClipScopesFitTheTextureBudgetWithoutFullSurfaceMasks() => Run((native, _) =>
    {
        using var device = new OpenGlDrawingBackend(native.GetProcAddress, maximumTextureBytes: 256 * 1024);
        var pixels = Draw(native, device, c =>
        {
            for (var index = 0; index < 20; index++)
            {
                using var state = c.Save();
                c.ConcatTransform(DrawingTransform.Translation(5 + index % 5 * 20, 5 + index / 5 * 20));
                ((IPathClipDrawingContext)c).ClipPath(new DrawingPathBuilder().AddRectangle(new Rect(0, 0, 12, 12)).Build());
                c.FillRectangle(new(0, 0, 20, 20), Green);
            }
        });
        Pixel(pixels, 10, 10, 0, 255, 0, 255);
        Pixel(pixels, 22, 10, 0, 0, 0, 0);
    });
#endif
    [TestMethod]
    public void PrimitivesBlendBatchAndReuseTheFrameTarget() => Run((native, device) =>
    {
        var pixels = Draw(native, device, context =>
        {
            context.FillRectangle(new(0, 0, 128, 128), Blue);
            context.FillRectangle(new(8, 8, 32, 32), new Color(128, 255, 0, 0));
            context.FillEllipse(new(50, 10, 30, 30), Green);
            Assert.IsTrue(((IRoundedRectangleDrawingContext)context).TryFillRoundedRectangle(new(10, 60, 40, 40), new CornerRadius(12), new SolidColorBrush(Red)));
        });
        Pixel(pixels, 20, 20, 128, 0, 127, 255); Pixel(pixels, 65, 25, 0, 255, 0, 255);
        Pixel(pixels, 11, 61, 0, 0, 255, 255); Pixel(pixels, 30, 80, 255, 0, 0, 255);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2L, device.DrawCalls, "Primitives should share one draw before presentation.");
#endif
#if !MXUI_SKIA_GPU_TEST
        var allocations = device.TargetAllocations;
#endif
        Draw(native, device, c => c.FillRectangle(new(0, 0, 20, 20), Red));
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(allocations, device.TargetAllocations);
#endif
        Assert.AreEqual(2L, device.SubmittedFrames);
    });
    [TestMethod]
    public void WindingParityAndConcavePathsHaveCorrectHoles() => Run((native, device) =>
    {
        RequireNativeWinding(device);
        var rings = new DrawingPathBuilder().AddRectangle(new(10, 10, 100, 100)).AddRectangle(new(35, 35, 50, 50)).Build();
        var evenOdd = Draw(native, device, c => c.FillPath(rings, Red, DrawingFillRule.EvenOdd));
        Pixel(evenOdd, 20, 20, 255, 0, 0, 255); Pixel(evenOdd, 60, 60, 0, 0, 0, 0);
        var nonzero = Draw(native, device, c => c.FillPath(rings, Red)); Pixel(nonzero, 60, 60, 255, 0, 0, 255);
        var concave = new DrawingPathBuilder().MoveTo(10, 10).LineTo(110, 10).LineTo(110, 40).LineTo(40, 40).LineTo(40, 110).LineTo(10, 110).Close().Build();
        var filled = Draw(native, device, c => c.FillPath(concave, Green));
        Pixel(filled, 20, 80, 0, 255, 0, 255); Pixel(filled, 80, 20, 0, 255, 0, 255); Pixel(filled, 80, 80, 0, 0, 0, 0);
    });
    [TestMethod]
    public void NestedPathClipsTransformsAndDpiRemainIndependent() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            c.ClipRectangle(new(4, 4, 56, 56));
            using (c.Save())
            {
                c.ConcatTransform(DrawingTransform.Translation(10, 10));
                ((IPathClipDrawingContext)c).ClipPath(new DrawingPathBuilder().AddRectangle(new(0, 0, 30, 30)).Build());
                using (c.Save())
                {
                    ((IPathClipDrawingContext)c).ClipPath(new DrawingPathBuilder().AddRectangle(new(10, 10, 30, 30)).Build());
                    c.FillRectangle(new(0, 0, 60, 60), Red);
                }
                c.FillRectangle(new(0, 0, 8, 8), Blue);
            }
            c.FillRectangle(new(45, 45, 20, 20), Green);
        }, new(new Size(64, 64), 128, 128, 2, 2));
        Pixel(pixels, 30, 30, 0, 0, 255, 255); Pixel(pixels, 50, 50, 255, 0, 0, 255);
        Pixel(pixels, 75, 30, 0, 0, 0, 0); Pixel(pixels, 105, 105, 0, 255, 0, 255); Pixel(pixels, 124, 124, 0, 0, 0, 0);

#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount, "Path mask targets must be released after the frame.");
#endif
    });
    [TestMethod]
    public void ImagesKeepRgbaSourceCoordinatesSamplingAndCacheOwnership() => Run((native, device) =>
    {
        var image = DrawingImage.FromRgba32(2, 2, [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 128, 255, 255, 255, 255]);
        var pixels = Draw(native, device, c =>
        {
            var images = (IImageSamplingDrawingContext)c;
            images.DrawImage(image, new(0, 0, 2, 2), new(10, 10, 40, 40), ImageSampling.Nearest);
            images.DrawImage(image, new(0, 1, 1, 1), new(70, 10, 20, 20), ImageSampling.Nearest);
        });
        Pixel(pixels, 20, 20, 255, 0, 0, 255); Pixel(pixels, 40, 20, 0, 255, 0, 255);
        Pixel(pixels, 20, 40, 0, 0, 128, 128); Pixel(pixels, 40, 40, 255, 255, 255, 255); Pixel(pixels, 80, 20, 0, 0, 128, 128);
        Draw(native, device, c => ((IImageSamplingDrawingContext)c).DrawImage(image, new(0, 0, 2, 2), new(0, 0, 40, 40), ImageSampling.Nearest));
        Assert.AreEqual(1L, device.ImageUploads);
    });
    [TestMethod]
    public void LinearAndFocalRadialGradientsRunInTheFragmentShader() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            var brushes = (IBrushDrawingContext)c;
            brushes.FillRectangle(new(0, 0, 100, 40), new LinearGradientBrush(Red, Blue));
            brushes.FillRectangle(new(10, 50, 100, 60), new RadialGradientBrush(new Point(.5, .5), .5, .5, new Point(.3, .5), new GradientStop(0, Red), new GradientStop(1, Blue)));
        });
        Assert.IsTrue(WglTestContext.Pixel(pixels, 5, 20)[0] > 235); Assert.IsTrue(WglTestContext.Pixel(pixels, 95, 20)[2] > 235);
        Assert.IsTrue(WglTestContext.Pixel(pixels, 40, 80)[0] > 240, "The offset focal point must retain the initial color.");
        Assert.IsTrue(WglTestContext.Pixel(pixels, 108, 80)[2] > 235);
    });
    [TestMethod]
    public void GroupOpacityIsAppliedOnceAfterOverlappingChildren() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            using (((IOpacityLayerDrawingContext)c).PushOpacity(.5))
            { c.FillRectangle(new(10, 10, 60, 60), Red); c.FillRectangle(new(30, 30, 60, 60), Blue); }
        });
        Pixel(pixels, 20, 20, 128, 0, 0, 128); Pixel(pixels, 50, 50, 0, 0, 128, 128);

#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount);
#endif
    });
    [TestMethod]
    public void RotatedRectangleClipsUseWorldMasksAndRestoreWithTheScope() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            using (c.Save())
            {
                c.ConcatTransform(DrawingTransform.Translation(64, 64).Concat(DrawingTransform.Rotation(Math.PI / 4)));
                c.ClipRectangle(new(-20, -20, 40, 40)); c.FillRectangle(new(-100, -100, 200, 200), Red);
            }
            c.FillRectangle(new(10, 10, 10, 10), Blue);
        });
        Pixel(pixels, 64, 64, 255, 0, 0, 255); Pixel(pixels, 64, 40, 255, 0, 0, 255);
        Pixel(pixels, 44, 44, 0, 0, 0, 0); Pixel(pixels, 15, 15, 0, 0, 255, 255);
    });
    [TestMethod]
    public void NestedLocalBlurWithinOpacityKeepsItsOriginAtHighDpi() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            using (((IOpacityLayerDrawingContext)c).PushOpacity(.5))
            using (((IBoundedRasterEffectLayerDrawingContext)c).PushBlur(1, 1024 * 1024, new Rect(8, 8, 16, 16))) c.FillRectangle(new(8, 8, 16, 16), Red);
        }, new(new Size(64, 64), 128, 128, 2, 1));
        Pixel(pixels, 32, 32, 128, 0, 0, 128); Pixel(pixels, 70, 70, 0, 0, 0, 0);
        Assert.IsTrue(WglTestContext.Pixel(pixels, 15, 32)[3] > 20);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount);
#endif
    });
    [TestMethod]
    public void ResizingReplacesTheFrameTargetWithoutRetainingOldTextures() => Run((native, device) =>
    {
        Draw(native, device, c => c.FillRectangle(new(0, 0, 20, 20), Red));
        using (var session = device.BeginDraw(new(new Size(64, 64), 64, 64, 1, 2), new MaskText(), Owner)) session.Context.FillRectangle(new(0, 0, 64, 64), Blue);

#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2L, device.TargetAllocations);
#endif
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount);
#endif
#if MXUI_SKIA_GPU_TEST
        Assert.AreEqual(64 * 64 * 4L, device.TextureBytes);
#else
        Assert.AreEqual(64 * 64 * 4 + 4L, device.TextureBytes);
#endif
        Publish(device);
        using var frame = device.BeginDraw(new(new Size(64, 64), 64, 64, 1, 2), new MaskText(), Owner);
        Assert.ThrowsExactly<InvalidOperationException>(() => device.BeginDraw(Info, new MaskText(), Owner));
        Assert.ThrowsExactly<InvalidOperationException>(device.Dispose);
    });
    [TestMethod]
    public void BlurAndOffscreenShadowAreGpuLayersAndRespectExplicitClips() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            c.ClipRectangle(new(0, 0, 128, 128)); // DrawingScene's root clip is idempotent.
            var effects = (IBoundedRasterEffectLayerDrawingContext)c;
            using (effects.PushBlur(2, 1024 * 1024, new Rect(40, 40, 30, 30))) c.FillRectangle(new(40, 40, 30, 30), Red);
            using (effects.PushDropShadow(0, 12, 0, Blue, 1024 * 1024, new Rect(-10, 90, 8, 15))) c.FillRectangle(new(-10, 90, 8, 15), Red);
        });
        Pixel(pixels, 55, 55, 255, 0, 0, 255); Assert.IsTrue(WglTestContext.Pixel(pixels, 38, 55)[3] > 20, "Blur must extend beyond source bounds.");
        Pixel(pixels, 5, 97, 0, 0, 255, 255);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount);
#endif
        var clipped = Draw(native, device, c =>
        {
            c.ClipRectangle(new(4, 0, 124, 128));
            using (((IBoundedRasterEffectLayerDrawingContext)c).PushDropShadow(0, 12, 0, Blue, 1024 * 1024, new Rect(-10, 90, 8, 15))) c.FillRectangle(new(-10, 90, 8, 15), Red);
        });
        Pixel(clipped, 5, 97, 0, 0, 0, 0);
    });
    [TestMethod]
    public void FailedBudgetAndAbortDoNotPublishPartialFrames() => Run((native, device) =>
    {
        var before = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Blue));
        var session = device.BeginDraw(Info, new MaskText(), Owner);
        var c = session.Context; c.FillRectangle(new(0, 0, 128, 128), Red);
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IBoundedRasterEffectLayerDrawingContext)c).PushBlur(20, 1, new Rect(0, 0, 128, 128)));
        ((IAbortableDrawingSession)session).Abort(); session.Dispose();
        CollectionAssert.AreEqual(before, native.Read()); Assert.AreEqual(1L, device.SubmittedFrames);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(2, device.TextureCount);
#endif
        Assert.ThrowsExactly<ObjectDisposedException>(() => c.FillRectangle(new(0, 0, 20, 20), Red));
        Draw(native, device, context => context.FillRectangle(new(0, 0, 128, 128), Green));
        Assert.AreEqual(2L, device.SubmittedFrames);
    });
    [TestMethod]
    public unsafe void BorrowedNonzeroFramebufferAndUnpackStateAreRestored() => Run((native, device) =>
    {
        var gl = native.Gl; gl.Viewport(3, 4, 75, 76); gl.Scissor(5, 6, 20, 21); gl.Enable(0x0c11); gl.Enable(0x0b71);
        gl.Enable(0x8c89);
#if !MXUI_GLES
        gl.PolygonMode(0x0408, 0x1b01);
#endif
        gl.PixelStorei(0x0cf5, 8); gl.PixelStorei(0x0cf2, 32); gl.PixelStorei(0x0cf3, 2); gl.PixelStorei(0x0cf4, 3);
        gl.ActiveTexture(0x84c1); gl.BindTexture(0x0de1, native.Texture); gl.ClearColor(.1f, .2f, .3f, .4f);
        var pixels = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Red));
        Pixel(pixels, 70, 70, 255, 0, 0, 255); Assert.AreEqual((int)native.Framebuffer, gl.Integer(0x8ca6));
        Assert.AreEqual(8, gl.Integer(0x0cf5)); Assert.AreEqual(32, gl.Integer(0x0cf2)); Assert.AreEqual(2, gl.Integer(0x0cf3)); Assert.AreEqual(3, gl.Integer(0x0cf4));
        Assert.AreEqual(0x84c1, gl.Integer(0x84e0)); Assert.AreEqual((int)native.Texture, gl.Integer(0x8069));
        Assert.AreEqual((byte)1, gl.IsEnabled(0x0c11)); Assert.AreEqual((byte)1, gl.IsEnabled(0x0b71));
        Assert.AreEqual((byte)1, gl.IsEnabled(0x8c89));
#if !MXUI_GLES
        var polygon = new int[2]; fixed (int* p = polygon) gl.GetIntegerv(0x0b40, p);
        CollectionAssert.AreEqual(new[] { 0x1b01, 0x1b01 }, polygon);
#endif
        var viewport = new int[4]; fixed (int* p = viewport) gl.GetIntegerv(0x0ba2, p); CollectionAssert.AreEqual(new[] { 3, 4, 75, 76 }, viewport);
        gl.CheckError();
    });
    [TestMethod]
    public void ClosedCurvedDashesMatchTheSharedStrokeGeometry() => Run((native, device) =>
    {
        RequireNativeWinding(device);
        var path = new DrawingPathBuilder().MoveTo(20, 65).CubicTo(20, 5, 105, 5, 105, 65).CubicTo(105, 115, 20, 115, 20, 65).Close().Build();
        var style = new DrawingStrokeStyle(8, dashPattern: [16, 10], dashOffset: 5);
        var pixels = Draw(native, device, c => ((IStyledStrokeDrawingContext)c).StrokePath(path, new Color(128, 255, 0, 0), style));
        var outline = path.StrokeToFillPath(style, .125);
        var inside = 0; var outside = 0;
        for (var y = 5; y < 120; y += 3) for (var x = 5; x < 120; x += 3)
        {
            // Sample only points comfortably inside/outside: path edges need not
            // have identical antialiasing on a single-sample stencil target.
            var expected = outline.FillContains(new Point(x + .5, y + .5));
            // Include diagonal neighbors too: Skia's analytic AA can touch a
            // pixel corner even when its center and four axial samples are out.
            if ((from dx in new[] { -2d, 0d, 2d } from dy in new[] { -2d, 0d, 2d }
                select new Point(x + .5 + dx, y + .5 + dy)).Any(p => outline.FillContains(p) != expected)) continue;
            Pixel(pixels, x, y, expected ? 128 : 0, 0, 0, expected ? 128 : 0);
            if (expected) inside++; else outside++;
        }
        Assert.IsTrue(inside > 20 && outside > 20, "Both dash interiors and gaps must be sampled.");
    });
    [TestMethod]
    public void RealDataGridUsesTheGpuRendererAndKeepsRowVirtualization() => Run((native, device) =>
    {
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 128, Height = 128 };
        var reads = 0;
        var accessor = new DrawingDataGridValueAccessor<int, string>(row => { reads++; return "Row " + row; });
        for (var column = 0; column < 32; column++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + column, Width = GridLength.Pixels(60), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20_000).ToArray(); scene.Children.Add(grid);
        var renderer = scene.CreateRenderer().UseGpu2DRender(); renderer.Attach(new Surface(device)); renderer.Resize(Info);
        try
        {
            scene.OnLoaded(); scene.Arrange(new Rect(Info.LogicalSize)); grid.Arrange(new Rect(Info.LogicalSize));
            for (var frame = 1; frame <= 4; frame++) { renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero)); Publish(device); }
            Assert.IsTrue(grid.RealizedRowCount is > 0 and < 20); Assert.IsTrue(grid.RealizedCellCount is > 0 and < 100);
#if !MXUI_SKIA_GPU_TEST
            var root = device.Root;
#endif
            grid.ScrollTo(0, 180.4); renderer.Render(new(5, TimeSpan.Zero, TimeSpan.Zero)); Publish(device); var before = reads;
            grid.ScrollTo(0, 181.4); renderer.Render(new(6, TimeSpan.Zero, TimeSpan.Zero)); Publish(device); Assert.AreEqual(before, reads);
#if !MXUI_SKIA_GPU_TEST
            // Themes may allocate transient opacity/shadow layers. Scrolling must
            // preserve the root target; the total allocation count is not a theme contract.
            Assert.AreSame(root, device.Root);
#endif
            Assert.AreEqual(6L, device.SubmittedFrames);
            Assert.IsTrue(native.Read().Where((_, i) => i % 4 == 3).Any(a => a > 0));
            Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name!.StartsWith("Mxui.Render3D", StringComparison.Ordinal)));
        }
        finally { renderer.Detach(); }
    });
    private sealed class Surface(OpenGlDrawingBackend device) : IRenderSurface, IRenderSurfaceGpuDrawingFeature
    {
        private readonly MaskText _text = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => Gpu2DPixelTests.Info;
        public bool PreservesContents => false;
        public string BackendName => "Native GL test surface";
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public void ResizeGpuDrawing(RenderSurfaceInfo info) { }
        public IDrawingSession BeginGpuDraw(RenderSurfaceInfo info, RenderFrame frame) => device.BeginDraw(info, _text, Owner);
    }
    [TestMethod]
    public void GlyphTilesCacheByLayoutGenerationAndOwnerAndCullHugeText() => Run((native, device) =>
    {
        var text = new MaskText(); TextLayout layout;
        using (var session = device.BeginDraw(Info, text, Owner))
        {
            var c = (ITextLayoutContext)session.Context; layout = c.CreateTextLayout(new("abc"));
            c.DrawTextLayout(layout, new Point(10, 10), Red); c.DrawTextLayout(layout, new Point(10, 40), Blue);
        }
        Publish(device); var pixels = native.Read(); Pixel(pixels, 15, 15, 128, 0, 0, 128); Pixel(pixels, 15, 45, 0, 0, 128, 128);
        Assert.AreEqual(1L, device.TextUploads); Assert.AreEqual(1, text.Rasterizations);
        using (var session = device.BeginDraw(Info, text, Owner))
        {
            ((ITextLayoutContext)session.Context).DrawTextLayout(layout, new Point(0, 0), Green);
            using var huge = new MaskLayout(new("huge"), Owner, 1, new Size(1_000_000_000, 10));
            ((ITextLayoutContext)session.Context).DrawTextLayout(huge, new Point(-900_000_000, 60), Green);
            Assert.AreEqual(2, text.Rasterizations, "Cull before iterating all text tiles.");
            Assert.AreEqual(new Rect(1, 0, 1, 10), ((ITextHitTestContext)session.Context).GetCaretBounds(layout, 1));
        }
        Publish(device);
        using (var session = device.BeginDraw(new(new Size(128, 128), 128, 128, 1, 2), text, Owner))
        {
            Assert.ThrowsExactly<ArgumentException>(() => ((ITextLayoutContext)session.Context).DrawTextLayout(layout, new Point(0, 0), Red));
            using var fresh = ((ITextLayoutContext)session.Context).CreateTextLayout(new("abc"));
            ((ITextLayoutContext)session.Context).DrawTextLayout(fresh, new Point(10, 10), Blue);
        }
        Publish(device); Assert.AreEqual(3L, device.TextUploads); layout.Dispose();
    });
#if !MXUI_SKIA_GPU_TEST
    [TestMethod]
    public void ColorCapableGlyphsReuseMonochromeTilesAcrossForegrounds() => Run((native, device) =>
    {
        var text = new ClassifyingText();
        using (var session = device.BeginDraw(Info, text, Owner))
        {
            var context = (ITextLayoutContext)session.Context;
            using var layout = context.CreateTextLayout(new("two adjacent glyph tiles"));
            context.DrawTextLayout(layout, new(0, 0), Red);
            context.DrawTextLayout(layout, new(0, 15), Blue);
            context.DrawTextLayout(layout, new(-1024, 30), Red);
            context.DrawTextLayout(layout, new(-1024, 45), Blue);
            context.DrawTextLayout(layout, new(-1024, 60), new Color(128, 0, 0, 255));
            Assert.AreEqual(1, text.Masks);
            Assert.AreEqual(2, text.ColorTiles);
            Assert.AreEqual(3L, device.TextUploads);
        }
        Publish(device);
        var pixels = native.Read();
        Pixel(pixels, 4, 5, 128, 0, 0, 128);
        Pixel(pixels, 4, 20, 0, 0, 128, 128);
        Pixel(pixels, 4, 35, 255, 0, 0, 255);
        Pixel(pixels, 4, 50, 0, 0, 255, 255);
        Pixel(pixels, 15, 35, 0, 255, 0, 255);
        Pixel(pixels, 15, 50, 0, 255, 0, 255);
        Pixel(pixels, 15, 65, 0, 128, 0, 128);
    });

    private sealed class ClassifyingText : IOpenGlTextRasterizer, IOpenGlColorTextRasterizer
    {
        private readonly MaskText _metrics = new();
        public int Masks { get; private set; }
        public int ColorTiles { get; private set; }
        public TextLayout Create(TextLayoutRequest request, object owner, long generation)
            => new MaskLayout(request, owner, generation, new Size(1044, 10));
        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
            => _metrics.Rasterize(layout, region, scaleX, scaleY, owner, generation);
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation)
            => _metrics.GetCaretBounds(layout, position, owner, generation);
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation)
            => _metrics.HitTestTextPosition(layout, point, owner, generation);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation)
            => _metrics.GetTextRangeBounds(layout, start, length, owner, generation);

        public DrawingImage RasterizeTile(TextLayout layout, Rect region, double scaleX, double scaleY,
            object owner, long generation, Color foreground, out bool hasColorInk)
        {
            hasColorInk = region.X >= 1024;
            if (hasColorInk) return RasterizeColor(layout, region, scaleX, scaleY, owner, generation, foreground);
            Masks++;
            return Rasterize(layout, region, scaleX, scaleY, owner, generation);
        }

        public DrawingImage RasterizeColor(TextLayout layout, Rect region, double scaleX, double scaleY,
            object owner, long generation, Color foreground)
        {
            ColorTiles++;
            var width = (int)Math.Ceiling(region.Width * scaleX);
            var height = (int)Math.Ceiling(region.Height * scaleY);
            var pixels = new byte[width * height * 4];
            for (var offset = 0; offset < pixels.Length; offset += 4)
            {
                var color = offset / 4 % width < width / 2 ? foreground : Green;
                pixels[offset] = color.R;
                pixels[offset + 1] = color.G;
                pixels[offset + 2] = color.B;
                pixels[offset + 3] = color.A;
            }
            return DrawingImage.FromRgba32(width, height, pixels);
        }
    }
#endif

    [TestMethod]
    public void DrawingValidatesEveryCachedLayoutWithoutQueryingUnsupportedEditorGeometry() => Run((native, device) =>
    {
        var text = new DrawOnlyText();
        using var session = device.BeginDraw(Info, text, Owner);
        var context = (ITextLayoutContext)session.Context;
        using var layout = context.CreateTextLayout(new("ellipsis", constraint: new Size(20, 10),
            trimming: TextLayoutTrimming.CharacterEllipsis, maxLines: 1));
        context.DrawTextLayout(layout, new(10, 10), Red);
        context.DrawTextLayout(layout, new(10, 40), Blue);
        Assert.AreEqual(2, text.Validations, "Cached draws must still validate ownership.");
        Assert.AreEqual(1, text.Rasterizations);
        Assert.AreEqual(1L, device.TextUploads);
        Assert.ThrowsExactly<NotSupportedException>(() => ((ITextRangeGeometryContext)session.Context).GetTextRangeBounds(layout, 0, 0));
        using var foreign = new MaskLayout(new("foreign"), new object(), 1);
        Assert.ThrowsExactly<ArgumentException>(() => context.DrawTextLayout(foreign, new(-1000, 0), Red));
        using var stale = new MaskLayout(new("stale"), Owner, 2);
        Assert.ThrowsExactly<ArgumentException>(() => context.DrawTextLayout(stale, new(0, 0), Red));
        layout.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => context.DrawTextLayout(layout, new(0, 0), Red));
        Assert.AreEqual(1, text.Rasterizations, "Rejected layouts must not allocate glyph masks.");
        session.Dispose(); Publish(device);
        var pixels = native.Read(); Pixel(pixels, 15, 15, 128, 0, 0, 128); Pixel(pixels, 15, 45, 0, 0, 128, 128);
    });
    private sealed class DrawOnlyText : IOpenGlTextRasterizer, IDrawingGlyphLayoutValidator
    {
        readonly MaskText _source = new();
        internal int Validations;
        internal int Rasterizations => _source.Rasterizations;
        public void ValidateTextLayout(TextLayout layout, object owner, long generation)
        { Validations++; _source.GetTextRangeBounds(layout, 0, 0, owner, generation); }
        public TextLayout Create(TextLayoutRequest request, object owner, long generation) => _source.Create(request, owner, generation);
        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
            => _source.Rasterize(layout, region, scaleX, scaleY, owner, generation);
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => throw new NotSupportedException("Editor geometry unavailable.");
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => throw new NotSupportedException("Editor geometry unavailable.");
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => throw new NotSupportedException("Editor geometry unavailable.");
    }
    [TestMethod]
    public void ContextLossAbandonsActiveScopesAndDisposalReleasesAllOwnedTextures() => Run((native, device) =>
    {
        var lost = CreateDevice(native); var session = lost.BeginDraw(Info, new MaskText(), Owner);
        session.Context.Save(); ((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5); session.Context.FillRectangle(new(0, 0, 20, 20), Red);
        lost.Abandon(); session.Dispose(); lost.Dispose(); Assert.AreEqual(0L, lost.TextureBytes);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(0, lost.TextureCount);
#endif
        // Abandon models a destroyed context. Restore the test host before using another device.
        native.Gl.BindFramebuffer(0x8d40, native.Framebuffer);
        Draw(native, device, c => c.FillRectangle(new(0, 0, 20, 20), Red));
        device.Dispose(); Assert.AreEqual(0L, device.TextureBytes);
#if !MXUI_SKIA_GPU_TEST
        Assert.AreEqual(0, device.TextureCount);
#endif
    });
    [TestMethod]
    public void FractionalDpiAndTranslationDoNotResampleNativeGlyphPixels() => Run((native, device) =>
    {
        var info = new RenderSurfaceInfo(new Size(128 / 1.5, 128 / 1.25), 128, 128, 1.5, 1.25, 1);
        var text = new FractionalPitchText(); TextLayout layout;
        using (var session = device.BeginDraw(info, text, Owner))
        {
            var c = (ITextLayoutContext)session.Context;
            layout = c.CreateTextLayout(new("sharp"));
            c.ConcatTransform(DrawingTransform.Translation(0.2, 0.16));
            c.DrawTextLayout(layout, new(3.2, 8.1), Red);
        }
        Publish(device);
        var pixels = native.Read();
        for (var i = 0; i < 29; i++) Pixel(pixels, 5 + i, 13, i % 2 == 0 ? 255 : 0, 0, 0, i % 2 == 0 ? 255 : 0);
        using (layout)
        using (var session = device.BeginDraw(info, text, Owner))
            ((ITextLayoutContext)session.Context).DrawTextLayout(layout, new(3.4, 8.3), Blue);
        Publish(device); Assert.AreEqual(1L, device.TextUploads, "Pixel fitting must not fragment the glyph cache.");
    });
    [TestMethod]
    public void FractionalHeightAndFittedOriginPreserveBottomGlyphRow() => Run((native, device) =>
    {
        var text = new FractionalPitchText();
        foreach (var scale in new[] { 1.0, 1.46, 1.9, 2.0 })
        {
            var info = new RenderSurfaceInfo(new Size(128 / scale, 128 / scale), 128, 128, scale, scale, 1);
            var tileHeight = (int)Math.Ceiling(10.1 * scale);
            foreach (var physY in new[] { 7.5, 7.6, 8.0 })
            {
                using (var session = device.BeginDraw(info, text, Owner))
                {
                    var c = (ITextLayoutContext)session.Context;
                    using var layout = c.CreateTextLayout(new("Agjpy"));
                    c.DrawTextLayout(layout, new(4.0 / scale, physY / scale), Red);
                }
                Publish(device);
                var pixels = native.Read();
                var fittedY = (int)Math.Floor(physY + 0.5);
                var bottomRow = fittedY + tileHeight - 1;
                Pixel(pixels, 4, bottomRow, 255, 0, 0, 255);
            }
        }
    });
    [TestMethod]
    public void ZoomChangesMaskResolutionCachesItsBucketAndRetiresObsoleteMasks() => Run((native,device) =>
    {
        Draw(native,device,c=>{});
        var baseBytes=device.TextureBytes;
        var text=new FractionalPitchText();using var layout=text.Create(new("zoom"),Owner,1);
        void Frame(double x,double y,RenderSurfaceInfo? info=null)
        {
            using(var session=device.BeginDraw(info??Info,text,Owner))
            {
                var c=(ITextLayoutContext)session.Context;
                c.ConcatTransform(DrawingTransform.Scaling(x,y));c.DrawTextLayout(layout,new(0,0),Red);
            }
            Publish(device);
        }
        Frame(2,3);
        var pixels=native.Read();
        for(var x=2;x<38;x++)Pixel(pixels,x,8,x%2==0?255:0,0,0,x%2==0?255:0);
        Assert.AreEqual(baseBytes+41*31*4,device.TextureBytes);
        Frame(2,3);Assert.AreEqual(1L,device.TextUploads);
        Frame(2.01,3.01);Frame(2.02,3.02);Assert.AreEqual(2L,device.TextUploads);
        Frame(1,1);Assert.AreEqual(3L,device.TextUploads);
        Assert.AreEqual(baseBytes+21*11*4,device.TextureBytes,"Old magnification must not accumulate masks.");
        var dpi=new RenderSurfaceInfo(new Size(102.4,102.4),128,128,1.25,1.25,1);
        Frame(1,1,dpi);Assert.AreEqual(4L,device.TextUploads);
        Assert.AreEqual(baseBytes+26*13*4,device.TextureBytes,"DPI change is significant even without a generation change.");
        layout.Dispose();
        Draw(native,device,c=>{},dpi);Assert.AreEqual(baseBytes,device.TextureBytes);
    });
    private sealed class FractionalPitchText : IOpenGlTextRasterizer
    {
        public TextLayout Create(TextLayoutRequest request, object owner, long generation)
            => new MaskLayout(request, owner, generation, new Size(20.3, 10.1));
        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        {
            var width = (int)Math.Ceiling(region.Width * scaleX); var height = (int)Math.Ceiling(region.Height * scaleY);
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
            { var i = (y * width + x) * 4; pixels[i] = pixels[i + 1] = pixels[i + 2] = 255; pixels[i + 3] = x % 2 == 0 ? (byte)255 : (byte)0; }
            return DrawingImage.FromRgba32(width, height, pixels);
        }
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => new(position, 0, 1, 10);
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => (int)point.X;
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => [];
    }
    private sealed class MaskLayout(TextLayoutRequest request, object owner, long generation, Size? size = null)
        : TextLayout(request, new TextLayoutMetrics(size ?? new Size(20, 10), []))
    {
        internal readonly object Owner = owner;
        internal readonly long Generation = generation;
        protected override void DisposeCore() { }
    }
    private sealed class MaskText : IOpenGlTextRasterizer
    {
        internal int Rasterizations;
        public TextLayout Create(TextLayoutRequest request, object owner, long generation) => new MaskLayout(request, owner, generation);
        private static void Validate(TextLayout layout, object owner, long generation)
        {
            if (layout.IsDisposed) throw new ObjectDisposedException(nameof(layout));
            if (layout is not MaskLayout mask || mask.Owner != owner || mask.Generation != generation) throw new ArgumentException("Foreign layout.");
        }
        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        {
            Validate(layout, owner, generation); Rasterizations++;
            var width = (int)Math.Ceiling(region.Width * scaleX); var height = (int)Math.Ceiling(region.Height * scaleY);
            var pixels = new byte[width * height * 4];
            for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = pixels[i + 1] = pixels[i + 2] = 255; pixels[i + 3] = 128; }
            return DrawingImage.FromRgba32(width, height, pixels);
        }
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) { Validate(layout, owner, generation); return new(position, 0, 1, 10); }
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) { Validate(layout, owner, generation); return (int)point.X; }
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) { Validate(layout, owner, generation); return length == 0 ? [] : [new(start, 0, length, 10)]; }
    }
}
