using Android.Content;
using Android.Views;
using System.IO;
using NativeUri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

internal static class AndroidFileImports
{
    internal static FileImportBatch Read(ClipData? clip, ContentResolver resolver, FileImportLease? grant = null)
    {
        var files = new List<ImportedFile>();
        try
        {
            if (clip?.ItemCount > TransferUriList.MaximumItems) throw new FormatException("Too many imported files.");
            for (var i = 0; i < (clip?.ItemCount ?? 0); i++)
            {
                var value = clip!.GetItemAt(i)?.Uri?.ToString(); if (value is null) continue;
                if (!System.Uri.TryCreate(value, UriKind.Absolute, out var uri)) continue;
                if (uri.Scheme != "content") { files.Add(FileImportBatch.FromUri(uri)); continue; }
                var native = NativeUri.Parse(value)!;
                var retained = grant?.Retain();
                var lease = new FileImportLease(() => { try { native.Dispose(); } finally { retained?.Dispose(); } });
                try
                {
                    var name = AndroidContentMetadata.ReadDisplayName(resolver, native);
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 4096)
                        name = native.LastPathSegment ?? value;
                    files.Add(new(name, uri,
                        openReadAsync: token => Task.Run<Stream?>(() =>
                        {
                            token.ThrowIfCancellationRequested();
                            try
                            {
                                try { return resolver.OpenInputStream(native); }
                                catch (Java.IO.FileNotFoundException)
                                {
                                    // SAF virtual documents may only expose a typed
                                    // representation, never a directly openable path.
                                    var type = resolver.GetStreamTypes(native, "*/*")?.FirstOrDefault();
                                    if (type is null) throw;
                                    var descriptor = resolver.OpenTypedAssetFileDescriptor(native, type, null);
                                    if (descriptor is null) return null;
                                    try
                                    {
                                        var stream = descriptor.CreateInputStream();
                                        if (stream is null) { descriptor.Dispose(); return null; }
                                        return new ImportReadStream(stream, long.MaxValue, new FileImportLease(descriptor.Dispose));
                                    }
                                    catch { descriptor.Dispose(); throw; }
                                }
                            }
                            catch (Java.Lang.SecurityException error) { throw new UnauthorizedAccessException("Content URI read permission is unavailable.", error); }
                            catch (Java.IO.FileNotFoundException error) { throw new FileNotFoundException("Content URI or its typed representation is unavailable.", error); }
                        }, token),
                        persistReadAccessAsync: token =>
                            PickedFileBookmarkProvider.PersistLegacyAsync(value, ActivityFlags.GrantReadUriPermission, token), lease: lease));
                }
                catch { lease.Dispose(); throw; }
            }
            var data = AndroidClipboardPlatform.ReadClipData(clip, new[] { TransferUriList.Format });
            foreach (var uri in TransferUriList.Parse(data?.GetText(TransferUriList.Format)))
                if (!files.Any(file => file.Uri == uri)) files.Add(FileImportBatch.FromUri(uri));
            return new(files);
        }
        finally { foreach (var file in files) file.Dispose(); }
    }
    internal static FileImportLease? RequestDropGrant(DragEvent args)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(24)) return null;
        var permission = AndroidContext.CurrentActivity?.RequestDragAndDropPermissions(args);
        return permission is null ? null : new FileImportLease(() => { try { permission.Release(); } finally { permission.Dispose(); } });
    }
}
