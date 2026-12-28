using MicroSugar.Mxui.Imaging;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Sdcb.SimdCodecs.Abstractions;
using Sdcb.SimdCodecs.Bmp;
using Sdcb.SimdCodecs.Gif;
using Sdcb.SimdCodecs.Ico;
using Sdcb.SimdCodecs.Jpeg;
using Sdcb.SimdCodecs.Webp;
using Codecs = Sdcb.SimdCodecs.ImageCodecs;

namespace MicroSugar.Mxui.TestSupport;

/// <summary>
/// Images an application shows without registering a codec. Every platform runs the same cases through the public API;
/// a platform only supplies its application.
/// </summary>
public abstract class PlatformImageCodecContract
{
    /// <summary>The current application, built with the platform only: no codec and no image loading of its own.</summary>
    protected abstract IMxuiApplication Application { get; }

    /// <summary>The platform reports the exact colours of lossless files.</summary>
    protected virtual int LosslessTolerance => 0;
    protected virtual int JpegTolerance => 4;

    private async Task<ImageSequence> Read(byte[] encoded, bool animate = true, int width = 0, int height = 0, CancellationToken token = default)
    {
        Assert.IsNotNull(Application); using var pipeline = new ImagePipeline();
        return await pipeline.LoadAsync(new ImageRequest(ImageSource.FromBytes(encoded), width, height, animate), token);
    }

    /// <summary>The still picture as an image control gets it.</summary>
    private Task<DrawingImage> Load(byte[] encoded, int width = 0, int height = 0)
        => ((ISizedDrawingImageSourceLoader)Scene()).LoadAsync(ImageSource.FromBytes(encoded), width, height, default);
    private IDrawingImageSourceLoader Scene() => DrawingImageLoaderRegistration.Get(Application) ?? throw new AssertFailedException("The platform supplies no image loader.");

    private static void Same(byte[] expected, byte[] actual, int tolerance, string what)
    {
        Assert.AreEqual(expected.Length, actual.Length, what);
        for (var i = 0; i < expected.Length; i++)
        {
            // Colour under full transparency is not visible and some systems drop it.
            if (tolerance > 0 && i % 4 != 3 && expected[i | 3] == 0 && actual[i | 3] == 0) continue;
            if (Math.Abs(expected[i] - actual[i]) > tolerance) Assert.Fail($"{what}: byte {i} is {actual[i]}, expected {expected[i]} ±{tolerance}.");
        }
    }

    private static byte[] Gradient(int width, int height, bool alpha = false)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        { var at = (y * width + x) * 4; pixels[at] = (byte)(x * 255 / Math.Max(1, width - 1)); pixels[at + 1] = (byte)(y * 255 / Math.Max(1, height - 1)); pixels[at + 2] = 90; pixels[at + 3] = alpha ? (byte)(255 - x * 3) : (byte)255; }
        return pixels;
    }

    private static byte[] Reference(byte[] encoded)
    {
        Assert.IsTrue(Codecs.TryReadInfo(encoded, out var info)); var pixels = new byte[info.Width * info.Height * 4];
        Assert.IsTrue(Codecs.TryDecodeInto(encoded, pixels, 0, PixelFormat.Rgba32)); return pixels;
    }

    [TestMethod]
    public async Task PngAndBmpKeepTheirPixels()
    {
        var pixels = Gradient(40, 30, alpha: true);
        Same(pixels, (await Load(DrawingImage.FromRgba32(40, 30, pixels).Encode())).CopyRgba32Pixels(), LosslessTolerance, "PNG");
        var opaque = Gradient(17, 9);
        Same(opaque, (await Load(BmpEncoder.Encode(opaque, 17, 9, PixelFormat.Rgba32))).CopyRgba32Pixels(), LosslessTolerance, "BMP");
    }

    [TestMethod]
    public async Task JpegAppliesEveryOrientation()
    {
        const int width = 48, height = 32; var plain = Reference(Encode(1));
        for (byte orientation = 1; orientation <= 8; orientation++)
        {
            var image = await Load(Encode(orientation)); var swap = orientation >= 5;
            Assert.AreEqual(swap ? height : width, image.PixelWidth, $"orientation {orientation}"); Assert.AreEqual(swap ? width : height, image.PixelHeight, $"orientation {orientation}");
            var expected = new byte[plain.Length];
            for (var y = 0; y < image.PixelHeight; y++) for (var x = 0; x < image.PixelWidth; x++)
            {
                var (column, row) = orientation switch
                {
                    2 => (width - 1 - x, y), 3 => (width - 1 - x, height - 1 - y), 4 => (x, height - 1 - y), 5 => (y, x),
                    6 => (y, height - 1 - x), 7 => (width - 1 - y, height - 1 - x), 8 => (width - 1 - y, x), _ => (x, y)
                };
                Array.Copy(plain, (row * width + column) * 4, expected, (y * image.PixelWidth + x) * 4, 4);
            }
            Same(expected, image.CopyRgba32Pixels(), JpegTolerance, $"orientation {orientation}");
            var small = await Load(Encode(orientation), 12, 12);
            Assert.AreEqual(DrawingImage.BoundSize(image.PixelWidth, image.PixelHeight, 12, 12), (small.PixelWidth, small.PixelHeight), $"bounded orientation {orientation}");
        }

        static byte[] Encode(byte orientation)
        {
            byte[] exif = [73, 73, 42, 0, 8, 0, 0, 0, 1, 0, 18, 1, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0, 0, 0, 0, 0];
            return JpegEncoder.Encode(Gradient(width, height), width, height, 4, new() { Quality = 95, Subsampling = JpegSubsampling.Chroma444, Exif = exif });
        }
    }

    [TestMethod]
    public async Task LargeJpegIsReducedWithoutAliasing()
    {
        // One-pixel stripes: a reduced picture must be an even grey, not a pattern.
        var pixels = new byte[512 * 256 * 4];
        for (var i = 0; i < pixels.Length; i += 4) { pixels[i] = pixels[i + 1] = pixels[i + 2] = (i / 4 % 512 & 1) == 0 ? (byte)255 : (byte)0; pixels[i + 3] = 255; }
        var image = await Load(JpegEncoder.Encode(pixels, 512, 256, 4, new() { Quality = 95 }), 64, 64);
        Assert.AreEqual((64, 32), (image.PixelWidth, image.PixelHeight));
        var small = image.CopyRgba32Pixels(); Assert.IsLessThan(24, Math.Abs(small[(16 * 64 + 20) * 4] - small[(16 * 64 + 21) * 4]));
    }

    [TestMethod]
    public async Task GifAnimationHasTheSameFramesEverywhere()
    {
        const int size = 24; var frames = new GifAnimationFrame[4];
        for (var index = 0; index < frames.Length; index++)
        {
            var pixels = new byte[size * size * 4];
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                var at = (y * size + x) * 4; if (x < 4 && y < 4) continue; // transparent corner
                var inside = x >= index * 4 && x < index * 4 + 8 && y >= 8 && y < 16;
                pixels[at] = inside ? (byte)255 : (byte)0; pixels[at + 2] = inside ? (byte)0 : (byte)255; pixels[at + 3] = 255;
            }
            frames[index] = new(pixels, TimeSpan.FromMilliseconds(40 + index * 10));
        }
        var encoded = GifEncoder.EncodeAnimation(frames, size, size, 4); var sequence = await Read(encoded);
        Assert.AreEqual(frames.Length, sequence.Frames.Count);
        for (var index = 0; index < frames.Length; index++)
        {
            Assert.AreEqual(frames[index].Duration, sequence.Frames[index].Duration);
            Same(frames[index].Pixels.ToArray(), sequence.Frames[index].Pixels.CopyRgba32Pixels(), Math.Max(1, LosslessTolerance), $"GIF frame {index}");
        }
        var still = await Read(encoded, animate: false); Assert.AreEqual(1, still.Frames.Count);
        CollectionAssert.AreEqual(sequence.Frames[0].Pixels.CopyRgba32Pixels(), still.Frames[0].Pixels.CopyRgba32Pixels());
        CollectionAssert.AreEqual(sequence.Frames[0].Pixels.CopyRgba32Pixels(), (await Load(encoded)).CopyRgba32Pixels());
        var small = await Read(encoded, width: 12); Assert.AreEqual(4, small.Frames.Count); Assert.AreEqual(12, small.Frames[3].Pixels.PixelHeight);
    }

    [TestMethod]
    public async Task WebPShowsStillsAndAnimations()
    {
        var pixels = Gradient(20, 10, alpha: true);
        var encoder = new WebpAnimationEncoder(20, 10, new() { Mode = WebpAnimationMode.Lossless, LoopCount = 3 });
        encoder.AddFrame(new WebpAnimationFrame { Pixels = pixels, Width = 20, Height = 10, Duration = TimeSpan.FromMilliseconds(50), Blend = false });
        var over = new byte[6 * 4 * 4]; for (var i = 0; i < over.Length; i += 4) { over[i] = 200; over[i + 1] = 101; over[i + 2] = 20; over[i + 3] = 123; }
        encoder.AddFrame(new WebpAnimationFrame { Pixels = over, Width = 6, Height = 4, X = 2, Y = 2, Duration = TimeSpan.FromMilliseconds(90), Blend = true });
        var encoded = encoder.Encode(); ImageSequence sequence;
        try { sequence = await Read(encoded); }
        catch (NotSupportedException error) { StringAssert.Contains(error.Message, "WebP"); Assert.Inconclusive("This system has no WebP codec."); return; }
        Assert.AreEqual(2, sequence.Frames.Count); Assert.AreEqual(3, sequence.PlayCount);
        Assert.AreEqual(TimeSpan.FromMilliseconds(50), sequence.Frames[0].Duration); Assert.AreEqual(TimeSpan.FromMilliseconds(90), sequence.Frames[1].Duration);
        Same(pixels, sequence.Frames[0].Pixels.CopyRgba32Pixels(), Math.Max(1, LosslessTolerance), "WebP frame 0");
        Compare(encoded, sequence, Math.Max(2, LosslessTolerance));
        var lossy = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "assets", "image-codec-animation.webp")); Compare(lossy, await Read(lossy), 6);

        static void Compare(byte[] encoded, ImageSequence actual, int tolerance)
        {
            Assert.IsTrue(Codecs.TryOpenFrames(encoded, out var reader));
            using (reader)
            {
                Assert.AreEqual(reader.FrameCount, actual.Frames.Count);
                for (var index = 0; index < reader.FrameCount; index++)
                {
                    Assert.IsTrue(reader.TryGetFrameInfo(index, out var frame)); var expected = new byte[frame.Info.Width * frame.Info.Height * 4];
                    Assert.IsTrue(reader.TryDecodeFrameInto(index, expected, 0, PixelFormat.Rgba32)); Same(expected, actual.Frames[index].Pixels.CopyRgba32Pixels(), tolerance, $"WebP frame {index}");
                }
            }
        }
    }

    [TestMethod]
    public async Task IconsUseTheirLargestAndDeepestPicture()
    {
        byte[] red = [255, 0, 0, 255]; var green = Gradient(16, 16); var blue = Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 32 * 32).SelectMany(static value => value).ToArray();
        IcoFrame[] bitmaps = [new(red, 1, 1, Encoding: IcoImageEncoding.Bmp32), new(blue, 32, 32, Encoding: IcoImageEncoding.Bmp32), new(green, 16, 16, Encoding: IcoImageEncoding.Bmp32)];
        IcoFrame[] mixed = [.. bitmaps, new(blue, 32, 32, Encoding: IcoImageEncoding.Png)];
        foreach (var encoded in new[] { IcoEncoder.Encode(bitmaps), IcoEncoder.Encode(mixed), IcoEncoder.EncodeCursor(bitmaps) })
        { var image = await Load(encoded); Assert.AreEqual((32, 32), (image.PixelWidth, image.PixelHeight)); Same(blue, image.CopyRgba32Pixels(), LosslessTolerance, "icon"); }
    }

    [TestMethod]
    public async Task DamagedFilesFailWithoutTakingTheApplicationDown()
    {
        var random = new Random(42); var pixels = Gradient(32, 16);
        var gif = GifEncoder.EncodeAnimation([new(pixels, TimeSpan.FromMilliseconds(50)), new(Gradient(32, 16, true), TimeSpan.FromMilliseconds(50))], 32, 16, 4);
        foreach (var encoded in new[] { DrawingImage.FromRgba32(32, 16, pixels).Encode(), JpegEncoder.Encode(pixels, 32, 16, 4), gif, IcoEncoder.Encode([new(pixels, 32, 16, Encoding: IcoImageEncoding.Bmp32)]) })
        {
            for (var length = 0; length < encoded.Length; length += Math.Max(1, encoded.Length / 23)) await Attempt(encoded[..length]);
            for (var round = 0; round < 60; round++) { var damaged = (byte[])encoded.Clone(); for (var i = 0; i < 4; i++) damaged[random.Next(damaged.Length)] = (byte)random.Next(256); await Attempt(damaged); }
        }
        var noise = new byte[4096]; random.NextBytes(noise); noise[0] = 1;
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Load(noise)); await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Read(noise));

        async Task Attempt(byte[] data)
        {
            try { await Load(data); } catch (Exception error) when (error is ArgumentException or NotSupportedException) { }
            try { await Read(data); } catch (Exception error) when (error is InvalidDataException or NotSupportedException) { }
        }
    }

    [TestMethod]
    public async Task OversizedImagesAreRejectedAndCancellationIsHonoured()
    {
        var header = DrawingImage.FromRgba32(1, 1, new byte[4]).Encode(); header[16] = 0; header[17] = 1; header[18] = header[19] = 0; header[21] = 1; // claims 65536 x 65537
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Load(header)); await Assert.ThrowsExactlyAsync<InvalidDataException>(() => Read(header));
        await Assert.ThrowsAsync<OperationCanceledException>(() => Read(DrawingImage.FromRgba32(2, 1, new byte[8]).Encode(), token: new(true)));
    }

    [TestMethod]
    public async Task FilesLoadWithoutARegisteredLoader()
    {
        if (OperatingSystem.IsBrowser()) return;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".png"); var pixels = Gradient(8, 4);
        File.WriteAllBytes(path, DrawingImage.FromRgba32(8, 4, pixels).Encode());
        try
        {
            var loader = (IAsyncDrawingImageSourceLoader)Scene();
            Same(pixels, (await loader.LoadAsync(ImageSource.FromFile(path), default)).CopyRgba32Pixels(), LosslessTolerance, "file");
            using var pipeline = new ImagePipeline();
            Same(pixels, (await pipeline.LoadAsync(new ImageRequest(ImageSource.FromFile(path)))).Frames[0].Pixels.CopyRgba32Pixels(), LosslessTolerance, "file");
            await Assert.ThrowsAsync<IOException>(() => loader.LoadAsync(ImageSource.FromFile(path + ".missing"), default));
            await Assert.ThrowsExactlyAsync<ArgumentException>(() => loader.LoadAsync(ImageSource.FromAsset("../secret.png"), default));
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void SynchronousCodecEncodesJpegOrSaysWhatToDo()
    {
        if (!DrawingImageCodecs.TryGetEncoder(Application, out var encoder))
        {
            Assert.IsFalse(DrawingImageCodecs.TryGetDecoder(Application, out _));
            StringAssert.Contains(Assert.ThrowsExactly<NotSupportedException>(() => DrawingImageCodecs.GetDecoder(Application)).Message, "asynchronously"); return;
        }
        var pixels = Gradient(64, 48); var image = DrawingImage.FromRgba32(64, 48, pixels);
        var fine = image.Encode(new(DrawingImageEncoding.Jpeg, 95), encoder); var coarse = image.Encode(new(DrawingImageEncoding.Jpeg, 10), encoder);
        Same(pixels, Reference(fine), 12, "JPEG export"); Assert.IsLessThan(fine.Length, coarse.Length);
        var clear = DrawingImage.FromRgba32(16, 16, new byte[16 * 16 * 4]).Encode(new(DrawingImageEncoding.Jpeg, 100, Colors.White), encoder);
        Assert.IsTrue(Reference(clear).All(static value => value >= 250), "Transparent pixels take the background.");
        Same(pixels, DrawingImageCodecs.GetDecoder(Application).Decode(image.Encode()).CopyRgba32Pixels(), LosslessTolerance, "synchronous");
    }
}
