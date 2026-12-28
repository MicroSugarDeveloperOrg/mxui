using System.Text;

namespace MicroSugar.Mxui.HarmonyOS;

public sealed partial class HarmonyOSClipboardPlatform : IClipboardDataProvider, IClipboardFileImportProvider, IClipboardFileExportProvider
{
    private bool IsDataSupported => ActiveBackend?.IsDataSupported == true;

    public bool CanPublishFiles => IsDataSupported;

    public async Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        cancellationToken.ThrowIfCancellationRequested();
        if (data.Formats.Count == 0) return false;
        if (!IsDataSupported) return data.Formats.Count == 1 && data.GetText() is { } text && await SetTextAsync(text).ConfigureAwait(false);
        string payload = Encode(data);
        return await Request((backend, id) => backend.SendDataRequest(true, id, payload)).ConfigureAwait(false) is not null;
    }

    public async Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(formats);
        cancellationToken.ThrowIfCancellationRequested();
        var names = formats.Select(Normalize).OfType<string>().Distinct(StringComparer.Ordinal).Take(DataTransferPackage.MaximumFormats).ToArray();
        if (names.Length == 0) return DataTransferPackage.Empty;
        if (!IsDataSupported)
        {
            if (!names.Contains(DataTransferPackage.Text)) return DataTransferPackage.Empty;
            return await GetTextAsync().ConfigureAwait(false) is { } text ? DataTransferPackage.Empty.WithText(text) : null;
        }
        var lines = string.Join('\n', names);
        string? result = await Request((backend, id) => backend.SendDataRequest(false, id, lines)).ConfigureAwait(false);
        if (result is null) return null;
        try { return Decode(result).Select(names); }
        catch (Exception error) when (error is FormatException or ArgumentException) { HarmonyOSErrors.Log(error); return null; }
    }

    private async Task<string?> GetDataTextAsync()
    {
        try
        {
            var data = await GetDataAsync([DataTransferPackage.Text]).ConfigureAwait(false);
            return data?.GetText() is { Length: > 0 } text ? text : null;
        }
        catch (DecoderFallbackException error) { HarmonyOSErrors.Log(error); return null; }
    }

    public async Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsDataSupported) return false;
        var uris = new List<string>();
        foreach (var file in files.Files)
        {
            if (PickedFileBookmarkProvider.GetUri(file.Path) is not { } uri) return false;
            uris.Add(uri);
        }
        return uris.Count > 0 && await SetDataAsync(DataTransferPackage.Empty.WithText(string.Join("\r\n", uris), TransferUriList.Format),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetDataAsync([TransferUriList.Format], cancellationToken).ConfigureAwait(false);
        if (data is null) return null;
        var files = new List<ImportedFile>();
        try
        {
            // The parsed form can escape characters differently. The system only knows the text it gave out.
            foreach (var uri in TransferUriList.Parse(data.GetText(TransferUriList.Format)))
                files.Add(PickedFileBookmarkProvider.CreateImport(uri.OriginalString, uri));
            return new(files);
        }
        catch (Exception error) when (error is FormatException or ArgumentException) { HarmonyOSErrors.Log(error); return null; }
        finally { foreach (var file in files) file.Dispose(); }
    }

    private static string? Normalize(string format)
    {
        try { return DataTransferPackage.NormalizeFormat(format); }
        catch (ArgumentException) { return null; } // No clipboard can contain it.
    }

    /// <summary>Text goes first: other applications read the first format of an item by default.</summary>
    internal static string Encode(DataTransferPackage data)
        => string.Join('\n', data.Formats.OrderBy(format => format switch { DataTransferPackage.Text => 0, DataTransferPackage.Html => 1, _ => 2 })
            .Select(format => $"{format}:{Convert.ToBase64String(data.GetBytes(format)!)}"));

    internal static DataTransferPackage Decode(string payload)
        => new(payload.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line =>
        {
            int split = line.IndexOf(':');
            if (split <= 0) throw new FormatException("Invalid clipboard reply.");
            return new KeyValuePair<string, byte[]>(line[..split], Convert.FromBase64String(line[(split + 1)..]));
        }));
}
