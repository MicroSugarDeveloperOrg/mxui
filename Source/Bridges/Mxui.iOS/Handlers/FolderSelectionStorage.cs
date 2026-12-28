using System.IO;
using System.Runtime.ExceptionServices;
using Foundation;

namespace MicroSugar.Mxui.iOS;

internal static class FolderSelectionStorage
{
    internal static Task<IReadOnlyList<string>> GetChildNamesAsync(NSUrl parent) =>
        Task.Run(() => ReadDirectory<IReadOnlyList<string>>(parent, urls => urls
            .Where(IsDirectDirectory)
            .Select(url => url.LastPathComponent ?? string.Empty)
            .Where(name => name.Length > 0)
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(name => name, StringComparer.Ordinal)
            .ToArray()));

    internal static Task<IReadOnlyList<PickedFile>> RetainChildrenAsync(NSUrl parent, IReadOnlyList<string> names) =>
        Task.Run(() => ReadDirectory<IReadOnlyList<PickedFile>>(parent, urls =>
        {
            var directories = urls.Where(IsDirectDirectory).Where(url => !string.IsNullOrEmpty(url.LastPathComponent))
                .ToDictionary(url => url.LastPathComponent!, StringComparer.Ordinal);
            var children = new List<PickedFile>(names.Count);
            var provider = new PickedFileBookmarkProvider();
            foreach (var name in names)
            {
                if (!directories.TryGetValue(name, out var child))
                    throw new IOException("The selected folder is no longer available.");

                var access = PickedFileBookmarkProvider.CreateAccess(child, directory: true, writable: false);
                var bookmark = access.PersistAsync().GetAwaiter().GetResult()
                    ?? throw new IOException("The provider could not retain access to the selected folder.");
                var picked = provider.RestoreAsync(bookmark).GetAwaiter().GetResult()
                    ?? throw new IOException("The provider could not restore access to the selected folder.");
                children.Add(picked);
            }

            return children.AsReadOnly();
        }));

    private static bool IsDirectDirectory(NSUrl url) =>
        url.TryGetResource(NSUrl.IsDirectoryKey, out var directory) && directory is NSNumber { BoolValue: true } &&
        url.TryGetResource(NSUrl.IsSymbolicLinkKey, out var link) && link is NSNumber { BoolValue: false } &&
        url.TryGetResource(NSUrl.IsPackageKey, out var package) && package is NSNumber { BoolValue: false };

    private static T ReadDirectory<T>(NSUrl parent, Func<NSUrl[], T> read) where T : class
    {
        var started = parent.StartAccessingSecurityScopedResource();
        try
        {
            using var coordinator = new NSFileCoordinator();
            T? result = null;
            Exception? failure = null;
            coordinator.CoordinateRead(parent, NSFileCoordinatorReadingOptions.WithoutChanges, out var error, coordinated =>
            {
                try
                {
                    // Enumerate from the provider URL to retain the descendants' inherited security scope.
                    using var keys = NSArray.FromNSObjects(NSUrl.IsDirectoryKey, NSUrl.IsSymbolicLinkKey, NSUrl.IsPackageKey);
                    var urls = NSFileManager.DefaultManager.GetDirectoryContent(
                        coordinated, keys, NSDirectoryEnumerationOptions.SkipsHiddenFiles, out var readError);
                    using (readError)
                    {
                        if (urls is null) throw new IOException(readError?.LocalizedDescription ?? "The selected folder could not be listed.");
                        try { result = read(urls); }
                        finally { foreach (var url in urls) url.Dispose(); }
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });
            using (error)
            {
                if (failure is not null) ExceptionDispatchInfo.Throw(failure);
                return result ?? throw new IOException(error?.LocalizedDescription ?? "The selected folder could not be read.");
            }
        }
        finally
        {
            if (started) parent.StopAccessingSecurityScopedResource();
        }
    }
}
