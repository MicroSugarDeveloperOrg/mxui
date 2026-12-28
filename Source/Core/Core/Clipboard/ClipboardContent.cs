using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui;

/// <summary>Read a single clipboard generation. Combined offers must be committed in one operation.
/// Providers unable to guarantee consistency must return Unsupported, never splice generations.</summary>
public interface IClipboardContent
{
    ClipboardCapabilities Capabilities { get; }
    bool SupportsCombinedWrite { get; }
    bool SupportsLocalObjects { get; }
    Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default);
    Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default);
    Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default);
}

public enum ClipboardStatus { Success, NoMatch, Unsupported, AccessDenied, Changed, Busy, Failed }
public sealed record ClipboardRequest(IReadOnlyList<string> Formats,
    bool IncludeImage = false, bool IncludeFiles = false, IReadOnlyList<ClipboardObjectKey>? Objects = null)
{
    internal static ClipboardRequest Normalize(ClipboardRequest request)
    {
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (request.Formats is null || request.Formats.Count > DataTransferPackage.MaximumFormats)
            throw new ArgumentException("Invalid format list.", nameof(request));
        var formats = request.Formats.Select(DataTransferPackage.NormalizeFormat).Distinct().ToArray();
        var keys = request.Objects?.Distinct().ToArray();
        if (keys?.Any(k => k is null) == true) throw new ArgumentException("Null object key.", nameof(request));
        return request with { Formats = formats, Objects = keys };
    }
}

public sealed record ClipboardOffer(DataTransferPackage Data, ClipboardImage? Image = null,
    FileExportBatch? Files = null, ClipboardObjects? Objects = null)
{
    internal static int Validate(ClipboardOffer offer)
    {
        if (offer is null) throw new ArgumentNullException(nameof(offer));
        if (offer.Data is null) throw new ArgumentException("Data is required.", nameof(offer));
        int count = (offer.Data.Formats.Count > 0 ? 1 : 0) + (offer.Image is null ? 0 : 1)
            + (offer.Files is null ? 0 : 1) + (offer.Objects is { IsEmpty: false } ? 1 : 0);
        if (count == 0) throw new ArgumentException("Use ClearAsync for an empty offer.", nameof(offer));
        return count;
    }
}

public sealed record ClipboardReadResult(ClipboardStatus Status, ClipboardSnapshot? Snapshot);

/// <summary>Owns an independent lease on imported files. Retain Files before handing them off.</summary>
public sealed class ClipboardSnapshot : IDisposable
{
    public DataTransferPackage Data { get; }
    public ClipboardImage? Image { get; }
    public FileImportBatch? Files { get; }
    public ClipboardObjects Objects { get; }

    private ClipboardSnapshot(DataTransferPackage data, ClipboardImage? image, FileImportBatch? files, ClipboardObjects? objects)
    {
        Data = data ?? throw new ArgumentNullException(nameof(data));
        Image = CopyImage(image);
        Objects = objects ?? ClipboardObjects.Empty;
        Files = files?.Retain();
    }

    internal static ClipboardImage? CopyImage(ClipboardImage? image) => image is null ? null :
        new ClipboardImage(image.PixelWidth, image.PixelHeight, (byte[])image.Rgba32.Clone());

    public static ClipboardSnapshot Create(DataTransferPackage data, ClipboardImage? image = null,
        FileImportBatch? files = null, ClipboardObjects? objects = null) => new(data, image, files, objects);

    public void Dispose() => Files?.Dispose();
}

public abstract class ClipboardObjectKey { private protected ClipboardObjectKey() { } }
public sealed class ClipboardObjectKey<T> : ClipboardObjectKey where T : class { public ClipboardObjectKey() { } }

/// <summary>In-process references indexed by key identity. Never serialize these entries.</summary>
public sealed class ClipboardObjects
{
    private readonly Dictionary<ClipboardObjectKey, object> _entries;
    private ClipboardObjects(Dictionary<ClipboardObjectKey, object> entries) => _entries = entries;
    public static ClipboardObjects Empty { get; } = new(new());
    internal bool IsEmpty => _entries.Count == 0;

    public ClipboardObjects With<T>(ClipboardObjectKey<T> key, T value) where T : class
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (value is null) throw new ArgumentNullException(nameof(value));
        return new(new Dictionary<ClipboardObjectKey, object>(_entries) { [key] = value });
    }

    public bool TryGet<T>(ClipboardObjectKey<T> key, out T? value) where T : class
    {
        value = _entries.TryGetValue(key, out var found) ? (T)found : null;
        return value is not null;
    }

    internal ClipboardObjects Select(IReadOnlyList<ClipboardObjectKey>? keys)
    {
        if (keys is null || IsEmpty) return Empty;
        var result = new Dictionary<ClipboardObjectKey, object>();
        foreach (var key in keys) if (_entries.TryGetValue(key, out var value)) result[key] = value;
        return result.Count == 0 ? Empty : new(result);
    }
}

public static class ClipboardContentExtensions
{
    private static readonly ConditionalWeakTable<IClipboardProvider, LegacyClipboardContent> Adapters = new();
    public static IClipboardContent AsContent(this IClipboardProvider provider)
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        return provider as IClipboardContent ?? Adapters.GetValue(provider, static value => new(value));
    }
}
