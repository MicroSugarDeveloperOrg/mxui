using Foundation;

namespace MicroSugar.Mxui.iOS;

public sealed partial class IOSClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (files.Files.Any(file => file.IsDirectory)) return Task.FromResult(false);
        var providers = new List<NSItemProvider>();
        try
        {
            foreach (var file in files.Files) providers.Add(IosFileExport.Provider(files, file));
            // The OS asks item providers for file representations instead of merely
            // handing another sandbox an unusable private file URL string.
            _pasteboard.SetItemProviders(providers.ToArray(), false, null!); return Task.FromResult(true);
        }
        catch { return Task.FromResult(false); } finally { foreach (var provider in providers) provider.Dispose(); }
    }
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); var items = new List<ImportedFile>();
        try
        {
            var pasteboard = _pasteboard; var version = pasteboard.ChangeCount;
            var providers = pasteboard.ItemProviders;
            if (providers.Length > TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
            long remaining = 268435456;
            foreach (var provider in providers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var file = await AppleFileImports.FromProviderAsync(provider, cancellationToken, Math.Min(67108864, remaining));
                if (file is not null) { items.Add(file); remaining -= file.Length ?? 0; }
            }
            foreach (var url in items.Count == 0 ? pasteboard.Urls ?? Array.Empty<NSUrl>() : Array.Empty<NSUrl>())
            {
                using (url)
                {
                    if (items.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
                    items.Add(AppleFileImports.FromUrl(url));
                }
            }
            if (items.Count == 0)
            {
                var data = await GetDataAsync(new[] { TransferUriList.Format }, cancellationToken);
                foreach (var uri in TransferUriList.Parse(data?.GetText(TransferUriList.Format))) items.Add(FileImportBatch.FromUri(uri));
            }
            cancellationToken.ThrowIfCancellationRequested(); return version == pasteboard.ChangeCount ? new(items) : null;
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
        finally { foreach (var item in items) item.Dispose(); }
    }
    internal static string NativeFormat(string mime) => AppleDataTransfer.NativeFormat(mime);
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (data.Formats.Count == 0) return Task.FromResult(false);
            using var item = new NSMutableDictionary();
            foreach (var format in data.Formats) { using var key = new NSString(NativeFormat(format)); using var bytes = NSData.FromArray(data.GetBytes(format)!); item[key] = bytes; }
            _pasteboard.Items = new NSDictionary[] { item }; return Task.FromResult(true);
        }
        catch { return Task.FromResult(false); }
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var version = _pasteboard.ChangeCount;
            using var item = _pasteboard.Items.FirstOrDefault();
            var result = DataTransferPackage.Empty;
            if (item is null) return Task.FromResult<DataTransferPackage?>(result);
            foreach (var name in formats.Take(DataTransferPackage.MaximumFormats))
            {
                var format = DataTransferPackage.NormalizeFormat(name); using var key = new NSString(NativeFormat(format));
                var value = item[key];
                if (value is NSData bytes) { if (bytes.Length > DataTransferPackage.MaximumBytes) return Task.FromResult<DataTransferPackage?>(null); result = result.WithBytes(format, bytes.ToArray()); }
                else if (value is NSString text) result = result.WithText(text.ToString(), format);
            }
            return Task.FromResult<DataTransferPackage?>(_pasteboard.ChangeCount == version ? result : null);
        }
        catch { return Task.FromResult<DataTransferPackage?>(null); }
    }
}
