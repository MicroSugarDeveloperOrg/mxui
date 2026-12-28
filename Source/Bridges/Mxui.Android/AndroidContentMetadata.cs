using Android.Content;
using Android.Provider;
using NativeUri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

internal static class AndroidContentMetadata
{
    internal static string? ReadDisplayName(ContentResolver? resolver, NativeUri uri)
        => QueryString(resolver, uri, IOpenableColumns.DisplayName);

    internal static string? QueryString(ContentResolver? resolver, NativeUri uri, string column)
    {
        if (resolver is null) return null;

        try
        {
            using var cursor = resolver.Query(uri, [column], null, null, null);
            if (cursor is null) return null;

            try
            {
                if (!cursor.MoveToFirst()) return null;

                var index = cursor.GetColumnIndex(column);
                return index < 0 || cursor.IsNull(index) ? null : cursor.GetString(index);
            }
            finally
            {
                cursor.Close();
            }
        }
        catch (Exception)
        {
            // Some providers grant stream access without offering metadata.
            return null;
        }
    }
}
