using IImageHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IImage"/> handler backed by an ArkUI Image node.
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<OhosArkUINode>>, IImageHandler, INativeImageHandler, IFocusSetter, IClipBoundsSetter
{
    private readonly Loader _loader;

    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);
    void IClipBoundsSetter.SetClipToBounds(bool clip) => PlatformView.View?.SetClipToBounds(clip);

    public ImageHandler() : base(ImageMapper, ImageCommandMapper) => _loader = new Loader(this);

    Size INativeImageHandler.NaturalSize => _loader.NaturalSize;

    public static IPropertyMapper<IImage, IImageHandler> ImageMapper =
        new PropertyMapper<IImage, IImageHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IImage.Source)] = MapSource,
            [nameof(IImage.Stretch)] = MapStretch,
        };

    public static ICommandMapper<IImage, IImageHandler> ImageCommandMapper =
        new CommandMapper<IImage, IImageHandler>(MxuiPlatformCommands.Default);

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.Image);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(IImage virtualView, PlatformView<OhosArkUINode> platformView) { }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _loader.Disconnect(() => platformView.View?.SetImage(null));
    }

    private static void MapSource(IImageHandler handler, IImage virtualView)
    {
        if (handler is ImageHandler { PlatformView: not null } image && virtualView is not null) image._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<OhosPixelMap>
    {
        // Packaged icons appear at once as well.
        protected override bool CanDecodeImmediately(NativeImageInput input)
        {
            if (input.Length is not null) return base.CanDecodeImmediately(input);
            using var stream = OhosImageData.Open(input.Source);
            return stream.Length <= ImmediateLength;
        }

        protected override OhosPixelMap Decode(NativeImageInput input)
        {
            if (input.Bytes is { } bytes) return HarmonyOSArkUI.DecodeImage(bytes);
            using var stream = OhosImageData.Open(input.Source);
            var encoded = new byte[stream.Length];
            stream.ReadExactly(encoded);
            return HarmonyOSArkUI.DecodeImage(encoded);
        }

        protected override void Show(OhosPixelMap? image) => GetNode(owner)?.SetImage(image);

        protected override Size Measure(OhosPixelMap image)
        {
            var density = GetNode(owner) is { } node && MxuiPlatformCommands.ResolveWindow(node)?.Density is > 0 and var value ? value : 1;
            return new(image.Width / density, image.Height / density);
        }
    }

    // Only the untyped interface returns null after disconnecting; the typed properties throw.
    private static OhosArkUINode? GetNode(IViewHandler handler) => (handler.PlatformView as PlatformView<OhosArkUINode>)?.View;

    private static void MapStretch(IImageHandler handler, IImage virtualView)
        => handler.PlatformView?.View?.SetImageStretch(virtualView.Stretch);
}
