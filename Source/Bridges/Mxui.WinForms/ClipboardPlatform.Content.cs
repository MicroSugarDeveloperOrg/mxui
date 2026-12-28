using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MicroSugar.Mxui.WinForms;

public sealed partial class ClipboardPlatform : IClipboardContent, IClipboardContentLifetime
{
    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    ClipboardCapabilities IClipboardContent.Capabilities => this.GetCapabilities();
    bool IClipboardContent.SupportsCombinedWrite => true;
    bool IClipboardContent.SupportsLocalObjects => true;
    private FileExportBatch? _publishedFiles;
    private uint _generation;
    private ClipboardObjects _local = ClipboardObjects.Empty;
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    private static bool OwnsClipboard() => GetWindowThreadProcessId(GetClipboardOwner(), out var pid) != 0
        && pid == (uint)Environment.ProcessId;
    private ListenerWindow? _ownershipListener;

    void IClipboardContentLifetime.ReleaseOwnership() => ReleaseContent();

    private void ReleaseContent()
    {
        if (_generation == 0) return;
        _generation = 0;
        _local = ClipboardObjects.Empty;
        if (_ownershipListener is { } listener)
        {
            _ownershipListener = null;
            listener.Changed -= CheckGeneration;
            RemoveClipboardFormatListener(listener.Handle);
            listener.DestroyHandle();
            listener.ReleaseHandle();
        }
        Interlocked.Exchange(ref _publishedFiles, null)?.Dispose();
    }

    private void CheckGeneration(object? sender, object e)
    {
        if (_generation == 0) return;
        if (_persistence is { IsPending: true }) RebaseGeneration();
        else if (_generation != GetClipboardSequenceNumber() || !OwnsClipboard()) ReleaseContent();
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

    Task<ClipboardReadResult> IClipboardContent.ReadAsync(ClipboardRequest request, CancellationToken token)
    {
        request = ClipboardRequest.Normalize(request);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(ReadContent(request, token));
    }

    private ClipboardReadResult ReadContent(ClipboardRequest request, CancellationToken token)
    {
        if (GetClipboardSequenceNumber() == 0) return new(ClipboardStatus.Unsupported, null);
        try
        {
            CheckGeneration(this, EventArgs.Empty);
            if (WindowsClipboardReader.Read(request) is not { } content) return new(ClipboardStatus.Busy, null);
            var data = content.Data;
            var image = content.ImageDib is { } dib ? FromDib(dib) : null;
            if (content.Serialized.Count > 0 || image is null && content.ImageDib is not null)
            {
                var view = Clipboard.GetDataObject();
                if (view is null || content.Sequence != GetClipboardSequenceNumber()) return new(ClipboardStatus.Changed, null);
                var restored = ReadDataObject(view, content.Serialized);
                foreach (var format in restored.Formats) data = data.WithBytes(format, restored.GetBytes(format)!);
                if (request.IncludeImage) image ??= ReadBitmap(view);
            }
            using var files = !request.IncludeFiles ? null : content.Paths.Count > 0 ? NativeFileImports.Paths(content.Paths)
                : FileImportBatch.FromUris(TransferUriList.Parse(data.GetText(TransferUriList.Format)));
            var objects = _local.Select(request.Objects);
            token.ThrowIfCancellationRequested();
            data = data.Select(request.Formats);
            var hasFiles = files?.Files.Count > 0;
            if (data.Formats.Count == 0 && !hasFiles && image is null && objects.IsEmpty)
                return new(ClipboardStatus.NoMatch, null);
            return new(ClipboardStatus.Success, ClipboardSnapshot.Create(data, image, hasFiles ? files : null, objects));
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return new(Error(e), null); }
    }

    Task<ClipboardStatus> IClipboardContent.WriteAsync(ClipboardOffer offer, CancellationToken token)
    {
        ClipboardOffer.Validate(offer);
        token.ThrowIfCancellationRequested();
        return Task.FromResult(WriteContent(offer, token));
    }

    private ClipboardStatus WriteContent(ClipboardOffer offer, CancellationToken token)
    {
        bool local = offer.Objects is { IsEmpty: false };
        using var held = offer.Files?.Retain();
        try
        {
            var package = CreateDataObject(offer.Data);
            if (offer.Image is not null) AddImage(package, offer.Image);
            if (held is not null) AddFiles(package, held);
            // The marker carries no object, type, key or identifier. Never read it back.
            if (local) package.SetData("Mxui.PrivateContent", false, new System.IO.MemoryStream([1]));
            token.ThrowIfCancellationRequested();
            Publish(package);
            if (held is not null || local)
            {
                var generation = GetClipboardSequenceNumber();
                if (generation == 0 || !OwnsClipboard()) return ClipboardStatus.Changed;
                _generation = generation;
                _ownershipListener = new ListenerWindow();
                _ownershipListener.Changed += CheckGeneration;
                if (!AddClipboardFormatListener(_ownershipListener.Handle))
                {
                    ReleaseContent();
                    return ClipboardStatus.Failed;
                }
                _local = offer.Objects ?? ClipboardObjects.Empty;
                _publishedFiles = held?.Retain();
                CheckGeneration(this, EventArgs.Empty);
                if (_generation == 0) return ClipboardStatus.Changed;
            }
            return ClipboardStatus.Success;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { return Error(e); }
    }
}
