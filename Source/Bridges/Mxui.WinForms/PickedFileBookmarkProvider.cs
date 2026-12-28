namespace MicroSugar.Mxui.WinForms;
public sealed class PickedFileBookmarkProvider : IPickedFileBookmarkProvider
{
    public string ProviderId => PickedFileStorage.BookmarkProviderId;
    public Task<PickedFile?> RestoreAsync(PickedFileBookmark bookmark, CancellationToken cancellationToken = default)
    {
        if (bookmark is null) throw new ArgumentNullException(nameof(bookmark));
        if (cancellationToken.IsCancellationRequested) return Task.FromResult<PickedFile?>(null);
        try { return Task.FromResult(PickedFileStorage.Restore(bookmark)); } catch { return Task.FromResult<PickedFile?>(null); }
    }
}
