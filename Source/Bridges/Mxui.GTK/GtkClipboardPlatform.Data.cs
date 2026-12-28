namespace MicroSugar.Mxui.GTK;

public sealed partial class GtkClipboardPlatform : IClipboardFileImportProvider, IClipboardFileExportProvider
{
    public bool CanPublishFiles => true;
    public Task<bool> SetFilesAsync(FileExportBatch files, CancellationToken cancellationToken = default) => SetDataAsync(files.GetUriData(), cancellationToken);
    public async Task<FileImportBatch?> GetFileImportsAsync(CancellationToken cancellationToken = default)
    {
        try { var data = await GetDataAsync(new[] { TransferUriList.Format }, cancellationToken); return data is null ? null : NativeFileImports.UriList(data.GetText(TransferUriList.Format)); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }
    public Task<bool> SetDataAsync(DataTransferPackage data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var clipboard = ClipboardOrNull(); if (clipboard is null || data.Formats.Count == 0) return Task.FromResult(false);
            var formats = data.Formats.ToArray();
            var targets = data.Contains(DataTransferPackage.Text)
                ? formats.Concat(new[] { "UTF8_STRING" }).ToArray() : formats;
            var accepted = clipboard.Offer(targets, info =>
                data.GetBytes(info < formats.Length ? formats[info] : DataTransferPackage.Text)!);
            return Task.FromResult(accepted);
        }
        catch { return Task.FromResult(false); }
    }
    public Task<DataTransferPackage?> GetDataAsync(IReadOnlyList<string> formats, CancellationToken cancellationToken = default)
        => ReadTargets(formats, cancellationToken, null);

    private Task<DataTransferPackage?> ReadTargets(IReadOnlyList<string> formats, CancellationToken cancellationToken, Action? ownerLost)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completion = new TaskCompletionSource<DataTransferPackage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var clipboard = ClipboardOrNull(); if (clipboard is null) { completion.SetResult(null); return completion.Task; }
        var requested = formats.Take(DataTransferPackage.MaximumFormats).Select(DataTransferPackage.NormalizeFormat).Distinct().ToArray();
        var package = DataTransferPackage.Empty; var index = 0;
        var changed = false;
        var ownerChanged = clipboard.Watch(() => changed = true);
        void Complete(DataTransferPackage? value)
        {
            clipboard.Unwatch(ownerChanged);
            if (changed) ownerLost?.Invoke();
            if (cancellationToken.IsCancellationRequested) completion.TrySetCanceled(cancellationToken);
            else completion.TrySetResult(changed ? null : value);
        }
        void Next()
        {
            if (cancellationToken.IsCancellationRequested || changed) { Complete(null); return; }
            if (index == requested.Length) { Complete(package); return; }
            var format = requested[index++];
            void Request(int alias = 0)
            {
                try
                {
                    var target = format != DataTransferPackage.Text ? format : alias switch { 0 => "UTF8_STRING", 1 => "text/plain;charset=utf-8", _ => DataTransferPackage.Text };
                    clipboard.Request(target, DataTransferPackage.MaximumBytes, (length, content) =>
                    {
                        if (length < 0 && format == DataTransferPackage.Text && alias < 2) { Request(alias + 1); return; }
                        if (length >= 0 && length <= DataTransferPackage.MaximumBytes)
                            package = package.WithBytes(format, PlatformState.GtkClipboardTransfer.Read(format, content, length));
                        Next();
                    }, _ => Complete(null));
                }
                catch { Complete(null); }
            }
            Request();
        }
        Next(); return completion.Task;
    }
}
