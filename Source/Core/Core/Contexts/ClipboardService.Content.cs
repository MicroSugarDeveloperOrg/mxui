namespace MicroSugar.Mxui;

internal interface IClipboardContentLifetime
{
    void ReleaseOwnership();
}

internal sealed partial class ClipboardService : IClipboardContent
{
    private long _contentVersion;

    private IClipboardContent? CurrentContent
    {
        get { lock (_gate) return _provider?.AsContent(); }
    }

    public bool SupportsCombinedWrite => CurrentContent?.SupportsCombinedWrite == true;
    public bool SupportsLocalObjects => CurrentContent?.SupportsLocalObjects == true;

    public Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
    {
        var copy = ClipboardRequest.Normalize(request);
        cancellationToken.ThrowIfCancellationRequested();
        IClipboardContent? content;
        long version;
        lock (_gate) { content = _provider?.AsContent(); version = _contentVersion; }
        return content is null ? Task.FromResult(new ClipboardReadResult(ClipboardStatus.Unsupported, null))
            : CheckRead(content.ReadAsync(copy, cancellationToken), version);
    }

    private async Task<ClipboardReadResult> CheckRead(Task<ClipboardReadResult> pending, long version)
    {
        var result = await pending;
        lock (_gate) { if (version == _contentVersion) return result; }
        result.Snapshot?.Dispose();
        return new(ClipboardStatus.Changed, null);
    }

    public Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
    {
        ClipboardOffer.Validate(offer);
        cancellationToken.ThrowIfCancellationRequested();
        return Publish(offer, cancellationToken);
    }

    public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Publish(null, cancellationToken);
    }

    private async Task<ClipboardStatus> Publish(ClipboardOffer? offer, CancellationToken token)
    {
        IClipboardContent? content;
        long version;
        lock (_gate) { content = _provider?.AsContent(); version = _contentVersion; }
        if (content is null) return ClipboardStatus.Unsupported;
        var result = offer is null ? await content.ClearAsync(token) : await content.WriteAsync(offer, token);
        FileExportBatch? retired = null;
        lock (_gate)
        {
            if (_contentVersion != version) return ClipboardStatus.Changed;
            if (result == ClipboardStatus.Success) { retired = _filePublication; _filePublication = null; }
        }
        retired?.Dispose();
        return result;
    }
}
