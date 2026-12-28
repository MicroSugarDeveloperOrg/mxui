using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MicroSugar.Mxui.Android;

[Flags]
internal enum SafRights
{
    None = 0,
    Read = 1,
    Write = 2,
}

internal interface ISafBookmarkStore
{
    SafBookmarkRegistry Read();
    void Write(SafBookmarkRegistry registry);
}

internal interface ISafPersistedPermissions
{
    SafRights Get(string uri);
    void Take(string uri, SafRights rights);
    void Release(string uri, SafRights rights);
}

internal sealed record SafDirectoryBookmark(
    [property: JsonPropertyName("treeUri")] string TreeUri,
    [property: JsonPropertyName("documentId")] string DocumentId,
    [property: JsonPropertyName("bookmarkId")] Guid BookmarkId)
{
    private const string Prefix = "v2:";

    internal string Encode() => Prefix + JsonSerializer.Serialize(this, SafBookmarkJsonContext.Default.SafDirectoryBookmark);

    internal static SafDirectoryBookmark? Decode(string data)
    {
        if (!data.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        try
        {
            var bookmark = JsonSerializer.Deserialize(data.AsSpan(Prefix.Length), SafBookmarkJsonContext.Default.SafDirectoryBookmark);
            return bookmark is not null && bookmark.BookmarkId != Guid.Empty &&
                IsTreeRoot(bookmark.TreeUri) && !string.IsNullOrEmpty(bookmark.DocumentId) ? bookmark : null;
        }
        catch (JsonException) { return null; }
    }

    internal static bool IsTreeRoot(string? value)
    {
        if (value is null || !value.StartsWith("content://", StringComparison.Ordinal) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "content" ||
            string.IsNullOrEmpty(uri.Authority) || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0)
            return false;

        // Check the raw path. Provider IDs can contain escaped slashes or dot segments.
        var pathStart = value.IndexOf('/', "content://".Length);
        return pathStart >= 0 && value.AsSpan(pathStart).StartsWith("/tree/", StringComparison.Ordinal) &&
            value.Length > pathStart + "/tree/".Length &&
            value.AsSpan(pathStart + "/tree/".Length).IndexOf('/') < 0;
    }
}

internal sealed class SafBookmarkRegistry
{
    [JsonRequired] public int Version { get; init; } = 1;
    [JsonRequired] public Dictionary<string, SafTreeRegistration> Trees { get; init; } = new(StringComparer.Ordinal);

    internal void Validate()
    {
        if (Version != 1 || Trees is null) throw new InvalidDataException("Invalid SAF bookmark registry.");
        foreach (var (uri, tree) in Trees)
            if (!SafDirectoryBookmark.IsTreeRoot(uri) || tree is null || !tree.IsValid ||
                (tree.PendingRevocation is { } pending && pending.TreeUri != uri))
                throw new InvalidDataException("Invalid SAF tree registration.");
    }
}

internal sealed class SafTreeRegistration
{
    [JsonRequired] public Dictionary<string, Guid> Bookmarks { get; init; } = new(StringComparer.Ordinal);
    [JsonRequired] public SafRights Owned { get; set; }
    [JsonRequired] public SafRights Borrowed { get; set; }
    [JsonRequired] public bool PendingAcquire { get; set; }
    [JsonRequired] public bool LegacyActive { get; set; }
    [JsonRequired] public bool LegacyRevoked { get; set; }
    [JsonRequired] public SafRights DeferredLegacyRelease { get; set; }
    [JsonRequired] public SafRights PendingRelease { get; set; }
    [JsonRequired] public SafDirectoryBookmark? PendingRevocation { get; set; }

    internal bool IsValid =>
        Bookmarks is not null && Bookmarks.All(pair => pair.Key.Length != 0 && pair.Value != Guid.Empty) &&
        Bookmarks.Values.Distinct().Count() == Bookmarks.Count &&
        ((Owned | Borrowed | DeferredLegacyRelease | PendingRelease) & ~(SafRights.Read | SafRights.Write)) == 0 &&
        (Owned & Borrowed) == 0 && !(LegacyActive && LegacyRevoked) &&
        (DeferredLegacyRelease == 0 || LegacyRevoked) &&
        (PendingRelease == 0 || (Bookmarks.Count == 0 && !LegacyActive && !PendingAcquire)) &&
        (PendingRevocation is null || (PendingRelease != 0 && PendingRevocation.BookmarkId != Guid.Empty &&
            !string.IsNullOrEmpty(PendingRevocation.DocumentId)));

    internal bool HasReferences => LegacyActive || Bookmarks.Count != 0;
    internal bool Matches(SafDirectoryBookmark bookmark) =>
        Bookmarks.TryGetValue(bookmark.DocumentId, out var id) && id == bookmark.BookmarkId;
}

[JsonSerializable(typeof(SafBookmarkRegistry))]
[JsonSerializable(typeof(SafDirectoryBookmark))]
internal sealed partial class SafBookmarkJsonContext : JsonSerializerContext;

// One gate per application registry, also shared by the legacy provider and import entry points.
internal sealed class AndroidSafDirectoryBookmarks(ISafBookmarkStore store, ISafPersistedPermissions permissions)
{
    private readonly object _gate = new();

    internal SafDirectoryBookmark? Persist(string uri, string documentId, bool mayTakeRead)
    {
        lock (_gate)
        {
            var registry = Read();
            var tree = GetOrAdd(registry, uri);
            var actual = Recover(registry, uri, tree);
            if ((actual & SafRights.Read) == 0 && !mayTakeRead) return null;
            if (tree.Bookmarks.TryGetValue(documentId, out var current) && (actual & SafRights.Read) != 0)
                return new(uri, documentId, current);

            if ((actual & SafRights.Read) == 0)
                actual = Take(registry, uri, tree, actual, SafRights.Read);
            if ((actual & SafRights.Read) == 0) return null;

            var id = current == Guid.Empty ? Guid.NewGuid() : current;
            tree.Bookmarks[documentId] = id;
            store.Write(registry);
            return new(uri, documentId, id);
        }
    }

    internal SafRights Restore(SafDirectoryBookmark bookmark)
    {
        lock (_gate)
        {
            var registry = Read();
            if (!registry.Trees.TryGetValue(bookmark.TreeUri, out var tree) || !tree.Matches(bookmark))
                return SafRights.None;
            return Recover(registry, bookmark.TreeUri, tree);
        }
    }

    internal bool Revoke(SafDirectoryBookmark bookmark)
    {
        lock (_gate)
        {
            var registry = Read();
            var uri = bookmark.TreeUri;
            if (!registry.Trees.TryGetValue(uri, out var tree)) return false;
            if (tree.PendingRevocation == bookmark)
            {
                Recover(registry, uri, tree);
                return true;
            }
            if (!tree.Matches(bookmark)) return false;

            var actual = Recover(registry, uri, tree);
            tree.Bookmarks.Remove(bookmark.DocumentId);
            if (!tree.HasReferences)
                PrepareRelease(tree, actual, tree.Owned | tree.DeferredLegacyRelease, bookmark);
            store.Write(registry);
            CompleteRelease(registry, uri, tree, actual);
            return true;
        }
    }

    internal bool PersistLegacy(string uri, SafRights available)
    {
        lock (_gate)
        {
            if (!SafDirectoryBookmark.IsTreeRoot(uri))
            {
                permissions.Take(uri, available);
                return true;
            }

            var registry = Read();
            var tree = GetOrAdd(registry, uri);
            var actual = Recover(registry, uri, tree);
            var missing = available & ~actual;
            if (missing != 0) actual = Take(registry, uri, tree, actual, missing, ownsNewRights: false);
            if ((actual & SafRights.Read) == 0) return false;

            tree.LegacyActive = true;
            tree.LegacyRevoked = false;
            tree.DeferredLegacyRelease = SafRights.None;
            store.Write(registry);
            return true;
        }
    }

    internal SafRights RestoreLegacy(string uri)
    {
        lock (_gate)
        {
            if (!SafDirectoryBookmark.IsTreeRoot(uri)) return permissions.Get(uri);
            var registry = Read();
            if (!registry.Trees.TryGetValue(uri, out var tree)) return permissions.Get(uri);
            if (tree.LegacyRevoked) return SafRights.None;
            return Recover(registry, uri, tree);
        }
    }

    internal bool RevokeLegacy(string uri)
    {
        lock (_gate)
        {
            if (!SafDirectoryBookmark.IsTreeRoot(uri))
            {
                var read = permissions.Get(uri) & SafRights.Read;
                if (read != 0) permissions.Release(uri, read);
                return true;
            }

            var registry = Read();
            var tree = GetOrAdd(registry, uri);
            var actual = Recover(registry, uri, tree);
            if (tree.LegacyRevoked) return true;

            tree.LegacyActive = false;
            tree.LegacyRevoked = true;
            // Older versions released only the persisted read bit for v1.
            tree.DeferredLegacyRelease = actual & SafRights.Read;
            if (!tree.HasReferences)
                PrepareRelease(tree, actual, tree.DeferredLegacyRelease);
            store.Write(registry);
            CompleteRelease(registry, uri, tree, actual);
            return true;
        }
    }

    private SafBookmarkRegistry Read()
    {
        var registry = store.Read();
        registry.Validate();
        return registry;
    }

    private static SafTreeRegistration GetOrAdd(SafBookmarkRegistry registry, string uri)
    {
        if (!registry.Trees.TryGetValue(uri, out var tree))
            registry.Trees.Add(uri, tree = new());
        return tree;
    }

    private SafRights Recover(SafBookmarkRegistry registry, string uri, SafTreeRegistration tree)
    {
        var actual = permissions.Get(uri);
        if (tree.PendingRelease != 0) return CompleteRelease(registry, uri, tree, actual);

        var owned = tree.Owned & actual;
        var borrowed = actual & ~owned;
        if (tree.PendingAcquire || tree.Owned != owned || tree.Borrowed != borrowed)
        {
            // After an interrupted take, newly observed bits have uncertain ownership.
            tree.PendingAcquire = false;
            tree.Owned = owned;
            tree.Borrowed = borrowed;
            store.Write(registry);
        }
        return actual;
    }

    private SafRights Take(SafBookmarkRegistry registry, string uri, SafTreeRegistration tree, SafRights previous, SafRights requested, bool ownsNewRights = true)
    {
        tree.PendingAcquire = true;
        store.Write(registry);
        permissions.Take(uri, requested);
        var actual = permissions.Get(uri);
        if (ownsNewRights) tree.Owned |= actual & requested & ~previous;
        tree.Owned &= actual;
        tree.Borrowed = actual & ~tree.Owned;
        tree.PendingAcquire = false;
        return actual;
    }

    private static void PrepareRelease(SafTreeRegistration tree, SafRights actual, SafRights rights, SafDirectoryBookmark? bookmark = null)
    {
        tree.DeferredLegacyRelease = SafRights.None;
        tree.PendingRelease = actual & rights;
        tree.PendingRevocation = tree.PendingRelease == 0 ? null : bookmark;
    }

    private SafRights CompleteRelease(SafBookmarkRegistry registry, string uri, SafTreeRegistration tree, SafRights actual)
    {
        if (tree.PendingRelease == 0) return actual;
        var remaining = actual & tree.PendingRelease;
        if (remaining != 0)
        {
            permissions.Release(uri, remaining);
            actual = permissions.Get(uri);
            if ((actual & tree.PendingRelease) != 0)
                throw new IOException("Android retained a released SAF permission.");
        }

        tree.Owned &= actual;
        tree.Borrowed = actual & ~tree.Owned;
        tree.PendingRelease = SafRights.None;
        tree.PendingRevocation = null;
        store.Write(registry);
        return actual;
    }
}
