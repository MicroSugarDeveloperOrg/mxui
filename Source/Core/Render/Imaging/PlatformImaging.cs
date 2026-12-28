using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Rendering;

/// <summary>What an application uses for images when it has not registered a codec or a loader of its own.</summary>
internal sealed class PlatformImaging
{
    private static readonly ConditionalWeakTable<IMxuiApplication, PlatformImaging> Applications = new();
    internal PlatformImageDecoder Decoder { get; }

    /// <summary>The platform decodes on the calling thread, so its codec can stand in for a registered one.</summary>
    internal bool IsSynchronous => !Decoder.Codec.IsAsynchronousOnly;

    /// <summary>Opens sources as the platform does and decodes with the application's decoder, or else with the platform's.</summary>
    internal IDrawingImageSourceLoader Loader { get; }

    private PlatformImaging(IMxuiApplication application, PlatformImageCodec codec)
    {
        Decoder = new(codec);
        var registered = DrawingImageCodecs.FindDecoder(application);
        Loader = registered is not null ? new PlatformImageLoader(codec, registered)
            : IsSynchronous ? new PlatformImageLoader(codec, Decoder) : new AsynchronousPlatformImageLoader(codec, Decoder);
    }

    /// <summary>Null when no platform bridge provides a codec.</summary>
    internal static PlatformImaging? For(IMxuiApplication? application)
    {
        if (application is null) return null;
        if (Applications.TryGetValue(application, out var known)) return known;
        return application.Capabilities is { } capabilities && capabilities.TryGet<PlatformImageCodec>(out var codec) && codec is { IsSupported: true }
            ? Applications.GetValue(application, key => new(key, codec)) : null;
    }

    internal const string AsynchronousOnly = "This platform decodes images asynchronously. Use an image control or ImagePipeline, or register UseSimdCodecsImaging() from the Mxui.Imaging.SimdCodecs package to decode synchronously.";
}

/// <summary>Loads bytes, streams, files and packaged assets.</summary>
internal class PlatformImageLoader(PlatformImageCodec platform, IDrawingImageDecoder decoder) : ISizedDrawingImageSourceLoader
{
    public DrawingImage Load(ImageSource source) => Load(source, 0, 0);

    public DrawingImage Load(ImageSource source, int maxPixelWidth, int maxPixelHeight)
    {
        Check(source);
        if (this is IAsyncOnlyDrawingImageSourceLoader) throw new NotSupportedException(PlatformImaging.AsynchronousOnly);
        if (source.Bytes is { } bytes) return decoder.Decode(bytes, maxPixelWidth, maxPixelHeight);
        if (source.Stream is { } borrowed) return decoder.Decode(Read(borrowed), maxPixelWidth, maxPixelHeight);
        using var opened = platform.Open(source);
        return decoder.Decode(Read(opened), maxPixelWidth, maxPixelHeight);
    }

    public Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken cancellationToken) => LoadAsync(source, 0, 0, cancellationToken);

    public async Task<DrawingImage> LoadAsync(ImageSource source, int maxPixelWidth, int maxPixelHeight, CancellationToken cancellationToken)
    {
        Check(source); cancellationToken.ThrowIfCancellationRequested();
        byte[] encoded;
        if (source.Bytes is { } bytes) encoded = bytes;
        else if (source.Stream is { } borrowed) encoded = await ReadAsync(borrowed, cancellationToken).ConfigureAwait(false);
        else
        {
            using var opened = await platform.OpenAsync(source, cancellationToken).ConfigureAwait(false);
            encoded = await ReadAsync(opened, cancellationToken).ConfigureAwait(false);
        }
        return decoder is PlatformImageDecoder system
            ? await system.DecodeAsync(encoded, maxPixelWidth, maxPixelHeight, cancellationToken).ConfigureAwait(false)
            : await Task.Run(() => decoder.Decode(encoded, maxPixelWidth, maxPixelHeight), cancellationToken).ConfigureAwait(false);
    }

    private static void Check(ImageSource source)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (source.ByteLength > PlatformImageDecoder.MaximumEncodedBytes) throw TooLarge();
        if (source.Asset is not { } asset) return;
        // Asset names match project Link paths, never an arbitrary file or address.
        if (asset.IndexOf('\\') >= 0 || asset.IndexOf(':') >= 0 || asset.Split('/').Any(static part => part.Length == 0 || part is "." or ".."))
            throw new ArgumentException("Asset names must be relative Link paths with '/' separators.", nameof(source));
    }

    private static InvalidDataException TooLarge() => new("The encoded image exceeds the default size limit.");

    private static byte[] Read(Stream stream)
    {
        using var output = new MemoryStream(); var buffer = new byte[81920]; int count;
        while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
        { if (output.Length + count > PlatformImageDecoder.MaximumEncodedBytes) throw TooLarge(); output.Write(buffer, 0, count); }
        return output.ToArray();
    }

    private static async Task<byte[]> ReadAsync(Stream stream, CancellationToken token)
    {
        using var output = new MemoryStream(); var buffer = new byte[81920]; int count;
        while ((count = await stream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
        { if (output.Length + count > PlatformImageDecoder.MaximumEncodedBytes) throw TooLarge(); output.Write(buffer, 0, count); }
        return output.ToArray();
    }
}

/// <summary>Tells image controls to load asynchronously without being asked to.</summary>
internal sealed class AsynchronousPlatformImageLoader(PlatformImageCodec platform, PlatformImageDecoder decoder) : PlatformImageLoader(platform, decoder), IAsyncOnlyDrawingImageSourceLoader;
