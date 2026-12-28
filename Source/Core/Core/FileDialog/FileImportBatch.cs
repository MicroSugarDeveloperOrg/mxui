using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui;

/// <summary>Owns retained handles, not file contents. Native callbacks release their
/// originals after dispatch; callers retain a batch before starting asynchronous work.</summary>
public sealed class FileImportBatch : IDisposable
{
    private bool _disposed;
    public IReadOnlyList<ImportedFile> Files { get; }
    public FileImportBatch(IEnumerable<ImportedFile> files)
    {
        var retained = new List<ImportedFile>();
        try
        {
            foreach (var file in files ?? throw new ArgumentNullException(nameof(files)))
            { if (retained.Count == TransferUriList.MaximumItems) throw new ArgumentException("Too many import files.", nameof(files)); retained.Add(file.Retain()); }
            Files = retained.AsReadOnly();
        }
        catch { foreach (var item in retained) item.Dispose(); throw; }
    }
    public FileImportBatch Retain() => !_disposed ? new(Files) : throw new ObjectDisposedException(nameof(FileImportBatch));
    public static FileImportBatch FromUris(IEnumerable<Uri> uris)
    {
        var items = new List<ImportedFile>();
        try
        {
            foreach (var uri in TransferUriList.Parse(TransferUriList.Encode(uris))) items.Add(FromUri(uri));
            return new(items);
        }
        finally { foreach (var item in items) item.Dispose(); }
    }
    /// <summary>Metadata only: a file URI names a local path but grants no read access.</summary>
    internal static ImportedFile FromUri(Uri uri) => new(NameOf(uri), uri, uri.IsFile ? uri.LocalPath : null);
    private static string NameOf(Uri uri)
    {
        var path = uri.AbsolutePath.TrimEnd('/');
        var escaped = path[(path.LastIndexOf('/') + 1)..];
        if (escaped.Length == 0) return uri.Host.Length != 0 ? uri.Host : uri.AbsoluteUri;
        var name = Uri.UnescapeDataString(escaped);
        // A decoded name must stay a single file name.
        return string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Any(value => value is '/' or '\\' || char.IsControl(value)) ? escaped : name;
    }
    public static FileImportBatch FromDrop(DragData data)
    {
        if (data is null) throw new ArgumentNullException(nameof(data));
        var items = new List<ImportedFile>(); var unique = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var file in data.Files)
            {
                if (items.Count == TransferUriList.MaximumItems) throw new ArgumentException("Too many dropped files.");
                var item = file.ImportFile?.Retain();
                if (item is null)
                {
                    Uri.TryCreate(file.Path, UriKind.Absolute, out var uri);
                    item = new(file.Name, uri, uri?.IsFile == true ? uri.LocalPath : null,
                        openReadAsync: file.CanOpenRead ? token => file.HasPath ? Task.Run<System.IO.Stream?>(() => file.OpenRead(), token) : Task.FromResult<System.IO.Stream?>(file.OpenRead()) : null);
                }
                items.Add(item); if (item.Uri is not null) unique.Add(item.Uri.AbsoluteUri);
            }
            foreach (var uri in TransferUriList.Parse(data.Data.GetText(TransferUriList.Format)))
                if (unique.Add(uri.AbsoluteUri))
                { if (items.Count == TransferUriList.MaximumItems) throw new ArgumentException("Too many dropped files."); items.Add(FromUri(uri)); }
            return new(items);
        }
        finally { foreach (var item in items) item.Dispose(); }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; foreach (var item in Files) item.Dispose(); }
}

public interface IClipboardFileImportProvider
{
    /// <summary>UI-thread entry. Returns an owned batch; never opens file contents.</summary>
    Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default);
}
public static class ClipboardFileImportExtensions
{
    public static async Task<FileImportBatch?> GetFileImportsAsync(this IClipboardProvider provider, CancellationToken cancellationToken = default)
    {
        if (provider is null) throw new ArgumentNullException(nameof(provider));
        cancellationToken.ThrowIfCancellationRequested();
        FileImportBatch? result = null;
        try
        {
            if (provider is IClipboardFileImportProvider files) result = await files.GetFileImportsAsync(cancellationToken);
            else
            {
                var data = await provider.GetDataAsync(new[] { TransferUriList.Format }, cancellationToken);
                if (data is not null) result = FileImportBatch.FromUris(TransferUriList.Parse(data.GetText(TransferUriList.Format)));
            }
            cancellationToken.ThrowIfCancellationRequested(); return result;
        }
        catch (OperationCanceledException) { result?.Dispose(); throw; }
        catch { result?.Dispose(); return null; }
    }
}

/// <summary>Optional actual persistent-grant revocation; local-path and Apple
/// bookmarks carry no independently revocable OS grant and do not claim this capability.</summary>
public interface IPickedFileBookmarkRevoker
{
    Task<bool> RevokeAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default);
}
