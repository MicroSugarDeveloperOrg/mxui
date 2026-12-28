namespace MicroSugar.Mxui;

internal sealed class LegacyClipboardContent(IClipboardProvider provider) : IClipboardContent, IClipboardContentLifetime
{
    private FileExportBatch? _published;
    public void ReleaseOwnership() => Interlocked.Exchange(ref _published, null)?.Dispose();
    public ClipboardCapabilities Capabilities => provider.GetCapabilities();
    public bool SupportsCombinedWrite => false;
    public bool SupportsLocalObjects => false;
    private bool Can(ClipboardCapabilities flag) => (Capabilities & flag) != 0;

    public Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
    {
        var copy = ClipboardRequest.Normalize(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Read(copy, cancellationToken);
    }

    private async Task<ClipboardReadResult> Read(ClipboardRequest request, CancellationToken token)
    {
        int count = (request.Formats.Count > 0 ? 1 : 0) + (request.IncludeImage ? 1 : 0) + (request.IncludeFiles ? 1 : 0);
        if (request.Objects?.Count > 0 || count > 1) return new(ClipboardStatus.Unsupported, null);
        if (count == 0) return new(ClipboardStatus.NoMatch, null);
        try
        {
            if (request.IncludeFiles && Can(ClipboardCapabilities.ReadFiles))
            {
                using var batch = await provider.GetFileImportsAsync(token);
                token.ThrowIfCancellationRequested();
                if (batch?.Files.Count > 0) return new(ClipboardStatus.Success, ClipboardSnapshot.Create(DataTransferPackage.Empty, files: batch));
            }
            else if (request.IncludeImage && Can(ClipboardCapabilities.ReadImage))
            {
                var image = await provider.GetImageAsync();
                token.ThrowIfCancellationRequested();
                if (image is not null) return new(ClipboardStatus.Success, ClipboardSnapshot.Create(DataTransferPackage.Empty, image));
            }
            else if (request.Formats.Count > 0 && (Can(ClipboardCapabilities.ReadData) ||
                (request.Formats.Contains(DataTransferPackage.Text) && Can(ClipboardCapabilities.ReadText))))
            {
                var package = (await provider.GetDataAsync(request.Formats, token))?.Select(request.Formats);
                token.ThrowIfCancellationRequested();
                if (package?.Formats.Count > 0) return new(ClipboardStatus.Success, ClipboardSnapshot.Create(package));
            }
            else return new(ClipboardStatus.Unsupported, null);
            return new(ClipboardStatus.NoMatch, null);
        }
        catch (UnauthorizedAccessException) { return new(ClipboardStatus.AccessDenied, null); }
        catch (Exception e) when (e is not OperationCanceledException) { return new(ClipboardStatus.Failed, null); }
    }

    public Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
    {
        var count = ClipboardOffer.Validate(offer);
        cancellationToken.ThrowIfCancellationRequested();
        if (count != 1 || offer.Objects is { IsEmpty: false }) return Task.FromResult(ClipboardStatus.Unsupported);
        return Write(offer, cancellationToken);
    }

    private async Task<ClipboardStatus> Write(ClipboardOffer offer, CancellationToken token)
    {
        try
        {
            bool written;
            if (offer.Files is not null && provider.CanPublishFiles())
            {
                using var lease = offer.Files.Retain();
                written = await provider.SetFilesAsync(lease, token);
                if (written) Interlocked.Exchange(ref _published, lease.Retain())?.Dispose();
            }
            else if (offer.Image is not null && Can(ClipboardCapabilities.WriteImage))
                written = await provider.SetImageAsync(ClipboardSnapshot.CopyImage(offer.Image)!);
            else if (offer.Data.Formats.Count != 0 && (Can(ClipboardCapabilities.WriteData) && provider is IClipboardDataProvider ||
                offer.Data.Formats.Count == 1 && offer.Data.Contains(DataTransferPackage.Text) && Can(ClipboardCapabilities.WriteText)))
                written = await provider.SetDataAsync(offer.Data, token);
            else return ClipboardStatus.Unsupported;
            if (written && offer.Files is null) ReleaseOwnership();
            return written ? ClipboardStatus.Success : ClipboardStatus.Failed;
        }
        catch (UnauthorizedAccessException) { return ClipboardStatus.AccessDenied; }
        catch (Exception e) when (e is not OperationCanceledException) { return ClipboardStatus.Failed; }
    }

    public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(ClipboardStatus.Unsupported);
    }
}
