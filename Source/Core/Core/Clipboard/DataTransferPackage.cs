using System.Collections.ObjectModel;
using System.Text;

namespace MicroSugar.Mxui;

/// <summary>One immutable logical item with alternative representations. Bytes are owned,
/// never CLR-serialized; native providers publish all formats in one operation.</summary>
public sealed class DataTransferPackage
{
    public const int MaximumFormats = 32;
    public const int MaximumBytes = 16 * 1024 * 1024;
    public const string Text = "text/plain";
    public const string Html = "text/html";
    public const string Rtf = "text/rtf";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly Dictionary<string, byte[]> _data;
    public static DataTransferPackage Empty { get; } = new(Array.Empty<KeyValuePair<string, byte[]>>());
    public IReadOnlyList<string> Formats { get; }
    public int ByteCount { get; }
    public DataTransferPackage(IEnumerable<KeyValuePair<string, byte[]>> data)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        _data = new(StringComparer.Ordinal); var count = 0;
        foreach (var item in data)
        {
            var name = NormalizeFormat(item.Key);
            if (item.Value is null || item.Value.Length > MaximumBytes - count || _data.Count >= MaximumFormats || _data.ContainsKey(name))
                throw new ArgumentException("Duplicate, null or oversized transfer data.", nameof(data));
            _data.Add(name, (byte[])item.Value.Clone()); count += item.Value.Length;
        }
        ByteCount = count; Formats = new ReadOnlyCollection<string>(_data.Keys.ToArray());
    }
    public static string NormalizeFormat(string format)
    {
        if (format is null || format.Length > 127) throw new ArgumentException("A MIME type is required.", nameof(format));
        return TryNormalizeFormat(format) ?? throw new ArgumentException(
            $"\"{format}\" is not a MIME type without parameters. For application data, use {nameof(DataTransferFormats)}.{nameof(DataTransferFormats.Application)}.", nameof(format));
    }
    private static string? TryNormalizeFormat(string? format)
    {
        if (format is null || format.Length > 127) return null;
        var name = format.ToLowerInvariant(); var slash = name.IndexOf('/');
        return slash <= 0 || slash != name.LastIndexOf('/') || slash == name.Length - 1 ||
            name.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || "!#$&^_.+-/".IndexOf(c) >= 0)) ? null : name;
    }
    // Queries treat a name that no package can contain as an absent format. Writes reject it, so data is never dropped silently.
    private byte[]? Find(string? format) => TryNormalizeFormat(format) is { } name && _data.TryGetValue(name, out var bytes) ? bytes : null;
    /// <summary>False for an absent format, including a name that is not a MIME type.</summary>
    public bool Contains(string format) => Find(format) is not null;
    /// <summary>A copy of the data, or null for an absent format, including a name that is not a MIME type.</summary>
    public byte[]? GetBytes(string format) => (byte[]?)Find(format)?.Clone();
    /// <summary>The UTF-8 text, or null for an absent format, including a name that is not a MIME type.</summary>
    public string? GetText(string format = Text) => Find(format) is { } bytes ? Utf8.GetString(bytes) : null;
    public DataTransferPackage WithBytes(string format, byte[]? bytes)
    {
        format = NormalizeFormat(format);
        return new(_data.Where(pair => pair.Key != format).Concat(bytes is null ? Array.Empty<KeyValuePair<string, byte[]>>() : new[] { new KeyValuePair<string, byte[]>(format, bytes) }));
    }
    public DataTransferPackage WithText(string? value, string format = Text) => WithBytes(format, value is null ? null : Utf8.GetBytes(value));
    /// <summary>The requested formats that this package contains. Names that are not MIME types select nothing.</summary>
    public DataTransferPackage Select(IEnumerable<string> formats)
    {
        var names = new HashSet<string>(formats.Select(TryNormalizeFormat).OfType<string>(), StringComparer.Ordinal);
        return new(_data.Where(pair => names.Contains(pair.Key)));
    }
}

/// <summary>Optional extension of the existing clipboard. Call on its UI thread.
/// Unsupported/denied writes return false and must not publish a partial package.
/// Reads return only requested, available formats; null means unavailable/denied.</summary>
public interface IClipboardDataProvider
{
    Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default);
    Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default);
}

public static class ClipboardDataExtensions
{
    // Old application-provided text clipboards keep working. Rich native providers
    // never silently replace an unsuccessful multi-format write with plain text.
    public static Task<bool> SetDataAsync(this ITextClipboard clipboard, DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (data is null) throw new ArgumentNullException(nameof(data));
        return clipboard is IClipboardDataProvider provider ? provider.SetDataAsync(data, cancellationToken) :
            data.GetText() is { } text ? clipboard.SetTextAsync(text) : Task.FromResult(false);
    }
    public static async Task<DataTransferPackage?> GetDataAsync(this ITextClipboard clipboard, IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (formats is null || formats.Count > DataTransferPackage.MaximumFormats) throw new ArgumentException("Invalid format request.", nameof(formats));
        var requested = formats.Select(DataTransferPackage.NormalizeFormat).Distinct().ToArray();
        if (clipboard is IClipboardDataProvider provider) return await provider.GetDataAsync(requested, cancellationToken).ConfigureAwait(false);
        if (!requested.Contains(DataTransferPackage.Text)) return null;
        var text = await clipboard.GetTextAsync().ConfigureAwait(false); cancellationToken.ThrowIfCancellationRequested();
        return text is null ? null : DataTransferPackage.Empty.WithText(text);
    }
}
