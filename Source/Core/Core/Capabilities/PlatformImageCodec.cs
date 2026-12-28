namespace MicroSugar.Mxui;

/// <summary>
/// The platform's own image codec. A bridge only turns one still image into RGBA pixels; sizes, limits, orientation,
/// scaling and animations are handled once, for every platform, by Mxui.Render.
/// </summary>
internal abstract class PlatformImageCodec : ICapability
{
    public virtual bool IsSupported => true;

    /// <summary>The platform can only decode asynchronously, as browsers do.</summary>
    internal virtual bool IsAsynchronousOnly => false;

    /// <summary>
    /// Decodes the first image. Returns null when the system has no decoder for the data and throws
    /// <see cref="InvalidDataException"/> for a damaged file. Called on any thread.
    /// </summary>
    /// <remarks>Call <see cref="PlatformImageRequest.Accept"/> with the stored size before allocating pixels.</remarks>
    internal abstract PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request);

    internal virtual Task<PlatformImagePixels?> DecodeAsync(byte[] encoded, PlatformImageRequest request, CancellationToken cancellationToken)
        => Task.Run(() => Decode(encoded, request), cancellationToken);

    /// <summary>Encodes opaque RGBA pixels as JPEG; quality is 1 to 100.</summary>
    internal abstract byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality);

    /// <summary>Opens a file or a packaged asset the way the native image control of this platform finds it.</summary>
    internal virtual Stream Open(ImageSource source)
        => File.OpenRead(source.ToLocalFilePath() ?? throw new ArgumentException("The image source has no content.", nameof(source)));

    internal virtual Task<Stream> OpenAsync(ImageSource source, CancellationToken cancellationToken) => Task.FromResult(Open(source));

    /// <summary>No platform is connected, for example in tests.</summary>
    internal sealed class None : PlatformImageCodec
    {
        public override bool IsSupported => false;
        internal override PlatformImagePixels? Decode(byte[] encoded, PlatformImageRequest request) => null;
        internal override byte[] EncodeJpeg(byte[] rgba, int width, int height, int quality) => throw new NotSupportedException();
    }
}

/// <summary>Checks an image before it is decoded and says how large the result has to be.</summary>
internal sealed class PlatformImageRequest(Func<int, int, (int Width, int Height)> accept)
{
    /// <summary>
    /// Validates the stored size and returns the smallest size the pixels may have. A decoder that cannot scale while it
    /// decodes returns the full size.
    /// </summary>
    internal (int Width, int Height) Accept(int width, int height) => accept(width, height);
}

/// <summary>Straight-alpha RGBA rows without padding.</summary>
internal sealed class PlatformImagePixels(byte[] rgba, int width, int height)
{
    internal byte[] Rgba { get; } = rgba;
    internal int Width { get; } = width;
    internal int Height { get; } = height;

    /// <summary>The size before the decoder scaled it.</summary>
    internal int SourceWidth { get; init; } = width;
    internal int SourceHeight { get; init; } = height;

    /// <summary>The system has already applied the orientation stored in the file.</summary>
    internal bool IsOriented { get; init; }
}
