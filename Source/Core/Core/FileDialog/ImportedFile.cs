using System.IO;

namespace MicroSugar.Mxui;

public enum FileImportStatus { Success, Denied, Revoked, NotFound, Unsupported, Canceled, TooLarge, Failed }

/// <summary>Caller owns the returned read-only stream and releases it even on parse failure.</summary>
public sealed class FileImportReadResult : IDisposable
{
    public FileImportStatus Status { get; }
    public Stream? Stream { get; }
    public FileImportReadResult(FileImportStatus status, Stream? stream = null) { Status = status; Stream = stream; }
    public void Dispose() => Stream?.Dispose();
}

/// <summary>An owned native read capability or an unresolved URI. Retain before an
/// asynchronous drop handler returns; disposing a handle prevents new opens through it.</summary>
public sealed class ImportedFile : IDisposable
{
    private sealed class Access(Func<CancellationToken, Task<Stream?>>? open, Func<CancellationToken, Task<PickedFileBookmark?>>? persist, IDisposable? lease)
    {
        internal readonly Func<CancellationToken, Task<Stream?>>? Open = open;
        internal readonly Func<CancellationToken, Task<PickedFileBookmark?>>? Persist = persist;
        internal readonly object Gate = new();
        internal int References = 1;
        internal volatile bool Revoked;
        private IDisposable? _lease = lease;
        internal void Release()
        {
            IDisposable? released = null;
            lock (Gate) { if (--References == 0) { released = _lease; _lease = null; } }
            released?.Dispose();
        }
    }
    private readonly Access _access;
    private volatile bool _disposed;
    public string Name { get; }
    public Uri? Uri { get; }
    public string? LocalPath { get; }
    public string? ContentType { get; }
    public long? Length { get; }
    public bool HasReadAccess => !_disposed && !_access.Revoked && _access.Open is not null;
    public bool CanPersistReadAccess => HasReadAccess && _access.Persist is not null;
    public bool IsRevoked => _disposed || _access.Revoked;
    public ImportedFile(string name, Uri? uri = null, string? localPath = null, long? length = null, string? contentType = null,
        Func<CancellationToken, Task<Stream?>>? openReadAsync = null,
        Func<CancellationToken, Task<PickedFileBookmark?>>? persistReadAccessAsync = null, IDisposable? lease = null)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 4096) throw new ArgumentException("An import needs a bounded display name.", nameof(name));
        if (uri is { IsAbsoluteUri: false } || length < 0) throw new ArgumentException("Invalid import metadata.");
        Name = name; Uri = uri; LocalPath = localPath; Length = length; ContentType = contentType;
        _access = new(openReadAsync, persistReadAccessAsync, lease);
    }
    private ImportedFile(ImportedFile original)
    { Name = original.Name; Uri = original.Uri; LocalPath = original.LocalPath; Length = original.Length; ContentType = original.ContentType; _access = original._access; }
    public ImportedFile Retain()
    {
        lock (_access.Gate)
        {
            if (_disposed || _access.Revoked) throw new ObjectDisposedException(nameof(ImportedFile));
            _access.References++; return new(this);
        }
    }
    /// <summary>Revoke this imported capability and all retained copies. Existing
    /// streams keep the native lease until closed; this does not revoke OS-wide rights.</summary>
    public void Revoke() { lock (_access.Gate) _access.Revoked = true; }
    public async Task<FileImportReadResult> OpenReadAsync(long maximumBytes = 67108864, CancellationToken cancellationToken = default)
    {
        if (maximumBytes < 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        if (cancellationToken.IsCancellationRequested) return new(FileImportStatus.Canceled);
        ImportedFile held;
        lock (_access.Gate)
        {
            if (_disposed || _access.Revoked) return new(FileImportStatus.Revoked);
            if (_access.Open is null) return new(FileImportStatus.Unsupported);
            if (Length > maximumBytes) return new(FileImportStatus.TooLarge);
            held = Retain();
        }
        Stream? stream = null;
        try
        {
            stream = await _access.Open(cancellationToken);
            if (cancellationToken.IsCancellationRequested) return new(FileImportStatus.Canceled);
            if (IsRevoked) return new(FileImportStatus.Revoked);
            if (stream is null) return new(FileImportStatus.Denied);
            if (!stream.CanRead) return new(FileImportStatus.Failed);
            if (stream.CanSeek && stream.Length - stream.Position > maximumBytes) return new(FileImportStatus.TooLarge);
            var owned = new ImportReadStream(stream, maximumBytes, held); stream = null; held = null!;
            return new(FileImportStatus.Success, owned);
        }
        catch (OperationCanceledException) { return new(FileImportStatus.Canceled); }
        catch (UnauthorizedAccessException) { return new(FileImportStatus.Denied); }
        catch (FileNotFoundException) { return new(FileImportStatus.NotFound); }
        catch (DirectoryNotFoundException) { return new(FileImportStatus.NotFound); }
        catch (Exception error) { return new(FileImportFailures.FromException(error)); }
        finally { try { stream?.Dispose(); } finally { held?.Dispose(); } }
    }
    public async Task<PickedFileBookmark?> PersistReadAccessAsync(CancellationToken cancellationToken = default)
    {
        if (!CanPersistReadAccess || cancellationToken.IsCancellationRequested) return null;
        using var held = Retain();
        // A successful native persist may be irreversible even if cancellation
        // races its completion. Return its token so the caller can revoke it.
        try { return await _access.Persist!(cancellationToken); }
        catch { return null; }
    }
    public static ImportedFile FromPickedFile(PickedFile file)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));
        Uri.TryCreate(file.Path, UriKind.Absolute, out var uri);
        return new(file.Name, uri, uri?.IsFile == true ? uri.LocalPath : null, file.Size, file.ContentType,
            _ => file.OpenReadAsync(), file.StorageAccess?.CanPersist == true ? token => file.StorageAccess.PersistAsync(token) : null);
    }
    public void Dispose()
    {
        lock (_access.Gate) { if (_disposed) return; _disposed = true; }
        _access.Release();
    }
}

/// <summary>Read-only, non-seekable budget boundary. Also usable by native providers
/// to tie a per-open security scope to the lifetime of a stream.</summary>
public sealed class ImportReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _limit;
    private IDisposable? _lease;
    private long _read;
    private bool _disposed;
    public ImportReadStream(Stream inner, long maximumBytes, IDisposable? lease = null)
    { _inner = inner ?? throw new ArgumentNullException(nameof(inner)); if (maximumBytes < 0) throw new ArgumentOutOfRangeException(nameof(maximumBytes)); _limit = maximumBytes; _lease = lease; }
    public override bool CanRead => !_disposed && _inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    private int Request(int count)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ImportReadStream));
        // One extra byte distinguishes EOF from an unknown-length oversized source.
        return (int)Math.Min(count, _limit - _read >= int.MaxValue ? int.MaxValue : _limit - _read + 1);
    }
    private int Accept(int count) { if (count > _limit - _read) throw new FileImportLimitException(); _read += count; return count; }
    public override int Read(byte[] buffer, int offset, int count) => Accept(_inner.Read(buffer, offset, Request(count)));
    public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => Accept(await _inner.ReadAsync(buffer, offset, Request(count), cancellationToken));
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed) { _disposed = true; try { _inner.Dispose(); } finally { var lease = _lease; _lease = null; lease?.Dispose(); } }
        base.Dispose(disposing);
    }
}
public sealed class FileImportLimitException : IOException { public FileImportLimitException() : base("Import exceeds its byte budget.") { } }
