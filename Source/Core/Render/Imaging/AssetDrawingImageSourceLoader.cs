using System.IO;

namespace MicroSugar.Mxui.Rendering;

/// <summary>
/// Adds a platform asset reader to an existing image decoder. Asset streams are owned and
/// disposed by this adapter; the decoder only sees an encoded byte snapshot. No platform
/// resource root or image codec is built into the drawing control.
/// </summary>
public sealed class AssetDrawingImageSourceLoader : IAsyncDrawingImageSourceLoader, ISizedDrawingImageSourceLoader
{
    private readonly IDrawingImageSourceLoader _decoder;
    private readonly Func<string, Stream>? _openAsset;
    private readonly Func<string, CancellationToken, Task<Stream>>? _openAssetAsync;

    public AssetDrawingImageSourceLoader(IDrawingImageSourceLoader decoder,
        Func<string, Stream>? openAsset,
        Func<string, CancellationToken, Task<Stream>>? openAssetAsync = null)
    {
        _decoder = decoder ?? throw new ArgumentNullException(nameof(decoder));
        _openAsset = openAsset;
        _openAssetAsync = openAssetAsync;
        if (openAsset is null && openAssetAsync is null)
            throw new ArgumentException("At least one asset reader is required.", nameof(openAsset));
    }

    public DrawingImage Load(ImageSource source)
        => Load(source, 0, 0);

    public DrawingImage Load(ImageSource source, int maxPixelWidth, int maxPixelHeight)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (source.Asset is not { } asset) return Decode(source, maxPixelWidth, maxPixelHeight);
        ValidateAssetName(asset);
        if (_openAsset is null)
            throw new NotSupportedException("This asset reader only supports asynchronous loading.");
        using var input = _openAsset(asset) ?? throw new FileNotFoundException("Asset reader returned no stream.", asset);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return Decode(ImageSource.FromBytes(output.ToArray()), maxPixelWidth, maxPixelHeight);
    }

    public async Task<DrawingImage> LoadAsync(ImageSource source, CancellationToken cancellationToken)
        => await LoadAsync(source, 0, 0, cancellationToken).ConfigureAwait(false);

    public async Task<DrawingImage> LoadAsync(ImageSource source, int maxPixelWidth, int maxPixelHeight,
        CancellationToken cancellationToken)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Asset is not { } asset)
        {
            if (_decoder is ISizedDrawingImageSourceLoader sized)
                return await sized.LoadAsync(source, maxPixelWidth, maxPixelHeight, cancellationToken).ConfigureAwait(false);
            if (maxPixelWidth != 0 || maxPixelHeight != 0)
                throw new NotSupportedException("The wrapped image decoder does not support bounded output.");
            if (_decoder is IAsyncDrawingImageSourceLoader asyncDecoder)
                return await asyncDecoder.LoadAsync(source, cancellationToken).ConfigureAwait(false);
            return await Task.Run(() => Decode(source, maxPixelWidth, maxPixelHeight), cancellationToken).ConfigureAwait(false);
        }

        ValidateAssetName(asset);

        using var input = _openAssetAsync is not null
            ? await _openAssetAsync(asset, cancellationToken).ConfigureAwait(false)
            : await Task.Run(() => _openAsset!(asset), cancellationToken).ConfigureAwait(false);
        if (input is null) throw new FileNotFoundException("Asset reader returned no stream.", asset);
        using var output = new MemoryStream();
        await input.CopyToAsync(output, 81920, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var encoded = ImageSource.FromBytes(output.ToArray());
        if (_decoder is ISizedDrawingImageSourceLoader sizedDecoder)
            return await sizedDecoder.LoadAsync(encoded, maxPixelWidth, maxPixelHeight, cancellationToken).ConfigureAwait(false);
        if (maxPixelWidth != 0 || maxPixelHeight != 0)
            throw new NotSupportedException("The wrapped image decoder does not support bounded output.");
        if (_decoder is IAsyncDrawingImageSourceLoader decoder)
            return await decoder.LoadAsync(encoded, cancellationToken).ConfigureAwait(false);
        return await Task.Run(() => Decode(encoded, maxPixelWidth, maxPixelHeight), cancellationToken).ConfigureAwait(false);
    }

    private DrawingImage Decode(ImageSource source, int width, int height)
    {
        if (_decoder is ISizedDrawingImageSourceLoader sized)
            return sized.Load(source, width, height);
        if (width != 0 || height != 0)
            throw new NotSupportedException("The wrapped image decoder does not support bounded output.");
        return _decoder.Load(source);
    }

    private static void ValidateAssetName(string name)
    {
        // FromAsset names match project Link paths, never an arbitrary filesystem path or URL.
        if (name.Length == 0 || name[0] == '/' || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0)
            throw new ArgumentException("Asset names must be relative Link paths with '/' separators.", nameof(name));
        foreach (var part in name.Split('/'))
            if (part.Length == 0 || part == "." || part == "..")
                throw new ArgumentException("Asset names must be relative Link paths with '/' separators.", nameof(name));
    }
}
