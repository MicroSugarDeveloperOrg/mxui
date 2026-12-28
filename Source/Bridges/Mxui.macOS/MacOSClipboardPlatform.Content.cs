using AppKit;
using Foundation;

namespace MicroSugar.Mxui.macOS;

public sealed partial class MacOSClipboardPlatform : IClipboardContent, IClipboardContentLifetime
{
    private VersionedClipboardContent? _content;
    private VersionedClipboardContent Content => _content ??= new(this, () => (long)Pasteboard.ChangeCount, () => Pasteboard.ClearContents(), WriteCombined);
    ClipboardCapabilities IClipboardContent.Capabilities => Content.Capabilities;
    bool IClipboardContent.SupportsCombinedWrite => Content.SupportsCombinedWrite;
    bool IClipboardContent.SupportsLocalObjects => Content.SupportsLocalObjects;
    void IClipboardContentLifetime.ReleaseOwnership() => _content?.ReleaseOwnership();

    Task<ClipboardReadResult> IClipboardContent.ReadAsync(ClipboardRequest request, CancellationToken token)
        => Content.ReadAsync(request, token);
    Task<ClipboardStatus> IClipboardContent.WriteAsync(ClipboardOffer offer, CancellationToken token)
        => Content.WriteAsync(offer, token);
    Task<ClipboardStatus> IClipboardContent.ClearAsync(CancellationToken token)
        => Content.ClearAsync(token);

    private ClipboardStatus WriteCombined(ClipboardOffer offer, byte[]? proof)
    {
        var files = offer.Files?.Files;
        var items = new NSPasteboardItem[Math.Max(1, files?.Count ?? 0)];
        try
        {
            for (var i = 0; i < items.Length; i++)
            {
                var item = items[i] = new NSPasteboardItem();
                if (files is null) continue;
                using var url = NSUrl.FromFilename(files[i].Path);
                if (!item.SetStringForType(url.AbsoluteString!, "public.file-url")) return ClipboardStatus.Failed;
            }
            // Keep all alternative representations on the first item. Subsequent
            // items represent additional files, never additional copies of the image.
            var first = items[0];
            foreach (var format in offer.Data.Formats)
            {
                using var bytes = NSData.FromArray(offer.Data.GetBytes(format)!);
                if (!first.SetDataForType(bytes, NativeFormat(format))) return ClipboardStatus.Failed;
            }
            if (proof is not null)
            {
                using var bytes = NSData.FromArray(proof);
                if (!first.SetDataForType(bytes, NativeFormat(VersionedClipboardContent.Marker))) return ClipboardStatus.Failed;
            }
            if (offer.Image is { } image)
            {
                using var cg = CreateCgImage(image);
                using var bitmap = new NSBitmapImageRep(cg);
                using var png = bitmap.RepresentationUsingTypeProperties(NSBitmapImageFileType.Png);
                if (png is null || !first.SetDataForType(png, "public.png")) return ClipboardStatus.Failed;
            }
            var board = Pasteboard;
            board.ClearContents();
            return board.WriteObjects(items) ? ClipboardStatus.Success : ClipboardStatus.Failed;
        }
        finally { foreach (var item in items) item?.Dispose(); }
    }
}
