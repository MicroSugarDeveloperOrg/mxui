using System.IO;

namespace MicroSugar.Mxui;

/// <summary>Capture a provider's temporary file before its completion callback returns.
/// The returned file owns staging; its final stream/handle releases the copy.</summary>
public static class VirtualFileImport
{
    public static ImportedFile Capture(string name, Stream source, long maximumBytes = 67108864, string? contentType = null, CancellationToken cancellationToken = default)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (maximumBytes < 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.Combine(Path.GetTempPath(), "mxui-import-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, FileExportBatch.SafeName(name));
        void Delete() { try { if (Directory.Exists(directory)) Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        try
        {
            Directory.CreateDirectory(directory);
            using (var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                var buffer = new byte[65536]; long total = 0; int count;
                while ((count = source.Read(buffer, 0, buffer.Length)) != 0)
                { cancellationToken.ThrowIfCancellationRequested(); if (count > maximumBytes - total) throw new FileImportLimitException(); destination.Write(buffer, 0, count); total += count; }
            }
            cancellationToken.ThrowIfCancellationRequested();
            // No public LocalPath/URI: a private staging path is not a durable grant.
            return new(name, length: new FileInfo(path).Length, contentType: contentType,
                openReadAsync: token => Task.Run<Stream?>(() => { token.ThrowIfCancellationRequested(); return File.OpenRead(path); }, token), lease: new FileImportLease(Delete));
        }
        catch { Delete(); throw; }
    }
}
