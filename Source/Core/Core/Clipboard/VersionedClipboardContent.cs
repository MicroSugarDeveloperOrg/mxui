namespace MicroSugar.Mxui;

// Only for providers with a monotonic OS change counter. A marker never contains an
// object, a type name or a key. Reading a replayed marker cannot restore an old lease.
internal sealed class VersionedClipboardContent(IClipboardProvider provider, Func<long> version, Action clear,
    Func<ClipboardOffer, byte[]?, ClipboardStatus>? writeCombined = null)
    : IClipboardContent, IClipboardContentLifetime
{
    internal const string Marker = "application/x-mxui-private-offer";
    private readonly LegacyClipboardContent _single = new(provider);
    private ClipboardObjects _objects = ClipboardObjects.Empty;
    private long? _owner;
    private FileExportBatch? _files;

    public ClipboardCapabilities Capabilities => provider.GetCapabilities();
    public bool SupportsCombinedWrite => true;
    public bool SupportsLocalObjects => true;

    public void ReleaseOwnership()
    {
        _owner = null;
        Interlocked.Exchange(ref _files, null)?.Dispose();
        _objects = ClipboardObjects.Empty;
        _single.ReleaseOwnership();
    }

    internal void CheckOwner()
    {
        if (_owner.HasValue && _owner != version()) ReleaseOwnership();
    }

    public Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
    {
        var copy = ClipboardRequest.Normalize(request);
        cancellationToken.ThrowIfCancellationRequested();
        return Read(copy, cancellationToken);
    }

    private async Task<ClipboardReadResult> Read(ClipboardRequest request, CancellationToken token)
    {
        try
        {
            var stamp = version();
            CheckOwner();
            var formats = request.Formats.Where(format => format != Marker).ToArray();
            var data = formats.Length == 0 ? DataTransferPackage.Empty : await provider.GetDataAsync(formats, token);
            token.ThrowIfCancellationRequested();
            if (version() != stamp) return new(ClipboardStatus.Changed, null);
            if (data is null) return new(ClipboardStatus.Failed, null);
            var image = request.IncludeImage ? await provider.GetImageAsync() : null;
            token.ThrowIfCancellationRequested();
            if (version() != stamp) return new(ClipboardStatus.Changed, null);
            using var files = request.IncludeFiles ? await provider.GetFileImportsAsync(token) : null;
            token.ThrowIfCancellationRequested();
            if (version() != stamp) return new(ClipboardStatus.Changed, null);
            var local = _owner == stamp ? _objects.Select(request.Objects) : ClipboardObjects.Empty;
            data = data.Select(formats);
            if (local.IsEmpty && data.Formats.Count == 0 && image is null && files?.Files.Count is not > 0)
                return new(ClipboardStatus.NoMatch, null);
            return new(ClipboardStatus.Success, ClipboardSnapshot.Create(data, image, files, local));
        }
        catch (UnauthorizedAccessException) { return new(ClipboardStatus.AccessDenied, null); }
        catch (Exception error) when (error is not OperationCanceledException) { return new(ClipboardStatus.Failed, null); }
    }

    public Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
    {
        ClipboardOffer.Validate(offer);
        cancellationToken.ThrowIfCancellationRequested();
        if (offer.Data.Contains(Marker)) throw new ArgumentException("Reserved clipboard format.", nameof(offer));
        if (offer.Objects is not { IsEmpty: false }) return Publish(offer, cancellationToken);
        if (writeCombined is not null) return Publish(offer, cancellationToken, Guid.NewGuid().ToByteArray());
        if (offer.Data.Formats.Count >= DataTransferPackage.MaximumFormats)
            return Task.FromResult(ClipboardStatus.Unsupported);
        var proof = Guid.NewGuid().ToByteArray();
        try { return Publish(offer with { Data = offer.Data.WithBytes(Marker, proof) }, cancellationToken, proof); }
        catch (ArgumentException) { return Task.FromResult(ClipboardStatus.Unsupported); }
    }

    private async Task<ClipboardStatus> Publish(ClipboardOffer offer, CancellationToken token, byte[]? proof = null)
    {
        try
        {
            ClipboardStatus status;
            if (writeCombined is not null)
            {
                // Keep the staged files alive until ownership changes, even if the caller
                // disposes its batch immediately after the native write returns.
                using var lease = offer.Files?.Retain();
                status = writeCombined(offer with { Objects = null, Files = lease }, proof);
                if (status == ClipboardStatus.Success)
                    Interlocked.Exchange(ref _files, lease?.Retain())?.Dispose();
            }
            else status = await _single.WriteAsync(offer with { Objects = null }, token);
            if (status != ClipboardStatus.Success) { CheckOwner(); return status; }
            var stamp = version();
            _objects = ClipboardObjects.Empty;
            _owner = stamp;
            if (proof is not null)
            {
                var written = await provider.GetDataAsync(new[] { Marker }, CancellationToken.None);
                if (stamp != version() || written?.GetBytes(Marker)?.SequenceEqual(proof) != true)
                    return ClipboardStatus.Changed;
                _objects = offer.Objects!;
            }
            return ClipboardStatus.Success;
        }
        catch (UnauthorizedAccessException) { return ClipboardStatus.AccessDenied; }
        catch (Exception error) when (error is not OperationCanceledException) { return ClipboardStatus.Failed; }
    }

    public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { clear(); ReleaseOwnership(); return Task.FromResult(ClipboardStatus.Success); }
        catch (UnauthorizedAccessException) { return Task.FromResult(ClipboardStatus.AccessDenied); }
        catch (Exception error) when (error is not OperationCanceledException) { return Task.FromResult(ClipboardStatus.Failed); }
    }
}
