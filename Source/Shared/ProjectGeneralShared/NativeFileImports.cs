using System.IO;
namespace MicroSugar.Mxui;

/// <summary>Native file-list adapters only; plain URI metadata never calls this helper.</summary>
internal static class NativeFileImports
{
    internal static ImportedFile LocalPath(string path)
    {
        if (!PickedFileStorage.IsFullyQualifiedPath(path) || path.IndexOf('\0') >= 0) throw new FormatException("A native file needs an absolute path.");
        var uri = new Uri(path, UriKind.Absolute); var name = Path.GetFileName(path); if (string.IsNullOrEmpty(name)) name = path;
        return new(name, uri, path, openReadAsync: token => Task.Run<Stream?>(() => { token.ThrowIfCancellationRequested(); return File.OpenRead(path); }, token),
            persistReadAccessAsync: token => PickedFileStorage.CreateAccess(path, false, false).PersistAsync(token));
    }
    internal static FileImportBatch Paths(IEnumerable<string> paths)
    {
        var items = new List<ImportedFile>();
        try
        {
            foreach (var path in paths)
            { if (items.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files."); items.Add(LocalPath(path)); }
            return new(items);
        }
        finally { foreach (var item in items) item.Dispose(); }
    }
    internal static FileImportBatch UriList(string? text)
    {
        var items = new List<ImportedFile>();
        try { foreach (var uri in TransferUriList.Parse(text)) items.Add(uri.IsFile ? LocalPath(uri.LocalPath) : FileImportBatch.FromUri(uri)); return new(items); }
        finally { foreach (var item in items) item.Dispose(); }
    }
}
