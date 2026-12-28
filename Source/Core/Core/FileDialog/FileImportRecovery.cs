namespace MicroSugar.Mxui;

public sealed class FileImportRecoveryRequest
{
    public ImportedFile File { get; }
    public FileImportStatus Reason { get; }
    internal FileImportRecoveryRequest(ImportedFile file, FileImportStatus reason) { File = file; Reason = reason; }
}
/// <summary>Owns the newly authorized handle and its first read. Original handles
/// are never revived or silently redirected. Retain File before storing it.</summary>
public sealed class FileImportRecoveryResult : IDisposable
{
    public ImportedFile? File { get; }
    public FileImportReadResult Read { get; }
    public FileImportStatus Status => Read.Status;
    internal FileImportRecoveryResult(ImportedFile? file, FileImportReadResult read) { File = file; Read = read; }
    public void Dispose() { try { Read.Dispose(); } finally { File?.Dispose(); } }
}

internal static class FileImportFailures
{
    internal static FileImportStatus FromException(Exception error) => error.HResult switch
    {
        unchecked((int)0x80070005) or unchecked((int)0x80030005) => FileImportStatus.Denied,
        unchecked((int)0x80070002) or unchecked((int)0x80070003) or unchecked((int)0x80030002) => FileImportStatus.NotFound,
        unchecked((int)0x800704C7) or unchecked((int)0x80004004) => FileImportStatus.Canceled,
        _ => FileImportStatus.Failed
    };
}
