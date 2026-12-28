using MicroSugar.Mxui.Imaging;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.TestSupport;
using Sdcb.SimdCodecs.Abstractions;
using Sdcb.SimdCodecs.Jpeg;
using Codecs = Sdcb.SimdCodecs.ImageCodecs;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>The shared part of image decoding, with a test codec in place of the platform's.</summary>
[TestClass]
public sealed class PlatformImageCodecTests : PlatformImageCodecContract
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class Life : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }

    private class TestCodec : PlatformImageCodec
    {
        internal int Decoded;
        internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request)
        {
            if (!Codecs.TryReadInfo(encoded, out var info)) return null;
            request.Accept(info.Width, info.Height); Interlocked.Increment(ref Decoded);
            var pixels = new byte[info.Width * info.Height * 4];
            return Codecs.TryDecodeInto(encoded, pixels, 0, PixelFormat.Rgba32) ? new(pixels, info.Width, info.Height) : throw new InvalidDataException();
        }
        internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality) => JpegEncoder.Encode(rgba, width, height, 4, new() { Quality = quality });
    }

    private sealed class BrowserLikeCodec : TestCodec { internal override bool IsAsynchronousOnly => true; }

    private static IMxuiApplication Build(TestCodec? codec, Action<ApplicationBuilder>? configure = null)
    {
        var builder = ApplicationBuilder.UseMxuiApp<App>().Use(static () => new Life());
        if (codec is not null) builder.UseCapability<PlatformImageCodec>(() => codec);
        configure?.Invoke(builder); return builder.Build();
    }

    private IMxuiApplication? _previous;
    private IMxuiApplication? _application;
    protected override IMxuiApplication Application => _application!;

    [TestInitialize]
    public void Setup() { _previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null; _application = Build(new TestCodec()); }

    [TestCleanup]
    public void Cleanup() { if (_previous is not null) MxuiApplication.SharedApplication = _previous; }

    private static readonly byte[] Dot = DrawingImage.FromRgba32(1, 1, [1, 2, 3, 255]).Encode();

    private sealed class OwnDecoder : IDrawingImageDecoder
    { public DrawingImage Decode(byte[] encoded, int maxPixelWidth = 0, int maxPixelHeight = 0) => DrawingImage.FromRgba32(2, 2, new byte[16]); }

    [TestMethod]
    public void RegisteredCodecsAndLoadersComeBeforeThePlatform()
    {
        var codec = new TestCodec(); var own = new OwnDecoder();
        var application = Build(codec, builder => builder.UseImageCodec(options => options.Decoder = own));
        Assert.AreSame(own, DrawingImageCodecs.GetDecoder(application)); Assert.IsTrue(DrawingImageCodecs.TryGetEncoder(application, out _), "The platform still encodes.");
        Assert.AreEqual(2, DrawingImageLoaderRegistration.Get(application)!.Load(ImageSource.FromBytes(Dot)).PixelWidth); Assert.AreEqual(0, codec.Decoded);
        using var pipeline = new ImagePipeline(new() { Decoder = new NoDecoder() });
        application = Build(codec, builder => builder.UseImageLoading()); Assert.IsInstanceOfType<ImagePipeline>(DrawingImageLoaderRegistration.Get(application));
        application = Build(codec); Assert.AreSame(DrawingImageLoaderRegistration.Get(application), DrawingImageLoaderRegistration.Get(application), "Image caches are keyed by the loader.");
        Assert.AreEqual(1, DrawingImageLoaderRegistration.Get(application)!.Load(ImageSource.FromBytes(Dot)).PixelWidth); Assert.AreEqual(1, codec.Decoded);
        application = Build(null); Assert.IsNull(DrawingImageLoaderRegistration.Get(application)); Assert.IsFalse(DrawingImageCodecs.TryGetDecoder(application, out _));
    }

    private sealed class NoDecoder : IImageSequenceDecoder
    { public ImageSequence Decode(byte[] encoded, ImageRequest request, ImageDecodeLimits limits, CancellationToken cancellationToken) => throw new InvalidOperationException(); }

    [TestMethod]
    public async Task AnAsynchronousPlatformLoadsWithoutBlockingAndExplainsSynchronousUse()
    {
        var application = Build(new BrowserLikeCodec(), static builder => builder.UseImageLoading(options => options.Options.MaximumCacheBytes = 0));
        var sequence = await ImageLoading.For(application).LoadAsync(new ImageRequest(ImageSource.FromBytes(Dot))); Assert.AreEqual(1, sequence.Frames.Count);
        application = Build(new BrowserLikeCodec()); var loader = DrawingImageLoaderRegistration.Get(application);
        Assert.IsInstanceOfType<IAsyncOnlyDrawingImageSourceLoader>(loader); Assert.AreEqual(1, (await ((IAsyncDrawingImageSourceLoader)loader).LoadAsync(ImageSource.FromBytes(Dot), default)).PixelWidth);
        Assert.ThrowsExactly<NotSupportedException>(() => loader.Load(ImageSource.FromBytes(Dot))); Assert.IsFalse(DrawingImage.TryDecode(Dot, out _));
        StringAssert.Contains(Assert.ThrowsExactly<NotSupportedException>(() => DrawingImage.Decode(Dot)).Message, "Mxui.Imaging.SimdCodecs");
    }

    [TestMethod]
    public void AFormatTheSystemLacksIsNamed()
    {
        byte[] avif = [0, 0, 0, 24, .. "ftypavif"u8, .. new byte[32]];
        var error = Assert.ThrowsExactly<NotSupportedException>(() => DrawingImageCodecs.GetDecoder(Application).Decode(avif));
        StringAssert.Contains(error.Message, "AVIF"); StringAssert.Contains(error.Message, "UseSimdCodecsImaging");
    }

    [TestMethod]
    public void FramesAreClearedAndRestoredAsTheFileAsks()
    {
        byte[] red = [255, 0, 0, 255], green = [0, 255, 0, 255], clear = [0, 0, 0, 0], blue = [0, 0, 255, 255];
        var canvas = new AnimatedImageCanvas(3, 1);
        CollectionAssert.AreEqual((byte[])[.. red, .. red, .. clear], Draw(0, 2, AnimatedFrameDisposal.None, red));
        CollectionAssert.AreEqual((byte[])[.. red, .. green, .. green], Draw(1, 2, AnimatedFrameDisposal.Previous, green));
        CollectionAssert.AreEqual((byte[])[.. blue, .. red, .. clear], Draw(0, 1, AnimatedFrameDisposal.Background, blue), "The second frame is taken back.");
        CollectionAssert.AreEqual((byte[])[.. clear, .. red, .. green], Draw(2, 4, AnimatedFrameDisposal.None, green), "The third frame leaves a hole; the fourth is cut at the edge.");

        byte[] Draw(int x, int width, AnimatedFrameDisposal disposal, byte[] colour)
        {
            var pixels = Enumerable.Repeat(colour, width).SelectMany(static value => value).ToArray();
            return (byte[])canvas.Draw(new(x, 0, width, 1, TimeSpan.FromMilliseconds(50), true, disposal, static () => []), new(pixels, width, 1)).Clone();
        }
    }

    [TestMethod]
    [DataRow(null, 1)]
    [DataRow(0, 0)]
    [DataRow(2, 3)]
    public void GifRepeatsLikeInABrowser(int? stored, int plays)
    {
        byte[] loop = stored is { } count ? [0x21, 0xff, 11, .. "NETSCAPE2.0"u8, 3, 1, (byte)count, 0, 0] : [];
        byte[] gif = [.. "GIF89a"u8, 1, 0, 1, 0, 0x80, 0, 0, 255, 0, 0, 0, 0, 255, .. loop, .. Frame(0), .. Frame(3), 0x3b];
        var file = AnimatedImageFile.Read(gif, EncodedImageHeader.Read(gif))!;
        Assert.AreEqual(plays, file.PlayCount); Assert.AreEqual(2, file.Frames.Count);
        Assert.AreEqual(100d, file.Frames[0].Duration.TotalMilliseconds, "No delay means a tenth of a second."); Assert.AreEqual(30d, file.Frames[1].Duration.TotalMilliseconds);
        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 255 }, DrawingImageCodecs.GetDecoder(Application).Decode(file.Frames[0].Encode()).CopyRgba32Pixels());
        Assert.AreEqual(1, AnimatedImageFile.Read(gif[..^4], EncodedImageHeader.Read(gif))!.Frames.Count, "A truncated file keeps its complete frames.");

        static byte[] Frame(byte delay) => [0x21, 0xf9, 4, 0, delay, 0, 0, 0, 0x2c, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0];
    }
}
