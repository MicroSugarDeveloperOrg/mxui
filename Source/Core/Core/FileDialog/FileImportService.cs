using System.IO;
using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui;

/// <summary>Explicit URI access implementation. Never launch a URI handler; redirects,
/// authentication and network restrictions remain the resolver's responsibility.</summary>
public interface IFileImportUriResolver
{
    bool CanResolve(Uri uri);
    Task<ImportedFile?> ResolveAsync(Uri uri, CancellationToken cancellationToken);
}
/// <summary>Opt-in local file URI resolver. Still requires AuthorizeReadAsync.
/// Does not launch handlers, traverse folders, or grant additional OS permissions.</summary>
public sealed class LocalFileImportUriResolver(bool allowNetworkPaths = false) : IFileImportUriResolver
{
    public bool CanResolve(Uri uri) => uri.IsAbsoluteUri && uri.IsFile &&
        (allowNetworkPaths || !uri.IsUnc && (uri.Host.Length == 0 || uri.IsLoopback) && !uri.LocalPath.StartsWith("\\\\", StringComparison.Ordinal));
    public Task<ImportedFile?> ResolveAsync(Uri uri, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanResolve(uri)) return Task.FromResult<ImportedFile?>(null);
        var path = uri.LocalPath; var name = Path.GetFileName(path); if (string.IsNullOrEmpty(name)) name = path;
        return Task.FromResult<ImportedFile?>(new(name, uri, path,
            openReadAsync: token => Task.Run<Stream?>(() => { token.ThrowIfCancellationRequested(); return File.OpenRead(path); }, token)));
    }
}
public sealed class FileImportOptions : IApplicationBuilderExtension
{
    public long MaximumBytesPerFile { get; set; } = 67108864;
    public Func<ImportedFile, CancellationToken, Task<bool>>? AuthorizeReadAsync { get; set; }
    public IFileImportUriResolver? UriResolver { get; set; }
    public Func<FileImportRecoveryRequest, CancellationToken, Task<ImportedFile?>>? ReauthorizeReadAsync { get; set; }
    public Action<ApplicationExtensionContext> Compile()
    {
        var maximum = MaximumBytesPerFile; var authorize = AuthorizeReadAsync; var resolver = UriResolver; var recover = ReauthorizeReadAsync;
        _ = new FileImportService(maximum, authorize, resolver, recover);
        return context => FileImportRegistration.Register(context.Application, new FileImportService(maximum, authorize, resolver, recover));
    }
}
/// <summary>Renderer-independent read policy. URI text has no native grant: both an
/// explicit authorization callback and a registered resolver are required to open it.</summary>
public sealed class FileImportService
{
    private readonly long _maximum;
    private readonly Func<ImportedFile, CancellationToken, Task<bool>>? _authorize;
    private readonly IFileImportUriResolver? _resolver;
    private readonly Func<FileImportRecoveryRequest, CancellationToken, Task<ImportedFile?>>? _recover;
    public FileImportService(long maximumBytesPerFile = 67108864,
        Func<ImportedFile, CancellationToken, Task<bool>>? authorizeReadAsync = null, IFileImportUriResolver? uriResolver = null,
        Func<FileImportRecoveryRequest, CancellationToken, Task<ImportedFile?>>? reauthorizeReadAsync = null)
    {
        if (maximumBytesPerFile < 0) throw new ArgumentOutOfRangeException(nameof(maximumBytesPerFile));
        _maximum = maximumBytesPerFile; _authorize = authorizeReadAsync; _resolver = uriResolver; _recover = reauthorizeReadAsync;
    }
    /// <summary>Explicit, single attempt after a failed read. The application may show
    /// a picker; cancellation/unsupported hosts never trigger an automatic retry loop.</summary>
    public async Task<FileImportRecoveryResult> RecoverReadAccessAsync(ImportedFile file, FileImportStatus reason, CancellationToken cancellationToken = default)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));
        if (reason is not (FileImportStatus.Denied or FileImportStatus.Revoked or FileImportStatus.NotFound) || _recover is null)
            return new(null, new(FileImportStatus.Unsupported));
        ImportedFile? replacement = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            replacement = await _recover(new(file, reason), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (replacement is null) return new(null, new(FileImportStatus.Canceled));
            var read = await OpenReadAsync(replacement, cancellationToken);
            if (read.Status != FileImportStatus.Success) { replacement.Dispose(); replacement = null; return new(null, read); }
            var result = new FileImportRecoveryResult(replacement, read); replacement = null; return result;
        }
        catch (OperationCanceledException) { return new(null, new(FileImportStatus.Canceled)); }
        catch { return new(null, new(FileImportStatus.Failed)); }
        finally { replacement?.Dispose(); }
    }
    public async Task<FileImportReadResult> OpenReadAsync(ImportedFile file, CancellationToken cancellationToken = default)
    {
        if (file is null) throw new ArgumentNullException(nameof(file));
        if (file.IsRevoked) return new(FileImportStatus.Revoked);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_authorize is not null && !await _authorize(file, cancellationToken)) return new(FileImportStatus.Denied);
            cancellationToken.ThrowIfCancellationRequested();
            if (file.IsRevoked) return new(FileImportStatus.Revoked);
            if (file.HasReadAccess) return await file.OpenReadAsync(_maximum, cancellationToken);
            if (_authorize is null) return new(FileImportStatus.Denied);
            if (file.Uri is not { } uri || _resolver?.CanResolve(uri) != true) return new(FileImportStatus.Unsupported);
            using var resolved = await _resolver.ResolveAsync(uri, cancellationToken);
            if (file.IsRevoked) return new(FileImportStatus.Revoked);
            if (resolved?.Uri != uri) return new(FileImportStatus.Denied);
            return await resolved.OpenReadAsync(_maximum, cancellationToken);
        }
        catch (OperationCanceledException) { return new(FileImportStatus.Canceled); }
        catch (UnauthorizedAccessException) { return new(FileImportStatus.Denied); }
        catch (Exception error) { return new(FileImportFailures.FromException(error)); }
    }
    /// <summary>Writes incrementally. Failure may leave partial output; the caller
    /// chooses temporary/atomic destination storage when that matters.</summary>
    public async Task<FileImportStatus> CopyToAsync(ImportedFile file, Stream destination, CancellationToken cancellationToken = default)
    {
        if (destination is null || !destination.CanWrite) throw new ArgumentException("A writable destination is required.", nameof(destination));
        using var result = await OpenReadAsync(file, cancellationToken);
        if (result.Stream is null) return result.Status;
        try { await result.Stream.CopyToAsync(destination, 81920, cancellationToken); return FileImportStatus.Success; }
        catch (FileImportLimitException) { return FileImportStatus.TooLarge; }
        catch (OperationCanceledException) { return FileImportStatus.Canceled; }
        catch (UnauthorizedAccessException) { return FileImportStatus.Denied; }
        catch (Exception error) { return FileImportFailures.FromException(error); }
    }
    public async Task<ImportedFile?> RestoreAsync(IPickedFileBookmarkProvider provider, PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (provider is null || bookmark is null || provider.ProviderId != bookmark.ProviderId) return null;
        try { var file = await provider.RestoreAsync(bookmark, cancellationToken); return file is null || cancellationToken.IsCancellationRequested ? null : ImportedFile.FromPickedFile(file); }
        catch { return null; }
    }
    public async Task<bool> RevokePersistentAccessAsync(IPickedFileBookmarkProvider provider, PickedFileBookmark bookmark, CancellationToken token = default)
    {
        if (provider is not IPickedFileBookmarkRevoker revoke || bookmark is null || provider.ProviderId != bookmark.ProviderId || token.IsCancellationRequested) return false;
        try { return await revoke.RevokeAsync(bookmark, token); } catch { return false; }
    }
}
public static class FileImportRegistration
{
    private static readonly ConditionalWeakTable<IMxuiApplication, FileImportService> Services = new();
    internal static void Register(IMxuiApplication app, FileImportService service) => Services.Add(app, service);
    public static ApplicationBuilder UseFileImports(this ApplicationBuilder builder, Action<FileImportOptions>? configure = null)
        => builder.UseExtension<FileImportOptions>(options => configure?.Invoke(options));
    public static FileImportService GetFileImports(this IMxuiApplication app)
        => Services.TryGetValue(app, out var service) ? service : throw new InvalidOperationException("UseFileImports has not been registered.");
}
