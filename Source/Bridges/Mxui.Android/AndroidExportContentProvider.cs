using System.IO;
using Android.Content;
using Android.Database;
using Android.OS;
using Android.Provider;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using NativeUri = Android.Net.Uri;

namespace MicroSugar.Mxui.Android;

/// <summary>Read-only opaque URI grants. Android checks caller URI permission;
/// no file paths or broad filesystem permissions are exposed.</summary>
[ContentProvider(new[] { "${applicationId}.mxui.transfer" }, Name = "com.microsugar.mxui.FileTransferProvider", Exported = false, GrantUriPermissions = true)]
public sealed class AndroidExportContentProvider : ContentProvider
{
    private static readonly ConcurrentDictionary<string, ExportedFile> Files = new();
    private static readonly ConditionalWeakTable<IReadOnlyList<ExportedFile>, Registration> Registrations = new();
    private sealed class Registration : IDisposable
    {
        internal readonly List<string> Tokens = new();
        private string? _copies;

        internal void Add(ExportedFile file, string privateRoot)
        {
            var token = Guid.NewGuid().ToString("N");
            using var source = new Java.IO.File(file.Path);
            var path = source.CanonicalPath;
            if (!path.StartsWith(privateRoot, StringComparison.Ordinal))
            {
                // Store an opaque copy. Never use a display name as part of a private path.
                _copies ??= Directory.CreateTempSubdirectory("mxui-transfer-").FullName;
                var copy = Path.Combine(_copies, token);
                File.Copy(path, copy);
                file = new ExportedFile(file.Name, copy, file.ContentType, new FileInfo(copy).Length);
            }
            Tokens.Add(token);
            Files[token] = file;
        }

        public void Dispose()
        {
            foreach (var token in Tokens) Files.TryRemove(token, out _);
            // Android may have purged the cache directory before the last batch reference is released.
            if (_copies is null || !Directory.Exists(_copies)) return;
            try { Directory.Delete(_copies, recursive: true); }
            catch (DirectoryNotFoundException) { } // Purged between the check and deletion.
        }
    }
    private static Registration Register(FileExportBatch batch)
    {
        var files = batch.Files; Registration registration;
        lock (Registrations)
        {
            if (!Registrations.TryGetValue(files, out registration!))
            {
                registration = new();
                try
                {
                    if (files.Any(file => file.IsDirectory))
                        throw new NotSupportedException("Android cannot publish directories.");
                    using var cache = AndroidContext.CurrentActivity?.CacheDir
                        ?? throw new InvalidOperationException("An app cache is required.");
                    using var root = cache.ParentFile ?? throw new InvalidOperationException("No app directory.");
                    var privateRoot = root.CanonicalPath + Path.DirectorySeparatorChar;
                    foreach (var file in files) registration.Add(file, privateRoot);
                    batch.OwnNativeLease(registration); Registrations.Add(files, registration);
                }
                catch { registration.Dispose(); throw; }
            }
        }
        return registration;
    }

    internal static ClipData CreateClip(FileExportBatch batch, DataTransferPackage? data = null, FileExportBatch? additional = null)
    {
        if (data?.ByteCount > 512 * 1024) throw new ArgumentException("Android transfer exceeds its Binder budget.", nameof(data));
        var activity = AndroidContext.CurrentActivity ?? throw new InvalidOperationException("An Activity is required.");
        IEnumerable<string> tokens = Register(batch).Tokens;
        IEnumerable<ExportedFile> files = batch.Files;
        if (additional != null)
        {
            tokens = tokens.Concat(Register(additional).Tokens);
            files = files.Concat(additional.Files);
        }
        var uris = new List<NativeUri>();
        try
        {
            foreach (var token in tokens) uris.Add(NativeUri.Parse("content://" + activity.PackageName + ".mxui.transfer/" + token)!);
            using var description = new ClipDescription("Mxui files", files.Select(file => file.ContentType ?? "application/octet-stream").Concat(data?.Formats ?? Array.Empty<string>()).Distinct().ToArray());
            using var intent = new Intent("com.microsugar.mxui.DATA_TRANSFER");
            foreach (var format in data?.Formats ?? Array.Empty<string>()) if (format is not (DataTransferPackage.Text or DataTransferPackage.Html)) intent.PutExtra(format, data!.GetBytes(format));
            using var text = new Java.Lang.String(data?.GetText() ?? string.Empty);
            using var first = new ClipData.Item(text, data?.GetText(DataTransferPackage.Html), intent, uris[0]); var clip = new ClipData(description, first);
            try
            {
                foreach (var uri in uris.Skip(1)) { using var item = new ClipData.Item(uri); clip.AddItem(item); } return clip;
            }
            catch { clip.Dispose(); throw; }
        }
        finally { foreach (var uri in uris) uri.Dispose(); }
    }
    private static ExportedFile Find(NativeUri? uri) => uri?.LastPathSegment is { } token && Files.TryGetValue(token, out var file) ? file : throw new Java.IO.FileNotFoundException("File publication expired.");
    public override bool OnCreate() => true;
    public override string? GetType(NativeUri uri) => Find(uri).ContentType ?? "application/octet-stream";
    public override ParcelFileDescriptor? OpenFile(NativeUri uri, string mode)
    {
        if (mode != "r") throw new Java.Lang.SecurityException("File publications are read-only.");
        using var file = new Java.IO.File(Find(uri).Path); return ParcelFileDescriptor.Open(file, ParcelFileMode.ReadOnly);
    }
    public override ICursor? Query(NativeUri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        var file = Find(uri); var columns = projection ?? new[] { IOpenableColumns.DisplayName, IOpenableColumns.Size };
        var cursor = new MatrixCursor(columns); var row = cursor.NewRow()!;
        foreach (var column in columns) row.Add(column == IOpenableColumns.DisplayName ? file.Name : column == IOpenableColumns.Size ? Java.Lang.Long.ValueOf(file.Length) : null);
        return cursor;
    }
    public override NativeUri? Insert(NativeUri uri, ContentValues? values) => throw new Java.Lang.SecurityException("Read-only provider.");
    public override int Update(NativeUri uri, ContentValues? values, string? selection, string[]? selectionArgs) => throw new Java.Lang.SecurityException("Read-only provider.");
    public override int Delete(NativeUri uri, string? selection, string[]? selectionArgs) => throw new Java.Lang.SecurityException("Read-only provider.");
}
