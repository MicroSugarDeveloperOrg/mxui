using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

public sealed partial class IOSClipboardPlatform : IClipboardContent, IClipboardContentLifetime
{
    private VersionedClipboardContent? _content;
    private VersionedClipboardContent Content => _content ??= new(this, () => (long)_pasteboard.ChangeCount, () => _pasteboard.Items = Array.Empty<Foundation.NSDictionary>(), WriteCombined);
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
        if (offer.Files is { } files)
        {
            if (files.Files.Any(file => file.IsDirectory)) return ClipboardStatus.Unsupported;
            // Publish file grants and the alternate representations in one native write.
            var providers = new List<NSItemProvider>();
            try
            {
                foreach (var file in files.Files)
                    providers.Add(IosFileExport.Provider(files, file));
                void Add(string type, byte[] payload) =>
                    providers[0].RegisterDataRepresentation(type, NSItemProviderRepresentationVisibility.All,
                        complete => { using var data = NSData.FromArray(payload); complete(data, null); return null!; });
                foreach (var format in offer.Data.Formats) Add(NativeFormat(format), offer.Data.GetBytes(format)!);
                if (proof is not null) Add(NativeFormat(VersionedClipboardContent.Marker), proof);
                if (offer.Image is { } picture)
                {
                    using var cg = CreateCgImage(picture);
                    using var native = new UIImage(cg);
                    using var png = native.AsPNG();
                    if (png is null) return ClipboardStatus.Failed;
                    Add("public.png", png.ToArray());
                }
                _pasteboard.SetItemProviders(providers.ToArray(), false, null!);
                return ClipboardStatus.Success;
            }
            finally { foreach (var provider in providers) provider.Dispose(); }
        }
        using var item = new NSMutableDictionary();
        foreach (var format in offer.Data.Formats)
        {
            using var key = new NSString(NativeFormat(format));
            using var bytes = NSData.FromArray(offer.Data.GetBytes(format)!);
            item[key] = bytes;
        }
        if (proof is not null)
        {
            using var key = new NSString(NativeFormat(VersionedClipboardContent.Marker));
            using var bytes = NSData.FromArray(proof);
            item[key] = bytes;
        }
        if (offer.Image is { } image)
        {
            using var cg = CreateCgImage(image);
            using var native = new UIImage(cg);
            using var png = native.AsPNG();
            if (png is null) return ClipboardStatus.Failed;
            using var key = new NSString("public.png");
            item[key] = png;
        }
        _pasteboard.Items = new NSDictionary[] { item };
        return ClipboardStatus.Success;
    }
}
