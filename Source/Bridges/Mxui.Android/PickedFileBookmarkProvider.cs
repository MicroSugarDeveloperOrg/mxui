using Android.App;
using Android.Content;
using Android.Provider;
using System.IO;
using Uri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

public sealed class PickedFileBookmarkProvider : IPickedFileBookmarkProvider, IPickedFileBookmarkRevoker
{
    private const string SafProviderId = "Mxui.Android.SAF.v1";
    private const ActivityFlags AccessMask = ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission;
    private static readonly Lazy<AndroidSafDirectoryBookmarks> Bookmarks = new(AndroidSafBookmarkStore.Create);

    public string ProviderId => SafProviderId;

    public Task<bool> RevokeAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark is null || bookmark.ProviderId != ProviderId || cancellationToken.IsCancellationRequested)
            return Task.FromResult(false);

        return Task.Run(() =>
        {
            if (cancellationToken.IsCancellationRequested) return false;
            try
            {
                if (SafDirectoryBookmark.Decode(bookmark.Data) is { } directory)
                    return Bookmarks.Value.Revoke(directory);
                return IsContentUri(bookmark.Data) && Bookmarks.Value.RevokeLegacy(bookmark.Data);
            }
            catch (Exception error)
            {
                ReportFailure("Revoke bookmark", error);
                return false;
            }
        });
    }

    public Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        if (bookmark.ProviderId != ProviderId || cancellationToken.IsCancellationRequested)
            return Task.FromResult<PickedFile?>(null);

        return Task.Run<PickedFile?>(() =>
        {
            if (cancellationToken.IsCancellationRequested) return null;
            try
            {
                var resolver = Application.Context.ContentResolver;
                if (resolver is null) return null;
                if (SafDirectoryBookmark.Decode(bookmark.Data) is { } saved)
                {
                    var rights = (ActivityFlags)Bookmarks.Value.Restore(saved);
                    if ((rights & ActivityFlags.GrantReadUriPermission) == 0) return null;

                    using var tree = Uri.Parse(saved.TreeUri)!;
                    var rootId = DocumentsContract.GetTreeDocumentId(tree)!;
                    var name = AndroidSafDirectory.ReadSelectedName(resolver, tree, rootId, saved.DocumentId, cancellationToken);
                    return name is null ? null : CreateSelectedDirectory(resolver, saved.TreeUri, saved.DocumentId, name, rights, mayTakeRead: false, hasPersistedRead: true);
                }

                if (!IsContentUri(bookmark.Data)) return null;
                var legacyRights = (ActivityFlags)Bookmarks.Value.RestoreLegacy(bookmark.Data);
                if ((legacyRights & ActivityFlags.GrantReadUriPermission) == 0) return null;
                using var uri = Uri.Parse(bookmark.Data)!;
                var directory = DocumentsContract.IsTreeUri(uri);
                var id = directory ? DocumentsContract.GetTreeDocumentId(uri) : null;
                return new PickedFile(bookmark.Data, uri.LastPathSegment ?? "", null,
                    directory ? null : resolver.GetType(uri),
                    () => directory ? Task.FromResult<Stream?>(null) : AndroidSafDirectory.OpenRead(resolver, bookmark.Data),
                    !directory && (legacyRights & ActivityFlags.GrantWriteUriPermission) != 0
                        ? (source, token) => AndroidSafDirectory.Save(resolver, bookmark.Data, source, token) : null,
                    CreateAccess(resolver, bookmark.Data, id, legacyRights | ActivityFlags.GrantPersistableUriPermission));
            }
            catch (Exception error)
            {
                ReportFailure("Restore bookmark", error);
                return null;
            }
        });
    }

    internal static ActivityFlags GetPersistedRights(ContentResolver resolver, string uri)
        => (ActivityFlags)new AndroidSafBookmarkStore.SafPersistedPermissions(resolver).Get(uri);

    internal static PickedFile CreateSelectedDirectory(ContentResolver resolver, string tree, string id, string name,
        ActivityFlags flags, bool mayTakeRead, bool hasPersistedRead)
    {
        using var root = Uri.Parse(tree)!;
        using var document = DocumentsContract.BuildDocumentUriUsingTree(root, id)!;
        var rights = flags & AccessMask;
        return new PickedFile(document.ToString(), name, null, null, () => Task.FromResult<Stream?>(null), null,
            new PickedFileStorageAccess(new AndroidSafDirectory(resolver, tree, id, rights),
                (mayTakeRead || hasPersistedRead)
                    ? token => PersistAsync(() => Bookmarks.Value.Persist(tree, id, mayTakeRead)?.Encode(), token)
                    : null));
    }

    internal static PickedFileStorageAccess CreateAccess(ContentResolver resolver, Uri uri, bool directory, ActivityFlags flags)
        => CreateAccess(resolver, uri.ToString()!, directory ? DocumentsContract.GetTreeDocumentId(uri) : null, flags);

    private static PickedFileStorageAccess CreateAccess(ContentResolver resolver, string uri, string? id, ActivityFlags flags)
        => new(id is null ? null : new AndroidSafDirectory(resolver, uri, id, flags & AccessMask),
            (flags & ActivityFlags.GrantPersistableUriPermission) != 0
                ? token => PersistLegacyAsync(uri, flags & AccessMask, token)
                : null);

    internal static Task<PickedFileBookmark?> PersistLegacyAsync(string uri, ActivityFlags rights, CancellationToken cancellationToken)
        => PersistAsync(() => Bookmarks.Value.PersistLegacy(uri, (SafRights)rights) ? uri : null, cancellationToken);

    private static Task<PickedFileBookmark?> PersistAsync(Func<string?> persist, CancellationToken cancellationToken)
        => Task.Run<PickedFileBookmark?>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return persist() is { } data ? new(SafProviderId, data) : null;
            }
            catch (Exception error)
            {
                ReportFailure("Persist bookmark", error);
                return null;
            }
        }, cancellationToken);

    private static bool IsContentUri(string data) =>
        data.StartsWith("content://", StringComparison.Ordinal) &&
        System.Uri.TryCreate(data, UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Authority);

    internal static void ReportFailure(string operation, Exception error)
        => global::Android.Util.Log.Warn("Mxui.FileDialog", $"{operation} failed ({error.GetType().Name}).");
}
