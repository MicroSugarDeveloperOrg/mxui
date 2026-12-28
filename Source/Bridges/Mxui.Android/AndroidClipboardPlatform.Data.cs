using Android.Content;

namespace MicroSugar.Mxui.Android;

public sealed partial class AndroidClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { using var clip = AndroidExportContentProvider.CreateClip(files); _manager.PrimaryClip = clip; ReleaseContent(); return Task.FromResult(true); }
        catch { return Task.FromResult(false); }
    }
    public Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var resolver = AndroidContext.CurrentActivity?.ContentResolver;
            return Task.FromResult(resolver is null ? null : AndroidFileImports.Read(_manager.PrimaryClip, resolver));
        }
        catch { return Task.FromResult<FileImportBatch?>(null); }
    }
    internal static ClipData CreateDataClip(DataTransferPackage data)
    {
        if (data.Formats.Count == 0 || data.ByteCount > 512 * 1024) throw new ArgumentException("Android transfer exceeds its Binder budget.", nameof(data));
        using var intent = new Intent("com.microsugar.mxui.DATA_TRANSFER");
        foreach (var format in data.Formats) if (format is not (DataTransferPackage.Text or DataTransferPackage.Html)) intent.PutExtra(format, data.GetBytes(format));
        using var text = new Java.Lang.String(data.GetText() ?? string.Empty);
        using var description = new ClipDescription("Mxui", data.Formats.ToArray());
        using var item = new ClipData.Item(text, data.GetText(DataTransferPackage.Html), intent, null);
        return new ClipData(description, item);
    }
    // Android exposes text/HTML directly. Other MIME bytes use an explicit Intent
    // representation (extras keyed by MIME), not an object reference or hidden cache.
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (data.Formats.Count == 0 || data.ByteCount > 512 * 1024) return Task.FromResult(false); // bounded Binder transaction
            using var clip = CreateDataClip(data); _manager.PrimaryClip = clip; ReleaseContent();
            return Task.FromResult(true);
        }
        catch { return Task.FromResult(false); }
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Task.FromResult(ReadClipData(_manager.PrimaryClip, formats));
        }
        catch { return Task.FromResult<DataTransferPackage?>(null); }
    }
    internal static DataTransferPackage? ReadClipData(ClipData? clip, IReadOnlyList<string> formats)
    {
        if (clip is null || clip.ItemCount == 0) return null;
        var item = clip.GetItemAt(0); if (item is null) return null;
        var data = DataTransferPackage.Empty;
        foreach (var name in formats.Take(DataTransferPackage.MaximumFormats))
        {
            string format;
            try { format = DataTransferPackage.NormalizeFormat(name); }
            catch (ArgumentException) { continue; } // Native ClipDescription may advertise image/*.
            if (format == DataTransferPackage.Text) data = data.WithText(item.Text?.ToString());
            else if (format == DataTransferPackage.Html) data = data.WithText(item.HtmlText, format);
            else if (clip.Description?.HasMimeType(format) == true && item.Intent?.GetByteArrayExtra(format) is { } bytes) data = data.WithBytes(format, bytes);
        }
        return data;
    }
}
