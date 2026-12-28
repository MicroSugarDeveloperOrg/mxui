using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace MicroSugar.Mxui.WinUI;

public sealed partial class ClipboardPlatform : IClipboardContent, IClipboardContentLifetime
{
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    ClipboardCapabilities IClipboardContent.Capabilities => this.GetCapabilities();
    bool IClipboardContent.SupportsCombinedWrite => true;
    bool IClipboardContent.SupportsLocalObjects => false;
    private FileExportBatch? _publishedFiles;
    private uint _generation;

    void IClipboardContentLifetime.ReleaseOwnership() => ReleaseContent();

    private void ReleaseContent()
    {
        if (_generation == 0) return;
        _generation = 0;
        Clipboard.ContentChanged -= CheckGeneration;
        Interlocked.Exchange(ref _publishedFiles, null)?.Dispose();
    }

    private void CheckGeneration(object? sender, object e)
    {
        if (_generation == 0) return;
        if (_persistence is { IsPending: true }) RebaseGeneration();
        else if (_generation != GetClipboardSequenceNumber()) ReleaseContent();
    }

    // 内容没有换，只是序号变了：别的程序读取了尚未持久化的内容，或延后的持久化刚完成。
    private void RebaseGeneration()
    {
        if (_generation != 0) _generation = GetClipboardSequenceNumber();
    }

    private static ClipboardStatus Error(Exception error) => error switch
    {
        UnauthorizedAccessException => ClipboardStatus.AccessDenied,
        { HResult: unchecked((int)0x800401D0) } => ClipboardStatus.Busy,
        NotSupportedException => ClipboardStatus.Unsupported,
        _ => ClipboardStatus.Failed
    };

    Task<ClipboardStatus> IClipboardContent.ClearAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Clipboard.Clear();
            ReleaseContent();
            return Task.FromResult(ClipboardStatus.Success);
        }
        catch (Exception e) { return Task.FromResult(Error(e)); }
    }

    async Task<ClipboardReadResult> IClipboardContent.ReadAsync(ClipboardRequest request, CancellationToken token)
    {
        request = ClipboardRequest.Normalize(request);
        token.ThrowIfCancellationRequested();
        if (request.Objects?.Count > 0) return new(ClipboardStatus.Unsupported, null);
        for (var attempt = 1; ; attempt++)
        {
            var result = await ReadOnceAsync(request, token);
            if (result.Status != ClipboardStatus.Busy || attempt == 5) return result;
            await Task.Delay(20, token);
        }
    }

    private async Task<ClipboardReadResult> ReadOnceAsync(ClipboardRequest request, CancellationToken token)
    {
        if (GetClipboardSequenceNumber() == 0) return new(ClipboardStatus.Unsupported, null);
        uint before = 0;
        try
        {
            CheckGeneration(this, EventArgs.Empty);
            if (WindowsClipboardReader.Read(request) is not { } content) return new(ClipboardStatus.Busy, null);
            before = content.Sequence;
            var data = content.Data.Select(request.Formats);
            var view = Clipboard.GetContent();
            if (content.Serialized.Count > 0)
            {
                var restored = await ReadDataAsync(view, content.Serialized, token);
                foreach (var format in restored.Formats) data = data.WithBytes(format, restored.GetBytes(format)!);
            }
            // 图片（保留透明度）和文件（带访问权限）仍由 WinRT 提供；它会重新打开剪贴板，被占用时说成没有。
            using var files = request.IncludeFiles ? await ReadFileImportsAsync(view, token) : null;
            var image = request.IncludeImage ? await ReadImageAsync(view) : null;
            token.ThrowIfCancellationRequested();
            if (before != GetClipboardSequenceNumber()) return new(ClipboardStatus.Changed, null);
            var hasFiles = files?.Files.Count > 0;
            if (request.IncludeImage && image is null && content.ImageDib is not null || request.IncludeFiles && !hasFiles && content.Paths.Count > 0)
                return new(ClipboardStatus.Busy, null);
            if (data.Formats.Count == 0 && !hasFiles && image is null) return new(ClipboardStatus.NoMatch, null);
            return new(ClipboardStatus.Success, ClipboardSnapshot.Create(data, image, hasFiles ? files : null, ClipboardObjects.Empty));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return new(before == 0 || before == GetClipboardSequenceNumber() ? Error(e) : ClipboardStatus.Changed, null); }
    }

    async Task<ClipboardStatus> IClipboardContent.WriteAsync(ClipboardOffer offer, CancellationToken token)
    {
        ClipboardOffer.Validate(offer);
        token.ThrowIfCancellationRequested();
        // WinRT can broker publication. A marker cannot authenticate an in-process object.
        if (offer.Objects is { IsEmpty: false }) return ClipboardStatus.Unsupported;
        var streams = new List<IRandomAccessStream>();
        var published = false;
        using var held = offer.Files?.Retain();
        try
        {
            var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
            await PopulateDataPackageAsync(package, offer.Data, streams);
            var image = ClipboardSnapshot.CopyImage(offer.Image);
            if (image is not null) await AddImageAsync(package, image, streams);
            if (held is not null) await AddFilesAsync(package, held, token);
            token.ThrowIfCancellationRequested();
            Publish(package, streams);
            published = true;
            if (held is not null)
            {
                var generation = GetClipboardSequenceNumber();
                if (generation == 0) return ClipboardStatus.Unsupported;
                Clipboard.ContentChanged += CheckGeneration;
                _generation = generation;
                _publishedFiles = held.Retain();
                CheckGeneration(this, EventArgs.Empty);
                if (_generation == 0) return ClipboardStatus.Changed;
            }
            return ClipboardStatus.Success;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return Error(e); }
        finally
        {
            if (!published) foreach (var stream in streams) stream.Dispose();
        }
    }
}
