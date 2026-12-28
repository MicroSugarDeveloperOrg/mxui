using MicroSugar.Mxui.ContractTests;
#if MXUI_TEST_METAL_EFFECTS
using Metal;
using MetalKit;
using MicroSugar.Mxui.Rendering.Metal;
#endif
using CoreGraphics;
using MicroSugar.Mxui.Rendering.Tests;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
#if IOS
using Session = MicroSugar.Mxui.iOS.Rendering.IOSDrawingSession;
namespace MicroSugar.Mxui.iOS.Rendering.Tests;
#else
using CoreAnimation;
using Session = MicroSugar.Mxui.macOS.Rendering.MacOSDrawingSession;
namespace MicroSugar.Mxui.macOS.Rendering.Tests;
#endif

[TestClass]
public sealed class AppleImageDrawingTests
{
    [TestMethod]
    public void FontWeightInk()
    {
        var info = new RenderSurfaceInfo(new Size(480, 64), 480, 64, 1, 1);
        using (var session = new Session(info, new object(), _ => { }, () => { }))
        {
            foreach (var (label, size, weight, old) in new[]
            {
                ("Save", 14, FontWeight.Medium, FontWeight.Normal),
                ("保存", 14, FontWeight.Medium, FontWeight.Normal),
                ("Navigation", 16, FontWeight.SemiBold, FontWeight.Bold),
                ("导航标题", 16, FontWeight.SemiBold, FontWeight.Bold)
            })
            {
                using var before = session.CreateTextLayout(new TextLayoutRequest(label, new FontDescriptor(null, size, old)));
                using var after = session.CreateTextLayout(new TextLayoutRequest(label, new FontDescriptor(null, size, weight)));
                Console.WriteLine($"Label {label} {size} {weight} widths={before.Metrics.Size.Width} -> {after.Metrics.Size.Width}");
                Assert.IsTrue(after.Metrics.Size.Width > 0);
            }
        }

        foreach (var family in new string?[] { null, "Helvetica Neue" })
        {
            long previous = 0;
            foreach (var weight in new[] { 100, 300, 400, 500, 600, 700 })
            {
                var font = new FontDescriptor(family, 32, FontWeightExtensions.FromOpenTypeWeight(weight));
                byte[]? frame = null;
                using (var session = new Session(info, new object(), image => frame = ReadPixels(image), () => { }))
                {
                    using var layout = session.CreateTextLayout(new TextLayoutRequest("Button Title", font));
                    session.DrawTextLayout(layout, new Point(4, 0), Colors.Black);
                    Console.Write($"Weight {family ?? "System"} {weight} width={layout.Metrics.Size.Width} ");
                }
                var pixels = frame ?? throw new InvalidOperationException("Missing glyph frame.");
                long ink = 0;
                for (int i = 3; i < pixels.Length; i += 4) ink += pixels[i];
                Console.WriteLine($"ink={ink} sha={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))}");
                Assert.IsTrue(ink > 0 && (weight == 400 ? ink > previous : ink >= previous), $"{family} {weight}: {ink} after {previous}");
                previous = ink;
            }
        }
    }

    [TestMethod]
    public void PlainLineEnd() => CheckLineEnd(false);

    [TestMethod]
    public void RichLineEnd() => CheckLineEnd(true);

    private static void CheckLineEnd(bool rich) =>
        Capture(false, 16, context => TextLineEndContract.Verify((IMultilineTextGeometryContext)context, rich, .05));

    [TestMethod]
    public void RasterColorFilters() => CheckFilters(false);

#if MXUI_TEST_METAL_EFFECTS
    [TestMethod]
    public void MetalColorFilters() => CheckFilters(true);
#endif

    private static void CheckFilters(bool metal)
    {
        for (int i = 0; i < ColorFilterPixelContract.Count; i++)
        {
            var pixels = Capture(metal, ColorFilterPixelContract.Size, context => ColorFilterPixelContract.Draw(context, i));
            for (int p = 0; p < pixels.Length; p += 4)
            {
                int alpha = pixels[p + 3];
                if (alpha == 0) continue;
                for (int c = p; c < p + 3; c++)
                    pixels[c] = (byte)Math.Min(255, (pixels[c] * 255 + alpha / 2) / alpha);
            }
            ColorFilterPixelContract.Check(pixels, i);
        }
    }

#if MXUI_TEST_PIXEL_EFFECTS
    [TestMethod]
    public void RasterPixelEffects() => CheckPixelEffects(false);

#if MXUI_TEST_METAL_EFFECTS
    [TestMethod]
    public void MetalPixelEffects() => CheckPixelEffects(true);
#endif

    private static void CheckPixelEffects(bool metal)
    {
        for (int i = 0; i < PixelEffectPixelContract.Count; i++)
        {
            var pixels = Capture(metal, PixelEffectPixelContract.Size, context => PixelEffectPixelContract.Draw(context, i));
            for (int p = 0; p < pixels.Length; p += 4)
            {
                int alpha = pixels[p + 3];
                if (alpha == 0) continue;
                for (int c = p; c < p + 3; c++)
                    pixels[c] = (byte)Math.Min(255, (pixels[c] * 255 + alpha / 2) / alpha);
            }
            PixelEffectPixelContract.Check(pixels, i);
        }
    }

#endif
    private static byte[] Capture(bool metal, int side, Action<IDrawingContext> Paint)
    {
        var info = new RenderSurfaceInfo(new Size(side, side), side, side, 1, 1);
#if MXUI_TEST_METAL_EFFECTS
        if (metal)
        {
            var device = MTLDevice.SystemDefault ?? throw new NotSupportedException("Metal unavailable");
            using var view = new MTKView(new CoreGraphics.CGRect(0, 0, side, side), device)
                { Paused = true, DrawableSize = new CoreGraphics.CGSize(side, side) };
            using var backend = new MetalDrawingBackend(device, 64L << 20, a => a(), () => { }, ex => throw ex);
            using var frame = backend.Acquire(view) ?? throw new InvalidOperationException("No drawable");
            using (var drawing = backend.BeginDraw(info, new AppleMetalGlyphRasterizer(), new object()))
                Paint(drawing.Context);
            var command = frame.PrepareExternalEncoding();
            using var buffer = device.CreateBuffer((nuint)(side * side * 4), MTLResourceOptions.StorageModeShared)!;
            using (var blit = command.BlitCommandEncoder!)
            {
                blit.CopyFromTexture(backend.Root!.Texture.Native, 0, 0, new MTLOrigin(0, 0, 0),
                    new MTLSize(side, side, 1), buffer, 0, (nuint)(side * 4), (nuint)(side * side * 4));
                blit.EndEncoding();
            }
            command.Commit();
            command.WaitUntilCompleted();
            Assert.AreEqual(MTLCommandBufferStatus.Completed, command.Status);
            var rgba = new byte[side * side * 4];
            System.Runtime.InteropServices.Marshal.Copy(buffer.Contents, rgba, 0, rgba.Length);
            for (int i = 0; i < rgba.Length; i += 4)
                (rgba[i], rgba[i + 2]) = (rgba[i + 2], rgba[i]);
            return rgba;
        }
#endif
        byte[]? pixels = null;
        using (var session = new Session(info, new object(), image => pixels = ReadPixels(image), () => { }))
            Paint(session.Context);
        return pixels ?? throw new InvalidOperationException("No bitmap published.");
    }

    [TestMethod]
    public void RasterEffectsFollowElementTransform() => MeasureEffects(false);

#if MXUI_TEST_METAL_EFFECTS
    [TestMethod]
    public void MetalEffectsFollowElementTransform() => MeasureEffects(true);
#endif

    private static void MeasureEffects(bool metal)
    {
        const int side = 320;

        foreach (var (x, y, angle, sx, sy) in new[]
                 { (1, 1, 0, 2, 2), (4, 4, 0, 8, 8), (3, 1, 0, 6, 2), (3, 1, 90, 2, 6), (2, 2, 90, 4, 4) })
        {
            var pixels = Draw(x, y, angle, false);
            var (horizontal, vertical) = EffectTransformProbe.EdgeWidths((i, j) => pixels[(j * side + i) * 4 + 3], 160, 160);
            Console.WriteLine($"blur {x}x{y} rotation={angle} widths={horizontal},{vertical}");
            Assert.AreEqual(EffectTransformProbe.TenToNinety * sx, horizontal, 1.5);
            Assert.AreEqual(EffectTransformProbe.TenToNinety * sy, vertical, 1.5);
        }
        var shadow = Draw(2, 2, 90, true);
        Assert.AreEqual("0000FFFF", Convert.ToHexString(shadow, (190 * side + 160) * 4, 4));
        Assert.AreEqual(0, shadow[(160 * side + 190) * 4 + 3]);
        Assert.AreEqual("FF0000FF", Convert.ToHexString(shadow, (160 * side + 160) * 4, 4));

        byte[] Draw(int x, int y, int angle, bool isShadow)
        {
            return Capture(metal, side, Paint);
            void Paint(IDrawingContext session)
            {
                using var state = session.Save();
                session.ConcatTransform(DrawingTransform.Translation(160, 160));
                session.ConcatTransform(EffectTransformProbe.ScaleThenRotate(x, y, angle));
                var fx = (IRasterEffectLayerDrawingContext)session;
                using var layer = isShadow ? fx.PushDropShadow(0, 8, 0, Colors.Blue, 64L << 20) : fx.PushBlur(2, 64L << 20);
                var radius = isShadow ? 10 : 20;
                session.FillRectangle(new Rect(-radius, -radius, radius * 2, radius * 2), Colors.Red);
            }
        }
    }

    [TestMethod]
    public void SolidRectanglesAndPathsPreserveSrgbChannels()
    {
        var info = new RenderSurfaceInfo(new Size(4, 1), 4, 1, 1, 1);
        var blue = Color.FromRgb(0, 92, 139);
        var gray = Color.FromRgb(129, 129, 129);
        byte[]? pixels = null;
        using (var session = new Session(info, new object(), image => pixels = ReadPixels(image), () => { }))
        {
            session.FillRectangle(new Rect(0, 0, 1, 1), blue);
            session.FillPath(new DrawingPathBuilder().AddRectangle(new Rect(1, 0, 1, 1)).Build(), blue);
            session.FillRectangle(new Rect(2, 0, 1, 1), gray);
            session.FillPath(new DrawingPathBuilder().AddRectangle(new Rect(3, 0, 1, 1)).Build(), gray);
        }

        CollectionAssert.AreEqual(new byte[]
        {
            0, 92, 139, 255, 0, 92, 139, 255, 129, 129, 129, 255, 129, 129, 129, 255
        }, pixels);
    }

    [TestMethod]
    public void TextLayoutAndDirectTextPreserveSrgbChannels()
    {
        // Fully covered glyph pixels (A = 255) carry the requested sRGB channels unchanged, for both text paths.
        var info = new RenderSurfaceInfo(new Size(64, 128), 64, 128, 1, 1);
        var blue = Color.FromRgb(0, 92, 139);
        CGImage? published = null;
        using (var session = new Session(info, new object(), image => published = image.Clone(), () => { }))
        {
            using var layout = session.CreateTextLayout(new TextLayoutRequest("\u2588", new FontDescriptor(fontSize: 48)));
            session.DrawTextLayout(layout, new Point(4, 0), blue);
            session.DrawText("\u2588", new Point(4, 64), blue, new FontDescriptor(fontSize: 48));
        }
        using var image = published ?? throw new InvalidOperationException("The session published no frame.");
        var pixels = ReadPixels(image);
        var stride = (int)image.BytesPerRow;
        foreach (var (top, label) in new[] { (0, "DrawTextLayout"), (64, "DrawText") })
        {
            var covered = 0;
            for (var y = top; y < top + 64; y++)
            for (var x = 0; x < 64; x++)
            {
                var i = y * stride + x * 4;
                if (pixels[i + 3] != 255) continue;
                covered++;
                Assert.AreEqual((0, 92, 139), ((int)pixels[i], (int)pixels[i + 1], (int)pixels[i + 2]), $"{label} pixel ({x},{y})");
            }
            Assert.IsTrue(covered > 100, $"{label} produced {covered} fully covered glyph pixels.");
        }
    }

    [TestMethod]
    public void PremultipliedRasterFramesMatchTheImagePathAtFractionalScaleAndClip()
    {
        using var buffers = new AppleFrameBufferPool();
        var info = new RenderSurfaceInfo(new Size(3.7, 2.9), 5, 4, 1.25, 1);
        var straight = new byte[info.PixelWidth * info.PixelHeight * 4];
        var rowBytes = info.PixelWidth * 4 + 8;
        var premultiplied = new byte[rowBytes * info.PixelHeight];
        for (var i = 0; i < straight.Length; i += 4)
        {
            var top = i / (info.PixelWidth * 4) < info.PixelHeight / 2;
            straight[i] = top ? (byte)255 : (byte)0;
            straight[i + 2] = top ? (byte)0 : (byte)255;
            straight[i + 3] = 128;
            var offset = i / (info.PixelWidth * 4) * rowBytes + i % (info.PixelWidth * 4);
            premultiplied[offset] = top ? (byte)128 : (byte)0;
            premultiplied[offset + 2] = top ? (byte)0 : (byte)128;
            premultiplied[offset + 3] = 128;
        }
        using var native = CopyRasterFrame();
        CGImage CopyRasterFrame()
        {
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(premultiplied, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { return buffers.CopyRgbaFrame(info, pin.AddrOfPinnedObject(), rowBytes); }
            finally { pin.Free(); }
        }
        Array.Clear(premultiplied);
        var image = DrawingImage.FromRgba32(info.PixelWidth, info.PixelHeight, straight);

        byte[] Capture(bool useRasterFrame)
        {
            byte[]? result = null;
            using (var session = new Session(info, new object(), value => result = ReadPixels(value), () => { }))
            {
                session.FillRectangle(new Rect(info.LogicalSize), Colors.Green);
                session.ClipRectangle(new Rect(0.8, 0, 2.4, info.LogicalSize.Height));
                if (useRasterFrame) session.DrawRasterFrame(native);
                else session.DrawImage(image, new Rect(0, 0, info.PixelWidth, info.PixelHeight),
                    new Rect(0, 0, info.PixelWidth / info.ScaleX, info.PixelHeight / info.ScaleY));
            }
            return result ?? throw new InvalidOperationException("No raster frame was published.");
        }

        CollectionAssert.AreEqual(Capture(useRasterFrame: false), Capture(useRasterFrame: true));
    }

#if !IOS
    [TestMethod]
    public void PublishedBitmapSurvivesLaterRendersAndPoolDisposal()
    {
        using var pool = new AppleFrameBufferPool();
        var info = new RenderSurfaceInfo(new Size(2, 2), 2, 2, 1, 1);
        var layoutOwner = new object();
        var effects = new DrawingRasterEffectCache();
        CGImage CreateFrame(AppleFrameBufferPool? buffers, Rect bounds, Color color)
        {
            CGImage? snapshot = null;
            using (var session = new Session(info, layoutOwner, image => snapshot = image.Clone(),
                () => { }, effects, frameBuffers: buffers))
                session.FillRectangle(bounds, color);
            return snapshot ?? throw new InvalidOperationException("No frame was published.");
        }

        var upperHalf = new Rect(0, 0, 2, 1);
        var lowerRight = new Rect(1, 1, 1, 1);
        using var expectedFirst = CreateFrame(null, upperHalf, Colors.Red);
        using var expectedNewest = CreateFrame(null, lowerRight, Colors.Blue);
        using var first = CreateFrame(pool, upperHalf, Colors.Red);
        using (CreateFrame(pool, new Rect(0, 0, 2, 2), Colors.Green)) { }
        using var newest = CreateFrame(pool, lowerRight, Colors.Blue);
        pool.Dispose();

        CollectionAssert.AreEqual(ReadPixels(expectedFirst), ReadPixels(first));
        CollectionAssert.AreEqual(ReadPixels(expectedNewest), ReadPixels(newest));
    }

    [TestMethod]
    public void RetainedBitmapRepairsOnlyPixelAlignedDamage()
    {
        using var pool = new AppleFrameBufferPool();
        var damage = new MacOSBitmapDamage();
        var info = new RenderSurfaceInfo(new Size(4, 4), 8, 8, 2, 1);
        var owner = new object();
        var effects = new DrawingRasterEffectCache();
        var priorBounds = new Rect(0, 0, 4, 2);
        Session CreateSession(RenderSurfaceInfo surface, Action<CGImage> publish)
        {
            var (previous, requested, _) = damage.Acquire(surface);
            return new Session(surface, owner, publish, () => { }, effects, frameBuffers: pool,
                previousPixels: previous, damage: requested);
        }

        try
        {
            Session first = null!;
            using (first = CreateSession(info, image => damage.Presented(info, image, first.FramePixels)))
                first.FillRectangle(priorBounds, Colors.Red);

            damage.SetDamage(new Rect(1.1, 0.6, 0.7, 0.8));
            byte[]? actual = null;
            using (var repair = CreateSession(info, image => actual = ReadPixels(image)))
            {
                Assert.AreEqual<Rect?>(new Rect(1, 0.5, 1, 1), repair.RepaintBounds);
                // The upper half of the damage is painted and the lower half becomes transparent.
                repair.FillRectangle(new Rect(0, 0.5, 4, 0.5), Colors.Blue);
            }

            byte[]? expected = null;
            using (var reference = new Session(info, owner, image => expected = ReadPixels(image), () => { }))
            {
                reference.FillRectangle(new Rect(0, 0, 1, 2), Colors.Red);
                reference.FillRectangle(new Rect(2, 0, 2, 2), Colors.Red);
                reference.FillRectangle(new Rect(1, 0, 1, 0.5), Colors.Red);
                reference.FillRectangle(new Rect(1, 0.5, 1, 0.5), Colors.Blue);
                reference.FillRectangle(new Rect(1, 1.5, 1, 0.5), Colors.Red);
            }
            Assert.IsNotNull(expected);
            Assert.IsNotNull(actual);
            CollectionAssert.AreEqual(expected, actual);

            damage.SetDamage(new Rect(1, 0.5, 1, 1));
            using (var aborted = CreateSession(info, _ => Assert.Fail("Aborted frame was published.")))
            {
                Assert.IsNotNull(aborted.RepaintBounds);
                aborted.Abort();
            }

            damage.SetDamage(new Rect(1, 0.5, 1, 1));
            var resized = new RenderSurfaceInfo(new Size(5, 4), 10, 8, 2, 2);
            using (var resizedSession = CreateSession(resized, _ => { }))
                Assert.IsNull(resizedSession.RepaintBounds);
        }
        finally { damage.Clear(); }
    }

    [TestMethod]
    public void RetainedBitmapRepairsSeparatedRegionsWithoutTouchingTheGap()
    {
        foreach (var scale in new[] { 1d, 1.25, 1.5, 2 })
        {
            using var pool = new AppleFrameBufferPool();
            var damage = new MacOSBitmapDamage();
            var pixels = (int)(32 * scale);
            var info = new RenderSurfaceInfo(new Size(32, 32), pixels, pixels, scale, 1);
            var owner = new object();
            var effects = new DrawingRasterEffectCache();
            var surface = new Rect(info.LogicalSize);
            var first = new Rect(2.2, 3.4, 5.4, 7.2);
            var second = new Rect(23.6, 20.3, 4.5, 6.3);

            void Paint(Session session, Color color, bool includeGap)
            {
                session.FillEllipse(first, color);
                session.FillEllipse(second, color);
                if (includeGap)
                    session.FillRectangle(new Rect(10, 2, 10, 28), Colors.Green);
            }

            try
            {
                Session prior = null!;
                using (prior = new Session(info, owner, image => damage.Presented(info, image, prior.FramePixels),
                    () => { }, effects, frameBuffers: pool))
                    Paint(prior, Colors.Red, true);

                damage.SetDamageRegions([first, second]);
                var exposed = damage.PrepareFrame(info);
                Assert.IsNotNull(exposed);
                Assert.AreEqual(2, exposed.Regions?.Count);
                // The scene repeats the exposed bounding rectangle before acquiring the session.
                damage.SetDamage(exposed.Bounds);
                var (previous, requested, regions) = damage.Acquire(info);
                Assert.AreEqual(exposed.Bounds, requested);
                Assert.IsNotNull(regions);
                byte[]? actual = null;
                using (var repaired = new Session(info, owner, image => actual = ReadPixels(image),
                    () => { }, effects, frameBuffers: pool, previousPixels: previous, damage: requested,
                    damageRegions: regions))
                {
                    Assert.AreEqual(exposed.Bounds, repaired.RepaintBounds);
                    Paint(repaired, Colors.Blue, false);
                }

                byte[]? expected = null;
                using (var reference = new Session(info, owner, image => expected = ReadPixels(image), () => { }))
                    Paint(reference, Colors.Blue, true);
                Assert.IsNotNull(actual);
                Assert.IsNotNull(expected);
                CollectionAssert.AreEqual(expected, actual, $"Backing scale {scale}");

                damage.SetDamageRegions([first, second]);
                Assert.IsNotNull(damage.PrepareFrame(info));
                damage.SetDamage(surface);
                var (_, widened, discardedRegions) = damage.Acquire(info);
                Assert.AreEqual(surface, widened);
                Assert.IsNull(discardedRegions);
            }
            finally { damage.Clear(); }
        }
    }

    [TestMethod]
    public void TiledPresentationMatchesWholeBitmapAfterDisjointUpdates()
    {
        foreach (var scale in new[] { 1d, 1.25, 1.5, 2 })
        {
            var info = new RenderSurfaceInfo(new Size(700, 540), (int)(700 * scale), (int)(540 * scale), scale, 1);
            using var pool = new AppleFrameBufferPool();
            using var retained = new CALayer();
            using var reference = new CALayer();
            var tiles = new MacOSBitmapTiles();
            var frame = new CGRect(0, 0, info.LogicalSize.Width, info.LogicalSize.Height);
            retained.Frame = reference.Frame = frame;
            retained.ContentsScale = reference.ContentsScale = (nfloat)scale;
            var effects = new DrawingRasterEffectCache();
            var owner = new object();
            var topLeft = new Rect(8, 29, 24, 31);
            var bottomRight = new Rect(650, 488, 31, 21);
            var gap = new Rect(289, 181, 93, 47);

            void Publish(bool changed)
            {
                Session drawing = null!;
                using (drawing = new Session(info, owner, image =>
                {
                    reference.Contents = image;
                    tiles.Publish(retained, info, drawing.FramePixels,
                        changed ? new Rect(info.LogicalSize) : null,
                        changed ? [topLeft, bottomRight] : null, yAxisDown: false);
                }, () => { }, effects, frameBuffers: pool))
                {
                    if (!changed) drawing.FillRectangle(topLeft, Colors.Red);
                    drawing.FillRectangle(bottomRight, changed ? Colors.Blue : Colors.Green);
                    drawing.FillRectangle(gap, Colors.Purple);
                }
            }

            CATransaction.Begin();
            try
            {
                CATransaction.DisableActions = true;
                Publish(false);
                CollectionAssert.AreEqual(RasterizeLayer(reference, info), RasterizeLayer(retained, info), $"Initial scale {scale}");
                Publish(true);
                CollectionAssert.AreEqual(RasterizeLayer(reference, info), RasterizeLayer(retained, info), $"Updated scale {scale}");
                Publish(false);
                tiles.Clear();
                retained.Contents = reference.Contents;
                Publish(true);
                CollectionAssert.AreEqual(RasterizeLayer(reference, info), RasterizeLayer(retained, info), $"Whole to tiled scale {scale}");
            }
            finally
            {
                tiles.Clear();
                CATransaction.Commit();
            }
        }
    }

    [TestMethod]
    public void TiledPresentationPublishesOnlyPixelsChangedSinceThePreviousFrame()
    {
        var info = new RenderSurfaceInfo(new Size(512, 256), 512, 256, 1, 1);
        var stride = info.PixelWidth * 4;
        var frame = new byte[stride * info.PixelHeight];
        using var pool = new AppleFrameBufferPool();
        using var previous = pool.Rent(frame.Length, out var previousPixels);
        using var current = pool.Rent(frame.Length, out var currentPixels);
        System.Runtime.InteropServices.Marshal.Copy(frame, 0, previousPixels, frame.Length);
        System.Runtime.InteropServices.Marshal.Copy(frame, 0, currentPixels, frame.Length);
        using var retained = new CALayer();
        using var reference = new CALayer();
        retained.Frame = reference.Frame = new CGRect(0, 0, 512, 256);
        var tiles = new MacOSBitmapTiles();
        var damage = new Rect(info.LogicalSize);

        CATransaction.Begin();
        try
        {
            CATransaction.DisableActions = true;
            Assert.AreEqual(2, tiles.Publish(retained, info, previousPixels, damage, null, yAxisDown: false));
            Assert.AreEqual(0, tiles.Publish(retained, info, currentPixels, damage, null, false, previousPixels));

            var offset = 17 * stride + 4 * 290;
            frame[offset] = frame[offset + 3] = 128;
            System.Runtime.InteropServices.Marshal.Copy(frame, 0, currentPixels, frame.Length);
            Assert.AreEqual(1, tiles.Publish(retained, info, currentPixels, damage, null, false, previousPixels));
            using var color = CGColorSpace.CreateSrgb();
            using var image = new CGImage(512, 256, 8, 32, stride, color, CGImageAlphaInfo.PremultipliedLast,
                current, null, false, CGColorRenderingIntent.Default);
            reference.Contents = image;
            CollectionAssert.AreEqual(RasterizeLayer(reference, info), RasterizeLayer(retained, info));
        }
        finally
        {
            tiles.Clear();
            CATransaction.Commit();
        }
    }

    [TestMethod]
    public void TiledPresentationRebuildsOnResizeAndBackingScaleChanges()
    {
        using var pool = new AppleFrameBufferPool();
        using var retained = new CALayer();
        using var reference = new CALayer();
        var tiles = new MacOSBitmapTiles();
        var effects = new DrawingRasterEffectCache();
        var owner = new object();
        CATransaction.Begin();
        try
        {
            CATransaction.DisableActions = true;
            foreach (var (width, height, scale, layerCount) in new[]
            {
                (700, 540, 2, 30),
                (512, 320, 2, 12),
                (700, 540, 1, 9),
                (1900, 1100, 2, 40),
                (700, 540, 2, 30),
            })
            {
                var info = new RenderSurfaceInfo(new Size(width, height), width * scale, height * scale, scale, 1);
                retained.Frame = reference.Frame = new CGRect(0, 0, width, height);
                retained.ContentsScale = reference.ContentsScale = scale;
                Session drawing = null!;
                using (drawing = new Session(info, owner, image =>
                {
                    reference.Contents = image;
                    tiles.Publish(retained, info, drawing.FramePixels, null, null, yAxisDown: false);
                }, () => { }, effects, frameBuffers: pool))
                {
                    drawing.FillRectangle(new Rect(5, 11, 71, 47), Colors.Red);
                    drawing.FillRectangle(new Rect(width - 53, height - 31, 34, 22), Colors.Green);
                }

                Assert.AreEqual(layerCount, retained.Sublayers?.Length ?? 0, $"{width}×{height} at {scale}×");
                CollectionAssert.AreEqual(RasterizeLayer(reference, info), RasterizeLayer(retained, info),
                    $"{width}×{height} at {scale}×");
            }
        }
        finally
        {
            tiles.Clear();
            CATransaction.Commit();
        }
        Assert.AreEqual(0, retained.Sublayers?.Length ?? 0);
    }

    private static GradientStop[] PanelStops => new[]
    {
        new GradientStop(0, Color.FromRgb(0x00, 0x5c, 0x8b)),
        new GradientStop(1, Color.FromRgb(0xe0, 0x3c, 0x5a))
    };

    private static LinearGradientBrush DiagonalPanelBrush => new(new Point(0.28, 0.72), new Point(0.72, 0.28), PanelStops);

    public void NativePanelLinearGradientMatchesSoftware() => CheckNativePanelGradient(
        DiagonalPanelBrush, [(136, 10), (136, 38), (60, 10), (212, 38)]);

    public void NativePanelReprojectsLinearGradientOnResize() => CheckNativePanelGradient(
        DiagonalPanelBrush, [(272, 10), (272, 38), (180, 24), (364, 24), (120, 10), (424, 38)], resize: true);

    public void NativeHorizontalGradientMatchesSoftware() => CheckNativePanelGradient(
        new LinearGradientBrush(new Point(0, 0.5), new Point(1, 0.5), PanelStops), [(68, 24), (136, 24), (204, 24)]);

    public void NativeVerticalGradientMatchesSoftware() => CheckNativePanelGradient(
        new LinearGradientBrush(new Point(0.5, 0), new Point(0.5, 1), PanelStops), [(136, 12), (136, 24), (136, 36)]);

    public void NativeRadialGradientMatchesSoftware() => CheckNativePanelGradient(
        new RadialGradientBrush(new Point(0.5, 0.5), 0.5, 0.5, PanelStops), [(170, 24), (204, 24), (238, 24)]);

    private static void CheckNativePanelGradient(Brush brush, (int X, int Y)[] samples, bool resize = false)
    {
        if (!MxuiApplication.IsInitialized)
            _ = ApplicationBuilder.UseMxuiApp(() => new NativePanelTestApp()).UseMacOS().Build();
        var handler = new PanelHandler();
        try
        {
            handler.SetVirtualView(new Panel { Background = brush, Width = 272, Height = 48 });
            Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, 272, 48)));
            var view = handler.PlatformView.View!;
            var layer = view.Layer!.Sublayers!.OfType<CAGradientLayer>().Single();
            var width = resize ? 544 : 272;
            if (resize)
            {
                Assert.IsTrue(handler.Invoke(LayoutCommands.SetFrame, new Rect(0, 0, width, 48)));
                Assert.AreSame(layer, view.Layer!.Sublayers!.OfType<CAGradientLayer>().Single());
            }

            Assert.AreEqual(width, (int)layer.Bounds.Width);
            Assert.AreEqual(48, (int)layer.Bounds.Height);
            var info = new RenderSurfaceInfo(new Size(width, 48), width, 48, 1, 1);
            var native = RasterizeLayer(layer, info, flipY: true);
            byte[]? software = null;
            using (var session = new Session(info, new object(), image => software = ReadPixels(image), () => { }))
                session.FillRectangle(new Rect(0, 0, width, 48), brush);

            Assert.IsNotNull(software);
            foreach (var (x, y) in samples)
            {
                var i = (y * width + x) * 4;
                Console.WriteLine($"A65 {width}x48 ({x},{y}) Native #{native[i]:X2}{native[i + 1]:X2}{native[i + 2]:X2}, Software #{software[i]:X2}{software[i + 1]:X2}{software[i + 2]:X2}");
                for (var channel = 0; channel < 4; channel++)
                    Assert.AreEqual((double)software[i + channel], native[i + channel], 2,
                        $"{width}×48 ({x},{y}), channel {channel}");
            }
        }
        finally { ((IViewHandler)handler).DisconnectHandler(); }
    }

    private sealed class NativePanelTestApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private static byte[] RasterizeLayer(CALayer layer, RenderSurfaceInfo info, bool flipY = false)
    {
        using var colorSpace = CGColorSpace.CreateSrgb();
        using var context = new CGBitmapContext(IntPtr.Zero, info.PixelWidth, info.PixelHeight, 8,
            info.PixelWidth * 4, colorSpace, CGImageAlphaInfo.PremultipliedLast);
        context.ScaleCTM((nfloat)info.ScaleX, (nfloat)info.ScaleY);
        if (flipY)
        {
            context.TranslateCTM(0, (nfloat)info.LogicalSize.Height);
            context.ScaleCTM(1, -1);
        }
        layer.RenderInContext(context);
        using var image = context.ToImage()!;
        return ReadPixels(image);
    }

#endif
    private static byte[] ReadPixels(CGImage image)
    {
        using var provider = image.DataProvider;
        using var data = provider?.CopyData() ?? throw new InvalidOperationException("Image has no pixel data.");
        return data.ToArray();
    }

    [TestMethod]
    public void VerticalMirrorTilesPreserveTheirDeclaredOrder()
    {
        byte[]? pixels = null;
        using (var session = new Session(new(new Size(1, 4), 1, 4, 1, 1), new object(), image =>
        {
            using var provider = image.DataProvider;
            using var data = provider!.CopyData() ?? throw new InvalidOperationException("Image has no pixel data.");
            pixels = data.ToArray();
        }, () => { }))
        {
            var image = DrawingImage.FromRgba32(1, 2, [255, 0, 0, 255, 0, 0, 255, 255]);
            session.FillRectangle(new(0, 0, 1, 4), new DrawingImageBrush(image, ImageStretch.None,
                DrawingImageTileMode.None, DrawingImageTileMode.Mirror, ImageSampling.Nearest));
        }
        // The base tile is centered at y=1; its mirrored neighbors contribute rows 0 and 3.
        CollectionAssert.AreEqual(new byte[]
        { 255, 0, 0, 255, 255, 0, 0, 255, 0, 0, 255, 255, 0, 0, 255, 255 }, pixels);
    }

    [TestMethod]
    public void ImageAndBrushKeepTopAndBottomRowsWhenCroppedAndScaled()
    {
        byte[]? pixels = null;
        using (var session = new Session(new(new Size(8, 4), 16, 8, 2, 1), new object(), image =>
        {
            using var provider = image.DataProvider;
            using var data = provider!.CopyData() ?? throw new InvalidOperationException("Image has no pixel data.");
            pixels = data.ToArray();
        }, () => { }))
        {
            // Distinct top/bottom rows; purple sentinel must be excluded by the crop.
            var image = DrawingImage.FromRgba32(2, 2,
                [255, 0, 255, 255, 255, 0, 0, 255, 255, 0, 255, 255, 0, 0, 255, 255]);
            session.DrawImage(image, new(1, 0, 1, 2), new(0, 0, 4, 4), ImageSampling.Nearest);
            session.FillRectangle(new(4, 0, 4, 4), new DrawingImageBrush(image, new(1, 0, 1, 2),
                ImageStretch.Fill, DrawingImageTileMode.None, DrawingImageTileMode.None, ImageSampling.Nearest));
        }
        Assert.IsNotNull(pixels);
        foreach (var x in new[] { 2, 10 })
        {
            CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, pixels.Skip((1 * 16 + x) * 4).Take(4).ToArray());
            CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 255 }, pixels.Skip((6 * 16 + x) * 4).Take(4).ToArray());
        }
    }
}
