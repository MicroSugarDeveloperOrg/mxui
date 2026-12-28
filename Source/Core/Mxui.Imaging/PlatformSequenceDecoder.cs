using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Imaging;

/// <summary>The decoder of a pipeline that was not given one: the system's codec, with the same animations on every platform.</summary>
internal sealed class PlatformSequenceDecoder(Func<IMxuiApplication?> application) : IAsyncImageSequenceDecoder
{
    private PlatformImageDecoder System => PlatformImaging.For(application())?.Decoder ?? throw new NotSupportedException(
        "No image decoder is available. Build the application with a platform, or set ImagePipelineOptions.Decoder, for example with UseSimdCodecsImaging() from the Mxui.Imaging.SimdCodecs package.");

    public ImageSequence Decode(byte[] encoded, ImageRequest request, ImageDecodeLimits limits, CancellationToken cancellationToken)
    {
        var decoder = System;
        if (decoder.Codec.IsAsynchronousOnly) throw new NotSupportedException(PlatformImaging.AsynchronousOnly);
        if (Open(encoded, request, limits, cancellationToken) is not { } animation)
            return Still(decoder.Decode(encoded, request.MaximumWidth, request.MaximumHeight, limits.CheckStill, cancellationToken));
        foreach (var frame in animation.File.Frames) animation.Add(frame, decoder.DecodeFrame(frame, animation.Format));
        return animation.Finish();
    }

    public async Task<ImageSequence> DecodeAsync(byte[] encoded, ImageRequest request, ImageDecodeLimits limits, CancellationToken cancellationToken)
    {
        var decoder = System;
        // The file is taken apart and composed off the caller's thread wherever there is another one.
        if (!decoder.Codec.IsAsynchronousOnly) return await Task.Run(() => Decode(encoded, request, limits, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (Open(encoded, request, limits, cancellationToken) is not { } animation)
            return Still(await decoder.DecodeAsync(encoded, request.MaximumWidth, request.MaximumHeight, limits.CheckStill, cancellationToken).ConfigureAwait(false));
        foreach (var frame in animation.File.Frames) animation.Add(frame, await decoder.DecodeFrameAsync(frame, animation.Format, cancellationToken).ConfigureAwait(false));
        return animation.Finish();
    }

    private static ImageSequence Still(DrawingImage image) => new([new ImageFrame(image, TimeSpan.FromMilliseconds(100))], 1);

    private static Animation? Open(byte[] encoded, ImageRequest request, ImageDecodeLimits limits, CancellationToken token)
    {
        if (encoded is null) throw new ArgumentNullException(nameof(encoded));
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (limits is null) throw new ArgumentNullException(nameof(limits));
        token.ThrowIfCancellationRequested();
        var header = EncodedImageHeader.Read(encoded);
        if (!request.Animate || header.Format != EncodedImageFormat.Gif && !header.IsAnimated) return null;
        if (AnimatedImageFile.Read(encoded, header) is not { } file) throw new InvalidDataException("The animated image is damaged.");
        limits.Validate(file.Width, file.Height, file.Frames.Count);
        foreach (var frame in file.Frames) limits.CheckStill(frame.Width, frame.Height);
        return new(file, header.Format, request, token);
    }

    private sealed class Animation(AnimatedImageFile file, EncodedImageFormat format, ImageRequest request, CancellationToken token)
    {
        private readonly AnimatedImageCanvas _canvas = new(file.Width, file.Height);
        private readonly List<ImageFrame> _frames = new(file.Frames.Count);
        private readonly (int Width, int Height) _size = DrawingImage.BoundSize(file.Width, file.Height, request.MaximumWidth, request.MaximumHeight);
        internal AnimatedImageFile File { get; } = file;
        internal EncodedImageFormat Format { get; } = format;
        internal void Add(AnimatedImageFrame frame, PlatformImagePixels pixels)
            => _frames.Add(new(ImagePixelProjection.Project(_canvas.Draw(frame, pixels), File.Width, File.Height, 1, _size, token), frame.Duration));
        internal ImageSequence Finish() => new(_frames, File.PlayCount);
    }
}
