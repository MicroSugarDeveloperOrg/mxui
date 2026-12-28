using System.IO;
using Windows.Storage;
using Windows.Storage.AccessCache;
namespace MicroSugar.Mxui.WinUI;

public sealed class PickedFileBookmarkProvider : IPickedFileBookmarkProvider, IPickedFileBookmarkRevoker
{
    public Task<bool> RevokeAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark is null || bookmark.ProviderId != ProviderId || bookmark.Data.Length < 2 || bookmark.Data[0] is not ('W' or 'R') || cancellationToken.IsCancellationRequested) return Task.FromResult(false);
        try { StorageApplicationPermissions.FutureAccessList.Remove(bookmark.Data.Substring(1)); return Task.FromResult(true); }
        catch { return Task.FromResult(false); }
    }
    public string ProviderId => "Mxui.WinUI.FutureAccess.v1";
    internal static PickedFileStorageAccess CreateAccess(IStorageItem item, bool writable)
    {
        var id = Guid.NewGuid().ToString("N");
        return new(item is StorageFolder folder ? new Folder(folder) : null, token =>
        {
            token.ThrowIfCancellationRequested();
            // Re-persisting the same result must not consume an additional FutureAccessList slot.
            StorageApplicationPermissions.FutureAccessList.AddOrReplace(id, item);
            return Task.FromResult<PickedFileBookmark?>(new("Mxui.WinUI.FutureAccess.v1", (writable ? "W" : "R") + id));
        }, item is StorageFile file && writable ? (source, token) => FileDialogHandler.SaveContentAsync(file, source, token) : null);
    }
    public async Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark is null) throw new ArgumentNullException(nameof(bookmark));
        if (bookmark.ProviderId != ProviderId || bookmark.Data.Length < 2 || bookmark.Data[0] is not ('W' or 'R') || cancellationToken.IsCancellationRequested) return null;
        try
        { var item = await StorageApplicationPermissions.FutureAccessList.GetItemAsync(bookmark.Data.Substring(1)); cancellationToken.ThrowIfCancellationRequested(); return Create(item, bookmark.Data[0] == 'W'); }
        catch { return null; }
    }
    static PickedFile? Create(IStorageItem item, bool writable)
        => item switch
        {
            StorageFile file => new(file.Path, file.Name, null, file.ContentType,
                async () => { try { return await file.OpenStreamForReadAsync(); } catch { return null; } },
                writable ? (source, token) => FileDialogHandler.SaveContentAsync(file, source, token) : null, CreateAccess(file, writable)),
            StorageFolder folder => CreateDirectory(folder),
            _ => null
        };
    internal static PickedFile CreateDirectory(StorageFolder folder)
        => FileDialogHandler.Create(folder.Path, folder.Name, null, null, () => Task.FromResult<Stream?>(null),
            storageAccess: CreateAccess(folder, false));

    sealed class Folder(StorageFolder folder) : IPickedDirectory
    {
        public async Task<IReadOnlyList<PickedFile>> GetItemsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested(); var items = await folder.GetItemsAsync(); cancellationToken.ThrowIfCancellationRequested();
            return items.Select(item => Create(item, true)).Where(item => item is not null).Cast<PickedFile>().ToArray();
        }
    }
}
