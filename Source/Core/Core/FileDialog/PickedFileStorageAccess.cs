using System.IO;
namespace MicroSugar.Mxui;

/// <summary>App-owned opaque persistence data. It is not a portable path, secret, or guarantee of permanent permission.</summary>
public sealed class PickedFileBookmark(string providerId, string data)
{
    public string ProviderId { get; } = !string.IsNullOrWhiteSpace(providerId) ? providerId : throw new ArgumentException("Provider id is required.", nameof(providerId));
    public string Data { get; } = !string.IsNullOrWhiteSpace(data) ? data : throw new ArgumentException("Bookmark data is required.", nameof(data));
}
public interface IPickedFileBookmarkProvider
{
    string ProviderId { get; }
    /// <summary>May fail after permission revocation, uninstall, move or provider removal. Never restores another provider's token.</summary>
    Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default);
}
public interface IPickedFileBookmarkHost { IPickedFileBookmarkProvider? PickedFileBookmarks { get; } }
public static class PickedFileBookmarkExtensions
{
    public static IPickedFileBookmarkProvider? GetPickedFileBookmarks(this IMxuiApplication app)
        => (app ?? throw new ArgumentNullException(nameof(app))) is IPickedFileBookmarkHost host ? host.PickedFileBookmarks : null;
}
public interface IPickedDirectory
{
    Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default);
}
/// <summary>Optional capabilities on the existing dialog result. No duplicate picker or native mapping.</summary>
public sealed class PickedFileStorageAccess
{
    readonly Func<CancellationToken, Task<PickedFileBookmark?>>? _persist;
    readonly Func<Stream, CancellationToken, Task<PickedFileSaveStatus>>? _atomic;
    readonly Func<Action,IDisposable>? _watch;
    public bool CanWatch=>_watch is not null;
    /// <summary>Hints only; consumers re-read through the authorized provider. Caller owns the subscription.</summary>
    public IDisposable WatchChanges(Action changed)=>_watch?.Invoke(changed??throw new ArgumentNullException(nameof(changed)))??throw new NotSupportedException("This provider has no change notifications.");
    public IPickedDirectory? Directory { get; }
    public bool CanPersist => _persist is not null;
    public bool CanSaveAtomically => _atomic is not null;
    public PickedFileStorageAccess(IPickedDirectory? directory=null,Func<CancellationToken,Task<PickedFileBookmark?>>? persist=null,
        Func<Stream,CancellationToken,Task<PickedFileSaveStatus>>? saveAtomically=null):this(directory,persist,saveAtomically,null){}
    public PickedFileStorageAccess(IPickedDirectory? directory,Func<CancellationToken,Task<PickedFileBookmark?>>? persist,
        Func<Stream,CancellationToken,Task<PickedFileSaveStatus>>? saveAtomically,Func<Action,IDisposable>? watchChanges)
    { Directory = directory; _persist = persist; _atomic = saveAtomically; _watch=watchChanges; }
    public async Task<PickedFileBookmark?> PersistAsync(CancellationToken cancellationToken = default)
    { if (_persist is null || cancellationToken.IsCancellationRequested) return null; try { return await _persist(cancellationToken); } catch { return null; } }
    internal Task<PickedFileSaveStatus> SaveAtomicallyAsync(Stream source, CancellationToken token) => _atomic!(source, token);
}
