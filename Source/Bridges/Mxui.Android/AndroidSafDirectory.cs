using Android.Content;
using Android.Provider;
using System.IO;
using Uri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

internal sealed class AndroidSafDirectory(ContentResolver resolver, string tree, string id, ActivityFlags rights) : IPickedDirectory
{
    private const string FolderMime = "vnd.android.document/directory";
    private static readonly string[] DirectoryColumns = ["document_id", "_display_name", "mime_type"];
    private static readonly string[] ItemColumns = ["document_id", "_display_name", "mime_type", "_size"];

    internal readonly record struct Document(string Id, string Name, string? Mime, long? Size)
    {
        internal bool IsFolder => Mime == FolderMime;
    }

    internal static Document ReadFolder(ContentResolver resolver, Uri tree, string id)
    {
        using var uri = DocumentsContract.BuildDocumentUriUsingTree(tree, id)!;
        using var cursor = resolver.Query(uri, DirectoryColumns, null, null, null);
        try
        {
            if (cursor is not null && cursor.MoveToFirst())
            {
                var folder = ReadDocument(cursor);
                if (folder.Id == id && folder.IsFolder) return folder;
            }
        }
        finally { cursor?.Close(); }
        throw new IOException("SAF directory metadata is unavailable.");
    }

    internal static IReadOnlyList<Document>? ReadChildren(ContentResolver resolver, Uri tree, string id, CancellationToken token, bool includeFileSize = false)
    {
        token.ThrowIfCancellationRequested();
        var items = new List<Document>();
        using var query = DocumentsContract.BuildChildDocumentsUriUsingTree(tree, id)!;
        using var signal = new global::Android.OS.CancellationSignal();
        using var registration = token.Register(signal.Cancel);
        using var cursor = resolver.Query(query, includeFileSize ? ItemColumns : DirectoryColumns, null, null, null, signal);
        if (cursor is null) return null;
        try
        {
            var size = includeFileSize ? cursor.GetColumnIndex("_size") : -1;
            while (cursor.MoveToNext())
            {
                token.ThrowIfCancellationRequested();
                var document = ReadDocument(cursor, size);
                if (document.Id.Length != 0) items.Add(document);
            }
        }
        finally { cursor.Close(); }
        return items;
    }

    internal static string? ReadSelectedName(ContentResolver resolver, Uri tree, string rootId, string id, CancellationToken token)
    {
        if (id != rootId && ReadChildren(resolver, tree, rootId, token)?.Any(child => child.IsFolder && child.Id == id) != true)
            return null;
        return ReadFolder(resolver, tree, id).Name;
    }

    private static Document ReadDocument(global::Android.Database.ICursor cursor, int sizeColumn = -1)
    {
        var id = cursor.GetString(0) ?? "";
        return new(id, cursor.GetString(1) ?? id, cursor.GetString(2), sizeColumn < 0 || cursor.IsNull(sizeColumn) ? null : cursor.GetLong(sizeColumn));
    }

    public Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<PickedFile>>(() =>
        {
            using var root = Uri.Parse(tree)!;
            var items = ReadChildren(resolver, root, id, cancellationToken, includeFileSize: true);
            return items is null ? Array.Empty<PickedFile>() : Array.AsReadOnly(items.Select(child => ToPickedFile(root, child)).ToArray());
        }, cancellationToken);

    private PickedFile ToPickedFile(Uri root, Document child)
    {
        using var document = DocumentsContract.BuildDocumentUriUsingTree(root, child.Id)!;
        var path = document.ToString()!;
        if (child.IsFolder)
            return new(path, child.Name, null, null, () => Task.FromResult<Stream?>(null), null,
                new PickedFileStorageAccess(new AndroidSafDirectory(resolver, tree, child.Id, rights)));

        return new(path, child.Name, child.Size, child.Mime, () => OpenRead(resolver, path),
            (rights & ActivityFlags.GrantWriteUriPermission) != 0
                ? (source, token) => Save(resolver, path, source, token) : null);
    }

    internal static Task<Stream?> OpenRead(ContentResolver resolver, string path)
    {
        try
        {
            using var uri = Uri.Parse(path)!;
            return Task.FromResult(resolver.OpenInputStream(uri));
        }
        catch { return Task.FromResult<Stream?>(null); }
    }

    internal static Task<PickedFileSaveStatus> Save(ContentResolver resolver, string path, Stream source, CancellationToken token)
        => PickedFileStorage.SaveStreamAsync(() =>
        {
            using var uri = Uri.Parse(path)!;
            return resolver.OpenOutputStream(uri, "wt");
        }, source, token);
}
