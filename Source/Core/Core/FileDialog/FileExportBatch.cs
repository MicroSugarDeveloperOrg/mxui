using System.IO;

namespace MicroSugar.Mxui;

/// <summary>Files for native publication. <see cref="CreateAsync(IEnumerable{ImportedFile}, long, CancellationToken)"/> owns bounded
/// copies; <see cref="FromPaths"/> refers to existing files and folders. Publishing never deletes or changes the source.
/// Keep a lease while a consumer may read.</summary>
public sealed class FileExportBatch : IDisposable
{
    private sealed class Storage(string? directory, IReadOnlyList<ExportedFile> files)
    {
        // Null when the files belong to someone else and must not be deleted.
        internal readonly string? Directory = directory;
        internal readonly IReadOnlyList<ExportedFile> Files = files;
        internal int References = 1;
        internal readonly List<IDisposable> NativeLeases = new();
    }
    private readonly Storage _storage;
    private bool _disposed;
    public IReadOnlyList<ExportedFile> Files { get { lock (_storage) { Check(); return _storage.Files; } } }
    private FileExportBatch(Storage storage) => _storage = storage;
    public FileExportBatch Retain()
    { lock (_storage) { Check(); _storage.References++; return new(_storage); } }
    private void Check() { if (_disposed) throw new ObjectDisposedException(nameof(FileExportBatch)); }
    /// <summary>Platform adapters attach provider registrations to the shared snapshot lifetime.</summary>
    public void OwnNativeLease(IDisposable lease)
    { if (lease is null) throw new ArgumentNullException(nameof(lease)); lock (_storage) { Check(); _storage.NativeLeases.Add(lease); } }
    public DataTransferPackage GetUriData() => DataTransferPackage.Empty.WithUris(Files.Select(file => new Uri(file.Path)));
    /// <summary>Publishes existing files and folders by path, without copying or deleting them. The receiver reads them
    /// later, so it finds nothing if they have been moved or deleted by then. Android and iOS cannot publish folders.</summary>
    /// <param name="paths">1 to 128 distinct absolute paths that exist.</param>
    /// <exception cref="ArgumentException">A path is empty, relative or repeated, or there are too many.</exception>
    /// <exception cref="FileNotFoundException">A path does not exist or cannot be accessed.</exception>
    public static FileExportBatch FromPaths(IEnumerable<string> paths)
    {
        if (paths is null) throw new ArgumentNullException(nameof(paths));
        var windows = System.IO.Path.DirectorySeparatorChar == '\\';
        var unique = new HashSet<string>(windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var output = new List<ExportedFile>();
        foreach (var path in paths)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A path is empty.", nameof(paths));
            if (!IsFullyQualified(path, windows)) throw new ArgumentException($"The path is not absolute: {path}", nameof(paths));
            var full = System.IO.Path.GetFullPath(path);
            var name = System.IO.Path.GetFileName(full);
            if (name.Length == 0)
            {
                // A trailing separator is part of a root such as C:\ or /, but not of a folder name.
                var root = System.IO.Path.GetPathRoot(full);
                if (full.Length > (root?.Length ?? 0)) full = full.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
                name = System.IO.Path.GetFileName(full);
                if (name.Length == 0) name = full;
            }
            if (!unique.Add(full)) throw new ArgumentException($"The path is repeated: {path}", nameof(paths));
            if (output.Count == TransferUriList.MaximumItems)
                throw new ArgumentException($"A publication cannot contain more than {TransferUriList.MaximumItems} files.", nameof(paths));
            if (Directory.Exists(full)) { output.Add(new(name, full, null, 0, isDirectory: true)); continue; }
            var info = new FileInfo(full);
            if (!info.Exists) throw new FileNotFoundException($"The path does not exist: {path}", path);
            output.Add(new(name, full, FileTypeFilter.TryGetMimeType(info.Extension.ToLowerInvariant(), out var type) ? type : null, info.Length));
        }
        if (output.Count == 0) throw new ArgumentException("A file publication cannot be empty.", nameof(paths));
        return new(new Storage(null, output.AsReadOnly()));
    }
    // Path.IsPathFullyQualified is not part of .NET Standard 2.0. "C:name" and "\name" depend on the current drive.
    private static bool IsFullyQualified(string path, bool windows)
    {
        static bool Separator(char c) => c is '\\' or '/';
        if (!windows) return path[0] == '/';
        return path.Length >= 2 && Separator(path[0]) && Separator(path[1]) ||
            path.Length >= 3 && path[1] == ':' && Separator(path[2]) && path[0] is >= 'a' and <= 'z' or >= 'A' and <= 'Z';
    }
    /// <summary>Copies the files into a temporary folder that is deleted with the last lease. Use it for content that is not
    /// already on disk; <see cref="FromPaths"/> publishes existing files. Each file is limited to 64 MiB; pass a
    /// <see cref="FileImportService"/> to change that limit or to authorize reads.</summary>
    public static Task<FileExportBatch> CreateAsync(IEnumerable<ImportedFile> files, long maximumTotalBytes = 268435456,
        CancellationToken cancellationToken = default) => CreateAsync(new FileImportService(), files, maximumTotalBytes, cancellationToken);
    /// <summary>Materializes outside native drag callbacks. All readers pass through
    /// the application's authorization and per-file budget. Partial staging is deleted.</summary>
    public static async Task<FileExportBatch> CreateAsync(FileImportService imports, IEnumerable<ImportedFile> files,
        long maximumTotalBytes = 268435456, CancellationToken cancellationToken = default)
    {
        if (imports is null) throw new ArgumentNullException(nameof(imports));
        if (maximumTotalBytes < 0) throw new ArgumentOutOfRangeException(nameof(maximumTotalBytes));
        using var input = new FileImportBatch(files);
        if (input.Files.Count == 0) throw new ArgumentException("A file publication cannot be empty.", nameof(files));
        var directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxui-transfer-" + Guid.NewGuid().ToString("N"));
        var output = new List<ExportedFile>(); long remaining = maximumTotalBytes;
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var file in input.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = SafeName(file.Name);
                var folder = System.IO.Path.Combine(directory, output.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Directory.CreateDirectory(folder); var path = System.IO.Path.Combine(folder, name);
                using var read = await imports.OpenReadAsync(file, cancellationToken);
                if (read.Stream is null) throw new FileExportException(read.Status);
                using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                using (var bounded = new ImportReadStream(read.Stream, remaining))
                { await bounded.CopyToAsync(destination, 65536, cancellationToken); remaining -= destination.Length; }
                output.Add(new(name, path, file.ContentType, new FileInfo(path).Length));
            }
            cancellationToken.ThrowIfCancellationRequested();
            return new(new Storage(directory, output.AsReadOnly()));
        }
        catch { Delete(directory); throw; }
    }
    internal static string SafeName(string name)
    {
        // A display name is never allowed to choose the destination directory.
        var value = name.Replace('\\', '/'); value = value.Substring(value.LastIndexOf('/') + 1);
        var invalid = System.IO.Path.GetInvalidFileNameChars();
        value = new string(value.Select(c => char.IsControl(c) || invalid.Contains(c) || ":*?\"<>|".Contains(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (value.Length == 0) value = "file";
        if (value.Length > 120) value = value.Substring(0, char.IsHighSurrogate(value[119]) ? 119 : 120);
        var stem = value.Split('.')[0];
        if (new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }.Contains(stem, StringComparer.OrdinalIgnoreCase)) value = "_" + value;
        return value;
    }
    private static void Delete(string? directory) { try { if (directory is not null && Directory.Exists(directory)) Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    public void Dispose()
    {
        lock (_storage) { if (_disposed) return; _disposed = true; if (--_storage.References != 0) return; }
        try { foreach (var lease in _storage.NativeLeases) { try { lease.Dispose(); } catch { } } }
        finally { Delete(_storage.Directory); }
    }
}
public sealed class ExportedFile
{
    public string Name { get; }
    public string Path { get; }
    public string? ContentType { get; }
    /// <summary>The size in bytes when the batch was created. Zero for a folder.</summary>
    public long Length { get; }
    public bool IsDirectory { get; }
    internal ExportedFile(string name, string path, string? contentType, long length, bool isDirectory = false)
    { Name = name; Path = path; ContentType = contentType; Length = length; IsDirectory = isDirectory; }
}
public sealed class FileExportException(FileImportStatus status) : IOException("Cannot prepare file publication: " + status)
{ public FileImportStatus Status { get; } = status; }

/// <summary>Optional file publication channel. The caller retains the batch until
/// the clipboard is replaced or the receiving application has finished reading.</summary>
public interface IClipboardFileExportProvider
{
    bool CanPublishFiles { get; }
    Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default);
}
public static class ClipboardFileExportExtensions
{
    public static bool CanPublishFiles(this IClipboardProvider provider) => provider is IClipboardFileExportProvider { CanPublishFiles: true };
    public static Task<bool> SetFilesAsync(this IClipboardProvider provider, FileExportBatch files, CancellationToken cancellationToken = default)
    {
        if (files is null) throw new ArgumentNullException(nameof(files));
        cancellationToken.ThrowIfCancellationRequested();
        return provider is IClipboardFileExportProvider { CanPublishFiles: true } native ? native.SetFilesAsync(files, cancellationToken) : Task.FromResult(false);
    }
}
