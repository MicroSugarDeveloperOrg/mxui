using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.SkiaGpu.Tests;

public sealed unsafe partial class Gpu2DPixelTests
{
    [TestMethod]
    public void BoundedFiltersUseLocalTransformedExtentsOnLargeSurfaces() => Run((native, device) =>
    {
        var info = new RenderSurfaceInfo(new Size(3840, 2160), 3840, 2160, 1, 1);
        native.ResizeTarget(info.PixelWidth, info.PixelHeight);
        Draw(native, device, c =>
        {
            var effects = (IBoundedRasterEffectLayerDrawingContext)c;
            using (effects.PushBlur(2, 32_768, new Rect(40, 40, 30, 30)))
                c.FillRectangle(new(40, 40, 30, 30), Red);
            using (effects.PushDropShadow(0, 12, 0, Blue, 4096, new Rect(-10, 90, 8, 15)))
                c.FillRectangle(new(-10, 90, 8, 15), Red);
            using (c.Save())
            {
                c.ConcatTransform(DrawingTransform.Translation(100, 100).Concat(DrawingTransform.Scaling(2, 3)));
                // 20x30 input plus 18 physical pixels each side, rounded = 56x66x8.
                Assert.ThrowsExactly<InvalidOperationException>(() => effects.PushBlur(2, 29_567, new Rect(0, 0, 10, 10)));
                using (effects.PushBlur(2, 29_568, new Rect(0, 0, 10, 10)))
                    c.FillRectangle(new(0, 0, 10, 10), Green);
            }
            using (effects.PushBlur(1, 64_000, new Rect(200, 200, 20, 20)))
            using (effects.PushDropShadow(1, -3, 4, Blue, 64_000, new Rect(200, 200, 20, 20)))
                c.FillRectangle(new(200, 200, 20, 20), Red);
        }, info);
        var pixels = native.Read(info.PixelHeight);
        Pixel(pixels, 55, 55, 255, 0, 0, 255);
        Pixel(pixels, 5, 97, 0, 0, 255, 255);
        Assert.IsTrue(WglTestContext.Pixel(pixels, 38, 55)[3] > 20);
        var session = device.BeginDraw(info, new MaskText(), Owner);
        ((IBoundedRasterEffectLayerDrawingContext)session.Context).PushBlur(2, 32_768, new Rect(40, 40, 30, 30));
        ((IAbortableDrawingSession)session).Abort(); session.Dispose(); device.CompleteFrame(false);
        Draw(native, device, c => c.FillRectangle(new(50, 50, 20, 20), Green), info);
        Pixel(native.Read(info.PixelHeight), 60, 60, 0, 255, 0, 255);
        native.ResizeTarget(128, 128);
    });

    [TestMethod]
    public void LargeSurfaceOpacityDoesNotReserveFilterScratchBuffers() => Run((native, device) =>
    {
        var info = new RenderSurfaceInfo(new Size(3840, 2160), 3840, 2160, 1, 1);
        native.ResizeTarget(info.PixelWidth, info.PixelHeight);
        for (var frame = 0; frame < 4; frame++)
        {
            Draw(native, device, context =>
            {
                using (context.Save())
                {
                    context.ConcatTransform(DrawingTransform.Translation(4, 4));
                    using (context.Save())
                    {
                        using var opacity = ((IOpacityLayerDrawingContext)context).PushOpacity(0.5);
                        context.FillRectangle(new(0, 0, 32, 32), Red);
                    }
                }
                context.FillRectangle(new(50, 50, 20, 20), Green);
            }, info);
            var pixels = native.Read(info.PixelHeight);
            Pixel(pixels, 12, 12, 128, 0, 0, 128);
            Pixel(pixels, 60, 60, 0, 255, 0, 255);
        }
        native.ResizeTarget(128, 128);
        // Returning from a maximized frame must also leave the following page clean.
        Pixel(Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Blue)),
            64, 64, 0, 0, 255, 255);
    });

    [TestMethod]
    public void LayerAdmissionReclaimsCachesTracksNestedClipsAndReleasesAbort() => Run((native, device) =>
    {
        var info = new RenderSurfaceInfo(new Size(3840, 2160), 3840, 2160, 1, 1);
        native.ResizeTarget(info.PixelWidth, info.PixelHeight);
        var image = DrawingImage.FromRgba32(512, 512, new byte[512 * 512 * 4]);
        Draw(native, device, c => ((IImageDrawingContext)c).DrawImage(image, new(0, 0, 512, 512), new(0, 0, 8, 8)), info);
        var rootBytes = (long)info.PixelWidth * info.PixelHeight * 4;
        Assert.IsTrue(device.TextureBytes > rootBytes);
        Draw(native, device, c =>
        {
            using var outer = ((IOpacityLayerDrawingContext)c).PushOpacity(.5);
            c.ClipRectangle(new(0, 0, 32, 32));
            using var inner = ((IOpacityLayerDrawingContext)c).PushOpacity(.5);
            c.FillRectangle(new(0, 0, 32, 32), Red);
        }, info);
        Assert.AreEqual(rootBytes, device.TextureBytes, "Idle cached uploads should yield to live layers.");
        Pixel(native.Read(info.PixelHeight), 12, 12, 64, 0, 0, 64);
        var session = device.BeginDraw(info, new MaskText(), Owner);
        ((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5);
        Assert.ThrowsExactly<InvalidOperationException>(() => ((IOpacityLayerDrawingContext)session.Context).PushOpacity(.5));
        ((IAbortableDrawingSession)session).Abort();session.Dispose();device.CompleteFrame(false);
        Draw(native, device, c =>
        {
            using var opacity = ((IOpacityLayerDrawingContext)c).PushOpacity(.5);
            c.FillRectangle(new(0, 0, 32, 32), Green);
        }, info);
        Pixel(native.Read(info.PixelHeight), 12, 12, 0, 128, 0, 128);
    });

    [TestMethod]
    public void FractionalDpiGlyphMasksKeepTheirPhysicalPixelPitch() => Run((native, device) =>
    {
        var info = new RenderSurfaceInfo(new Size(128 / 1.5, 128 / 1.5), 128, 128, 1.5, 1);
        var text = new StripeText();
        using var layout = text.Create(new TextLayoutRequest("mask"), Owner, 1);
        using (var session = device.BeginDraw(info, text, Owner))
            ((ITextLayoutContext)session.Context).DrawTextLayout(layout, new Point(0, 0), Red);
        device.CompleteFrame(true);
        var pixels = native.Read();
        for (var x = 2; x < 74; x++)
            Pixel(pixels, x, 5, x % 2 == 0 ? 255 : 0, 0, 0, x % 2 == 0 ? 255 : 0);
        Pixel(pixels, 80, 5, 0, 0, 0, 0);
    });

    private sealed class StripeText : IDrawingGlyphRasterizer
    {
        private readonly MaskText _metrics = new();
        public TextLayout Create(TextLayoutRequest request, object owner, long generation)
            => new MaskLayout(request, owner, generation, new Size(52.3, 12));
        public DrawingImage Rasterize(TextLayout layout, Rect region, double scaleX, double scaleY, object owner, long generation)
        {
            var width = (int)Math.Ceiling(region.Width * scaleX); var height = (int)Math.Ceiling(region.Height * scaleY);
            var bytes = new byte[width * height * 4];
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
            {
                var index = (y * width + x) * 4;
                bytes[index] = bytes[index + 1] = bytes[index + 2] = 255;
                bytes[index + 3] = (byte)(x % 2 == 0 ? 255 : 0);
            }
            return DrawingImage.FromRgba32(width, height, bytes);
        }
        public Rect GetCaretBounds(TextLayout layout, int position, object owner, long generation) => _metrics.GetCaretBounds(layout, position, owner, generation);
        public int HitTestTextPosition(TextLayout layout, Point point, object owner, long generation) => _metrics.HitTestTextPosition(layout, point, owner, generation);
        public IReadOnlyList<Rect> GetTextRangeBounds(TextLayout layout, int start, int length, object owner, long generation) => _metrics.GetTextRangeBounds(layout, start, length, owner, generation);
    }

    [TestMethod]
    public void UnscopedClipAndTransformDoNotLeakIntoTheReusedSurface() => Run((native, device) =>
    {
        Draw(native, device, c =>
        {
            c.ClipRectangle(new(0, 0, 8, 8));
            c.ConcatTransform(DrawingTransform.Translation(2, 2));
            c.FillRectangle(new(0, 0, 128, 128), Red);
        });
        var recovered = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Green));
        Pixel(recovered, 1, 1, 0, 255, 0, 255);
        Pixel(recovered, 100, 100, 0, 255, 0, 255);
    });

    [TestMethod]
    public void SealedFrameIsInvisibleUntilAllObserversAcceptIt() => Run((native, device) =>
    {
        var original = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Blue));
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
            session.Context.FillRectangle(new(0, 0, 128, 128), Red);
        // Models a later frame observer throwing after the renderer sealed its session.
        CollectionAssert.AreEqual(original, native.Read());
        Assert.ThrowsExactly<InvalidOperationException>(() => device.BeginDraw(Info, new MaskText(), Owner));
        device.CompleteFrame(false);
        CollectionAssert.AreEqual(original, native.Read());
        Assert.AreEqual(1L, device.SubmittedFrames);
        var recovered = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Green));
        Pixel(recovered, 64, 64, 0, 255, 0, 255);
        Assert.AreEqual(2L, device.SubmittedFrames);
    });

    [TestMethod]
    public void AbortUnbalancedEffectsRestoresTheNextFrame() => Run((native, device) =>
    {
        var original = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Blue));
        var session = device.BeginDraw(Info, new MaskText(), Owner);
        session.Context.Save();
        session.Context.ClipRectangle(new(0, 0, 8, 8));
        ((IRasterEffectLayerDrawingContext)session.Context).PushBlur(3, 1_000_000);
        session.Context.FillRectangle(new(0, 0, 128, 128), Red);
        ((IAbortableDrawingSession)session).Abort();
        session.Dispose(); device.CompleteFrame(false);
        CollectionAssert.AreEqual(original, native.Read());
        var recovered = Draw(native, device, c => c.FillRectangle(new(0, 0, 128, 128), Green));
        Pixel(recovered, 100, 100, 0, 255, 0, 255);
    });

    [TestMethod]
    public void ExtraTextureUnitsAndPixelStoresSurviveSealingAndPresentation() => Run((native, device) =>
    {
        var gl = native.Gl;
        gl.ActiveTexture(0x84c3); gl.BindTexture(0x0de1, native.Texture);
        gl.PixelStorei(0x0cf2, 19); gl.PixelStorei(0x0cf3, 2); gl.PixelStorei(0x0cf4, 3);
        using (var session = device.BeginDraw(Info, new MaskText(), Owner))
            ((IImageDrawingContext)session.Context).DrawImage(DrawingImage.FromRgba32(1, 1, [255, 0, 0, 255]),
                new(0, 0, 1, 1), new(0, 0, 128, 128));
        CheckState(); device.CompleteFrame(true); CheckState();
        Pixel(native.Read(), 64, 64, 255, 0, 0, 255);
        void CheckState()
        {
            Assert.AreEqual(0x84c3, gl.Integer(0x84e0));
            Assert.AreEqual((int)native.Texture, gl.Integer(0x8069));
            Assert.AreEqual(19, gl.Integer(0x0cf2));
            Assert.AreEqual(2, gl.Integer(0x0cf3)); Assert.AreEqual(3, gl.Integer(0x0cf4));
            gl.CheckError();
        }
    });

    [TestMethod]
    public void RejectedEffectBudgetAndPhysicalRadiusDoNotCorruptTheFrame() => Run((native, device) =>
    {
        var pixels = Draw(native, device, c =>
        {
            var effects = (IRasterEffectLayerDrawingContext)c;
            Assert.ThrowsExactly<InvalidOperationException>(() => effects.PushBlur(2, 1));
            using (c.Save())
            {
                c.ConcatTransform(DrawingTransform.Scaling(16, 16));
                Assert.ThrowsExactly<NotSupportedException>(() => effects.PushBlur(33, 1_000_000));
            }
            c.FillRectangle(new(0, 0, 128, 128), Green);
        });
        Pixel(pixels, 64, 64, 0, 255, 0, 255);
    });
}
