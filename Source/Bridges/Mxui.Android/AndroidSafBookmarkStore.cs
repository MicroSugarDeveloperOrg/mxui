using Android.App;
using Android.Content;
using System.IO;
using Uri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

internal static class AndroidSafBookmarkStore
{
    internal static AndroidSafDirectoryBookmarks Create()
    {
        var context = Application.Context;
        var path = context.NoBackupFilesDir?.AbsolutePath ?? throw new IOException("SAF bookmark storage is unavailable.");
        var resolver = context.ContentResolver ?? throw new IOException("SAF content resolver is unavailable.");
        return new(new SafBookmarkFile(Path.Combine(path, "mxui-saf-bookmarks.json")), new SafPersistedPermissions(resolver));
    }

    internal sealed class SafPersistedPermissions(ContentResolver resolver) : ISafPersistedPermissions
    {
        public SafRights Get(string uri)
        {
            var rights = SafRights.None;
            if (resolver.PersistedUriPermissions is not { } grants) return rights;
            foreach (var grant in grants)
            {
                using (grant)
                using (var grantedUri = grant.Uri)
                {
                    if (grantedUri?.ToString() != uri) continue;
                    if (grant.IsReadPermission) rights |= SafRights.Read;
                    if (grant.IsWritePermission) rights |= SafRights.Write;
                }
            }
            return rights;
        }

        public void Take(string uri, SafRights rights)
        {
            using var parsed = Uri.Parse(uri)!;
            resolver.TakePersistableUriPermission(parsed, (ActivityFlags)rights);
        }

        public void Release(string uri, SafRights rights)
        {
            using var parsed = Uri.Parse(uri)!;
            resolver.ReleasePersistableUriPermission(parsed, (ActivityFlags)rights);
        }
    }
}
