using System.IO;

namespace MicroSugar.Mxui.Android;

public sealed partial class AndroidClipboardPlatform : IClipboardContent, IClipboardContentLifetime, IClipboardCapabilitiesProvider
{
    ClipboardCapabilities IClipboardContent.Capabilities => this.GetCapabilities();
    ClipboardCapabilities IClipboardCapabilitiesProvider.Capabilities =>
        ClipboardCapabilities.ReadText | ClipboardCapabilities.WriteText | ClipboardCapabilities.WriteImage |
        ClipboardCapabilities.ReadData | ClipboardCapabilities.WriteData | ClipboardCapabilities.ReadFiles |
        ClipboardCapabilities.WriteFiles | ClipboardCapabilities.ChangedNotification;

    public bool SupportsCombinedWrite => true;
    // ClipData can be copied by another app. Extras cannot prove ownership.
    public bool SupportsLocalObjects => false;
    private sealed class Publication : IDisposable
    {
        internal FileExportBatch? Image, Files;
        public void Dispose() { Image?.Dispose(); Files?.Dispose(); }
    }

    private Publication? _published;
    private long _generation;
    void IClipboardContentLifetime.ReleaseOwnership() => ReleaseContent();
    private void ReleaseContent()
    {
        Interlocked.Increment(ref _generation);
        Interlocked.Exchange(ref _published, null)?.Dispose();
    }

    public Task<ClipboardReadResult> ReadAsync(ClipboardRequest request, CancellationToken cancellationToken = default)
    {
        var copy = ClipboardRequest.Normalize(request);
        cancellationToken.ThrowIfCancellationRequested();
        static Task<ClipboardReadResult> Result(ClipboardStatus status, ClipboardSnapshot? snapshot = null)
            => Task.FromResult(new ClipboardReadResult(status, snapshot));
        if (copy.IncludeImage || copy.Objects?.Count > 0) return Result(ClipboardStatus.Unsupported);
        try
        {
            // One binder read for every requested representation, including URI grants.
            using var clip = _manager.PrimaryClip;
            if (clip is null) return Result(ClipboardStatus.NoMatch);
            using var description = clip.Description;
            var formats = copy.Formats.Where(f => description?.HasMimeType(f) == true).ToArray();
            var data = ReadClipData(clip, formats) ?? DataTransferPackage.Empty;
            var resolver = copy.IncludeFiles ? AndroidContext.CurrentActivity?.ContentResolver : null;
            if (copy.IncludeFiles && resolver is null) return Result(ClipboardStatus.Unsupported);
            using var files = resolver is null ? null : AndroidFileImports.Read(clip, resolver);
            cancellationToken.ThrowIfCancellationRequested();
            if (data.Formats.Count == 0 && !(files?.Files.Count > 0)) return Result(ClipboardStatus.NoMatch);
            return Result(ClipboardStatus.Success, ClipboardSnapshot.Create(data, files: files));
        }
        catch (Java.Lang.SecurityException) { return Result(ClipboardStatus.AccessDenied); }
        catch (Exception error) when (error is not OperationCanceledException) { return Result(ClipboardStatus.Failed); }
    }

    // Keep PNG bytes out of the Binder transaction. The same read-only URI
    // provider and release policy are used for images and ordinary files.
    private static async Task<FileExportBatch> EncodeImageAsync(ClipboardImage image, CancellationToken token)
    {
        var pixels = new int[checked(image.PixelWidth * image.PixelHeight)];
        var rgba = image.Rgba32;
        for (int i = 0, j = 0; i < pixels.Length; i++, j += 4)
            pixels[i] = (rgba[j + 3] << 24) | (rgba[j] << 16) | (rgba[j + 1] << 8) | rgba[j + 2];
        using var bitmap = global::Android.Graphics.Bitmap.CreateBitmap(pixels, image.PixelWidth, image.PixelHeight,
            global::Android.Graphics.Bitmap.Config.Argb8888!) ?? throw new IOException("Bitmap allocation failed.");
        using var png = new MemoryStream();
        if (!bitmap.Compress(global::Android.Graphics.Bitmap.CompressFormat.Png!, 100, png))
            throw new IOException("PNG encoding failed.");
        png.Position = 0;
        using var input = new ImportedFile("clipboard.png", contentType: "image/png",
            openReadAsync: _ => Task.FromResult<Stream?>(png));
        return await FileExportBatch.CreateAsync(new(), new[] { input }, cancellationToken: token);
    }

    public async Task<ClipboardStatus> WriteAsync(ClipboardOffer offer, CancellationToken cancellationToken = default)
    {
        ClipboardOffer.Validate(offer);
        cancellationToken.ThrowIfCancellationRequested();
        if (offer.Objects is { IsEmpty: false } || offer.Data.ByteCount > 512 * 1024 ||
            (offer.Image is not null && (offer.Data.Contains("image/png") ||
                offer.Files?.Files.Count >= TransferUriList.MaximumItems)))
            return ClipboardStatus.Unsupported;
        long generation = Interlocked.Increment(ref _generation);
        Publication? lease = new();
        try
        {
            lease.Files = offer.Files?.Retain();
            if (offer.Image is not null)
                lease.Image = await EncodeImageAsync(offer.Image, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            // A clear, replacement or provider detach during PNG staging wins.
            if (generation != Interlocked.Read(ref _generation)) return ClipboardStatus.Changed;
            using var clip = lease.Image is not null
                ? AndroidExportContentProvider.CreateClip(lease.Image, offer.Data, lease.Files)
                : lease.Files is not null ? AndroidExportContentProvider.CreateClip(lease.Files, offer.Data)
                : CreateDataClip(offer.Data);
            _manager.PrimaryClip = clip;
            var previous = Interlocked.Exchange(ref _published, lease);
            lease = null;
            previous?.Dispose();
            return ClipboardStatus.Success;
        }
        catch (Java.Lang.SecurityException) { return ClipboardStatus.AccessDenied; }
        catch (Exception error) when (error is not OperationCanceledException) { return ClipboardStatus.Failed; }
        finally { lease?.Dispose(); }
    }

    public Task<ClipboardStatus> ClearAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsAndroidVersionAtLeast(28)) return Task.FromResult(ClipboardStatus.Unsupported);
        try
        {
            _manager.ClearPrimaryClip();
            ReleaseContent();
            return Task.FromResult(ClipboardStatus.Success);
        }
        catch (Java.Lang.SecurityException) { return Task.FromResult(ClipboardStatus.AccessDenied); }
        catch (Exception error) when (error is not OperationCanceledException) { return Task.FromResult(ClipboardStatus.Failed); }
    }
}
