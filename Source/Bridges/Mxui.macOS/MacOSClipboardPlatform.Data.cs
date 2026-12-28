using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

public sealed partial class MacOSClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); var urls = files.Files.Select(file => NSUrl.FromFilename(file.Path)).ToArray();
        try { Pasteboard.ClearContents(); return Task.FromResult(Pasteboard.WriteObjects(urls)); }
        catch { return Task.FromResult(false); } finally { foreach (var url in urls) url.Dispose(); }
    }
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested(); var items = new List<ImportedFile>();
        try
        {
            var version = Pasteboard.ChangeCount;
            if (MacFilePromises.Contains(Pasteboard))
            {
                var promised = await MacFilePromises.ReadAsync(Pasteboard, cancellationToken);
                if (Pasteboard.ChangeCount != version) { promised?.Dispose(); return null; }
                return promised;
            }
            var objects = Pasteboard.ReadObjectsForClasses(new[] { new ObjCRuntime.Class(typeof(NSUrl)) }, null);
            foreach (var item in objects ?? Array.Empty<Foundation.NSObject>())
            {
                using (item)
                {
                    if (items.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
                    if (item is NSUrl url) items.Add(AppleFileImports.FromUrl(url));
                }
            }
            if (items.Count == 0) foreach (var uri in TransferUriList.Parse(ReadPackage(Pasteboard, new[] { TransferUriList.Format }).GetText(TransferUriList.Format))) items.Add(FileImportBatch.FromUri(uri));
            return version == Pasteboard.ChangeCount ? new(items) : null;
        }
        catch (OperationCanceledException) { throw; } catch { return null; }
        finally { foreach (var item in items) item.Dispose(); }
    }
    internal static string NativeFormat(string mime) => AppleDataTransfer.NativeFormat(mime);
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (data.Formats.Count == 0) return Task.FromResult(false);
            using var item = new NSPasteboardItem();
            foreach (var format in data.Formats) { using var bytes = NSData.FromArray(data.GetBytes(format)!); if (!item.SetDataForType(bytes, NativeFormat(format))) return Task.FromResult(false); }
            Pasteboard.ClearContents(); return Task.FromResult(Pasteboard.WriteObjects(new[] { item }));
        }
        catch { return Task.FromResult(false); }
    }
    internal static DataTransferPackage ReadPackage(NSPasteboard pasteboard, IReadOnlyList<string> formats)
    {
        var version = pasteboard.ChangeCount;
        using var item = pasteboard.PasteboardItems?.FirstOrDefault();
        var result = DataTransferPackage.Empty;
        if (item is null) return result;
        foreach (var name in formats.Take(DataTransferPackage.MaximumFormats))
        {
            var format = DataTransferPackage.NormalizeFormat(name); using var bytes = item.GetDataForType(NativeFormat(format));
            if (bytes is not null) { if (bytes.Length > DataTransferPackage.MaximumBytes) throw new InvalidOperationException("Transfer budget exceeded."); result = result.WithBytes(format, bytes.ToArray()); }
        }
        if (pasteboard.ChangeCount != version) throw new InvalidOperationException("Clipboard changed while reading representations.");
        return result;
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return Task.FromResult<DataTransferPackage?>(ReadPackage(Pasteboard, formats)); }
        catch { return Task.FromResult<DataTransferPackage?>(null); }
    }
}
