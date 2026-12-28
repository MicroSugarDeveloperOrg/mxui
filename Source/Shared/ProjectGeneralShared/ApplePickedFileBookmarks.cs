using Foundation;
using System.IO;
#if IOS
namespace MicroSugar.Mxui.iOS;
#else
namespace MicroSugar.Mxui.macOS;
#endif

public sealed class PickedFileBookmarkProvider : IPickedFileBookmarkProvider
{
#if IOS
    public string ProviderId => "Mxui.iOS.Bookmark.v1";
#else
    public string ProviderId => "Mxui.macOS.Bookmark.v1";
#endif
    internal static PickedFileStorageAccess CreateAccess(NSUrl url, bool directory, bool writable)
        => new(directory ? new Folder(url, url.Path!) : null, token =>
        {
            token.ThrowIfCancellationRequested(); var started = url.StartAccessingSecurityScopedResource();
            try
            {
#if IOS
                var options = NSUrlBookmarkCreationOptions.MinimalBookmark;
#else
                var options = NSUrlBookmarkCreationOptions.WithSecurityScope | (writable || directory ? 0 : NSUrlBookmarkCreationOptions.SecurityScopeAllowOnlyReadAccess);
#endif
                using var data = url.CreateBookmarkData(options, null, null, out var error);
                using (error) return Task.FromResult<PickedFileBookmark?>(data is null || error is not null ? null :
                    new(new PickedFileBookmarkProvider().ProviderId, (directory ? "D" : "F") + (writable ? "W" : "R") + Convert.ToBase64String(data.ToArray())));
            }
            finally { if (started) url.StopAccessingSecurityScopedResource(); }
        });
    public Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark is null) throw new ArgumentNullException(nameof(bookmark));
        try
        {
            if (bookmark.ProviderId != ProviderId || cancellationToken.IsCancellationRequested || bookmark.Data.Length < 3 || bookmark.Data.Length > 1048576 ||
                bookmark.Data[0] is not ('D' or 'F') || bookmark.Data[1] is not ('W' or 'R')) return Task.FromResult<PickedFile?>(null);
            using var data = NSData.FromArray(Convert.FromBase64String(bookmark.Data.Substring(2)));
#if IOS
            var options = NSUrlBookmarkResolutionOptions.WithoutUI;
#else
            var options = NSUrlBookmarkResolutionOptions.WithSecurityScope | NSUrlBookmarkResolutionOptions.WithoutUI;
#endif
            using var url = NSUrl.FromBookmarkData(data, options, null, out var stale, out var error);
            using (error)
            {
                // Stale tokens need an explicit fresh pick; never silently claim their authority is current.
                if (url is null || error is not null || stale || url.Path is null) return Task.FromResult<PickedFile?>(null);
                var directory = bookmark.Data[0] == 'D'; var writable = bookmark.Data[1] == 'W'; var path = url.Path;
                NSUrl? Resolve()
                {
                    using var bytes = NSData.FromArray(Convert.FromBase64String(bookmark.Data.Substring(2)));
                    var resolved = NSUrl.FromBookmarkData(bytes, options, null, out var outdated, out var failure);
                    using (failure) { if (!outdated && failure is null) return resolved; resolved?.Dispose(); return null; }
                }
                Task<Stream?> Read()
                {
                    var resolved = Resolve(); if (resolved is null || directory) { resolved?.Dispose(); return Task.FromResult<Stream?>(null); }
                    var started = resolved.StartAccessingSecurityScopedResource();
                    try { return Task.FromResult<Stream?>(new SecurityScopedStream(File.OpenRead(resolved.Path ?? throw new IOException("The resource has no local path.")), () => { try { if (started) resolved.StopAccessingSecurityScopedResource(); } finally { resolved.Dispose(); } })); }
                    catch { if (started) resolved.StopAccessingSecurityScopedResource(); resolved.Dispose(); return Task.FromResult<Stream?>(null); }
                }
                async Task<PickedFileSaveStatus> Save(Stream source, CancellationToken token)
                { using var resolved = Resolve() ?? throw new IOException("The bookmark could not be resolved."); return await PickedFileAppleStorage.SaveAsync(resolved, source, token); }
                var access = new PickedFileStorageAccess(directory ? new ResolvedFolder(Resolve, path) : null, token => Task.FromResult<PickedFileBookmark?>(token.IsCancellationRequested ? null : bookmark));
                return Task.FromResult<PickedFile?>(new(path, System.IO.Path.GetFileName(path), null, null, Read, writable && !directory ? Save : null, access));
            }
        }
        catch { return Task.FromResult<PickedFile?>(null); }
    }
    sealed class ResolvedFolder(Func<NSUrl?> resolve, string path) : IPickedDirectory
    {
        public async Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default)
        { using var url = resolve() ?? throw new IOException("The directory bookmark could not be resolved."); return await new Folder(url, url.Path ?? path).GetItemsAsync(cancellationToken); }
    }
    sealed class Folder(NSUrl scope, string path) : IPickedDirectory
    {
        public Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default)
            => Task.Run<IReadOnlyList<PickedFile>>(() =>
            {
                cancellationToken.ThrowIfCancellationRequested(); var started = scope.StartAccessingSecurityScopedResource();
                try
                {
                    var result = new List<PickedFile>();
                    foreach (var child in Directory.EnumerateFileSystemEntries(path))
                    {
                        cancellationToken.ThrowIfCancellationRequested(); using var childUrl = NSUrl.FromFilename(child);
                        // Each child gets its own persisted authority while its parent grant is active; no live parent scope escapes.
                        var directory = Directory.Exists(child); var access = CreateAccess(childUrl, directory, !directory);
                        var bookmark = access.PersistAsync(cancellationToken).GetAwaiter().GetResult();
                        if (bookmark is null) throw new IOException("The provider could not retain access to a directory entry.");
                        var item = new PickedFileBookmarkProvider().RestoreAsync(bookmark, cancellationToken).GetAwaiter().GetResult();
                        result.Add(item ?? throw new IOException("The provider could not restore a directory entry."));
                    }
                    return result.AsReadOnly();
                }
                finally { if (started) scope.StopAccessingSecurityScopedResource(); }
            }, cancellationToken);
    }
}
