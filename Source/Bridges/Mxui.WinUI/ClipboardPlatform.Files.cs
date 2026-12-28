using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using System.IO;
namespace MicroSugar.Mxui.WinUI;

public sealed partial class ClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    internal static async Task AddFilesAsync(DataPackage package, FileExportBatch files, CancellationToken token = default)
    {
        var items = new List<IStorageItem>();
        foreach (var file in files.Files)
        {
            token.ThrowIfCancellationRequested();
            items.Add(file.IsDirectory ? await StorageFolder.GetFolderFromPathAsync(file.Path) : await StorageFile.GetFileFromPathAsync(file.Path));
        }
        token.ThrowIfCancellationRequested(); package.SetStorageItems(items, true);
    }
    public async Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var held = files.Retain();
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy }; await AddFilesAsync(package, held, cancellationToken);
            Publish(package, []);
            return true;
        }
        catch (OperationCanceledException) { throw; } catch { return false; }
    }
    internal static async Task<FileImportBatch> ReadFileImportsAsync(DataPackageView view, CancellationToken token = default)
    {
        var files = new List<ImportedFile>();
        try
        {
            if (view.Contains(StandardDataFormats.StorageItems))
                foreach (var item in await view.GetStorageItemsAsync())
                {
                    token.ThrowIfCancellationRequested();
                    if (files.Count == TransferUriList.MaximumItems) throw new FormatException("Too many native files.");
                    Uri.TryCreate(item.Path, UriKind.Absolute, out var uri);
                    if (item is StorageFolder folder)
                    {
                        // 与 WinForms 相同：文件夹也在列表里，可以保存访问权限，但不能当作文件打开。
                        files.Add(new(folder.Name, uri, string.IsNullOrEmpty(folder.Path) ? null : folder.Path,
                            openReadAsync: static _ => Task.FromException<Stream?>(new UnauthorizedAccessException("A folder has no content stream.")),
                            persistReadAccessAsync: PickedFileBookmarkProvider.CreateAccess(folder, false).PersistAsync));
                        continue;
                    }
                    if (item is not StorageFile file) continue;
                    var access = PickedFileBookmarkProvider.CreateAccess(file, false);
                    files.Add(new(file.Name, uri, string.IsNullOrEmpty(file.Path) ? null : file.Path, contentType: file.ContentType,
                        openReadAsync: async _ => await file.OpenStreamForReadAsync(), persistReadAccessAsync: access.PersistAsync));
                }
            if (view.Contains(StandardDataFormats.WebLink)) { var uri = await view.GetWebLinkAsync(); files.Add(FileImportBatch.FromUri(uri)); }
            if (view.Contains(StandardDataFormats.ApplicationLink)) { var uri = await view.GetApplicationLinkAsync(); files.Add(FileImportBatch.FromUri(uri)); }
            if (view.Contains(TransferUriList.Format))
            {
                var data = await ReadDataAsync(view, new[] { TransferUriList.Format }, token);
                foreach (var uri in TransferUriList.Parse(data.GetText(TransferUriList.Format)))
                    if (!files.Any(file => file.Uri == uri)) files.Add(FileImportBatch.FromUri(uri));
            }
            token.ThrowIfCancellationRequested(); return new(files);
        }
        finally { foreach (var file in files) file.Dispose(); }
    }
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return await ReadFileImportsAsync(Clipboard.GetContent(), cancellationToken); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
}
