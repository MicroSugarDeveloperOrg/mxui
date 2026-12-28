namespace MicroSugar.Mxui.Wasm;

public sealed partial class ClipboardPlatform : IClipboardContent, IClipboardContentLifetime
{
    private LegacyClipboardContent? _content;
    private LegacyClipboardContent Content => _content ??= new(this);
    ClipboardCapabilities IClipboardContent.Capabilities => Content.Capabilities;
    bool IClipboardContent.SupportsCombinedWrite => !DomClipboardInterop.UsesNativeTextClipboard();
    bool IClipboardContent.SupportsLocalObjects => Content.SupportsLocalObjects;
    void IClipboardContentLifetime.ReleaseOwnership() => _content?.ReleaseOwnership();

    Task<ClipboardReadResult> IClipboardContent.ReadAsync(ClipboardRequest request, CancellationToken token)
    {
        var copy = ClipboardRequest.Normalize(request);
        token.ThrowIfCancellationRequested();
        if (!copy.IncludeImage || copy.Formats.Count == 0 || copy.IncludeFiles || copy.Objects?.Count > 0)
            return Content.ReadAsync(copy, token);
        return ReadSnapshot(copy.Formats.ToArray(), token);
    }

    private static async Task<ClipboardReadResult> ReadSnapshot(string[] formats, CancellationToken token)
    {
        try
        {
            var payload = await DomClipboardInterop.ReadSnapshot(formats);
            token.ThrowIfCancellationRequested();
            if (Enum.TryParse<ClipboardStatus>(payload, out var status) && status != ClipboardStatus.Success)
                return new(status, null);
            using var json = System.Text.Json.JsonDocument.Parse(payload);
            var data = DecodeTransferData(json.RootElement.GetProperty("data").GetString());
            var image = DecodeImagePayload(json.RootElement.GetProperty("image").GetString());
            if (data is null) return new(ClipboardStatus.Failed, null);
            if (image is null && data.Formats.Count == 0) return new(ClipboardStatus.NoMatch, null);
            return new(ClipboardStatus.Success, ClipboardSnapshot.Create(data, image));
        }
        catch (Exception error) when (error is not OperationCanceledException) { return new(ClipboardStatus.Failed, null); }
    }
    Task<ClipboardStatus> IClipboardContent.WriteAsync(ClipboardOffer offer, CancellationToken token)
    {
        var count = ClipboardOffer.Validate(offer);
        token.ThrowIfCancellationRequested();
        if (count != 2 || offer.Image is null || offer.Data.Formats.Count == 0) return Content.WriteAsync(offer, token);
        if (DomClipboardInterop.UsesNativeTextClipboard() || offer.Data.Contains("image/png"))
            return Task.FromResult(ClipboardStatus.Unsupported);
        return WriteSnapshot(offer.Data, offer.Image);
    }

    private static async Task<ClipboardStatus> WriteSnapshot(DataTransferPackage data, ClipboardImage image)
    {
        var formats = data.Formats.ToArray();
        var values = formats.Select(format => Convert.ToBase64String(data.GetBytes(format)!)).ToArray();
        try
        {
            var status = await DomClipboardInterop.WriteSnapshot(formats, values, image.PixelWidth, image.PixelHeight, image.Rgba32);
            return status switch
            {
                "Success" => ClipboardStatus.Success,
                "AccessDenied" => ClipboardStatus.AccessDenied,
                "Unsupported" => ClipboardStatus.Unsupported,
                _ => ClipboardStatus.Failed
            };
        }
        catch (Exception error) when (error is not OperationCanceledException) { return ClipboardStatus.Failed; }
    }
    Task<ClipboardStatus> IClipboardContent.ClearAsync(CancellationToken token)
        => Content.ClearAsync(token);
}
