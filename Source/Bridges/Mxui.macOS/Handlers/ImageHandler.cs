using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<AppKit.NSImageView>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="IImage"/> 的 macOS 落地：宿主 <see cref="AppKit.NSImageView"/>。
///
/// <para>
/// <b>Stretch → ImageScaling 映射</b>：None→<c>NSImageScaleNone</c>（1:1）、
/// Fill→<c>NSImageScaleAxesIndependently</c>、Uniform→<c>NSImageScaleProportionallyUpOrDown</c>、
/// <b>UniformToFill 降级为 ProportionallyUpOrDown</b>（AppKit 没有"等比铺满+裁剪"档位，
/// 能力矩阵已记录）。
/// </para>
///
/// <para>
/// <b>裁剪</b>：NSView 默认不裁，None 的"超出裁剪"与将来的 UniformToFill 依赖
/// layer 裁剪 —— 出生即 <c>WantsLayer = true</c> + <c>MasksToBounds = true</c>。
/// </para>
///
/// 自然尺寸来自已加载的图片。共享加载器负责调度、作废旧请求和报告失败。
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<NSImageView>>, IImageHander, INativeImageHandler
{
    public ImageHandler()
        : base(ImageMapper, ImageCommandMapper)
        => _loader = new Loader(this);

    private readonly Loader _loader;
    Size INativeImageHandler.NaturalSize => _loader.NaturalSize;

    public static IPropertyMapper<IImage, IImageHander> ImageMapper = new PropertyMapper<IImage, IImageHander>(ViewHandler.ViewMapper)
    {
        [nameof(IImage.Source)] = MapSource,
        [nameof(IImage.Stretch)] = MapStretch,

        [nameof(IImage.Width)] = MapWidth,
        [nameof(IImage.Height)] = MapHeight,
    };

    public static ICommandMapper<IImage, IImageHander> ImageCommandMapper = new CommandMapper<IImage, IImageHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<NSImageView> CreatePlatformElement()
    {
        var imageView = new NSImageView(new CGRect(0, 0, 100, 100))
        {
            // 裁剪依赖 layer（NSView 默认不裁）—— 出生写一次（见类型注释）。
            WantsLayer = true,
        };
        if (imageView.Layer is { } layer) layer.MasksToBounds = true;
        return new PlatformView<NSImageView>(imageView, imageView.Handle, imageView.Dispose);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<NSImageView> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<NSImageView> platformView)
        => _loader.Disconnect(() => { if (platformView.View is { } view) view.Image = null; });

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler handler) handler._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<NSImage>
    {
        // Packaged icons appear at once as well. They are in Resources, which is not the application's base directory.
        protected override bool CanDecodeImmediately(NativeImageInput input)
        {
            if (input.Length is not null) return base.CanDecodeImmediately(input);
            return (input.Source.Path ?? input.Source.Asset) is { } path && !Path.IsPathRooted(path) &&
                NSBundle.MainBundle.ResourcePath is { } root && new FileInfo(Path.Combine(root, path)) is { Exists: true, Length: <= ImmediateLength };
        }

        protected override NSImage Decode(NativeImageInput input)
        {
            using var pool = new NSAutoreleasePool();
            var path = input.Source.Path ?? input.Source.Asset;
            if (input.Bytes is null && path is not null && !Path.IsPathRooted(path))
            {
                if (NSImage.ImageNamed(path) is { } named) return Prepare(named);
                if (NSBundle.MainBundle.ResourcePath is { } root && File.Exists(Path.Combine(root, path)))
                    return FromBytes(File.ReadAllBytes(Path.Combine(root, path)));
            }
            return FromBytes(input.ReadAllBytes());
        }

        private static NSImage FromBytes(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var original = NSImage.FromStream(stream) ?? throw new InvalidDataException("Cannot decode the image.");
            return Prepare(original);
        }

        private static NSImage Prepare(NSImage original)
        {
            // AsCGImage may return a lazy representation. Materialize the pixels here,
            // preserving the original point size independently of the backing resolution.
            var rect = new CGRect(CGPoint.Empty, original.Size);
            using var source = original.AsCGImage(ref rect, null!, null!)
                ?? throw new InvalidDataException("The image has no bitmap representation.");
            using var space = CGColorSpace.CreateSrgb();
            using var bitmap = new CGBitmapContext(IntPtr.Zero, source.Width, source.Height, 8,
                checked(source.Width * 4), space, CGBitmapFlags.ByteOrder32Little | CGBitmapFlags.PremultipliedFirst);
            bitmap.DrawImage(new CGRect(0, 0, source.Width, source.Height), source);
            using var ready = bitmap.ToImage() ?? throw new InvalidDataException("Cannot rasterize the image.");
            return new NSImage(ready, original.Size);
        }

        protected override void Show(NSImage? image)
        {
            if (owner.PlatformView?.View is { } view) view.Image = image;
        }

        protected override Size Measure(NSImage image)
            => new(Math.Ceiling((double)image.Size.Width), Math.Ceiling((double)image.Size.Height));
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;

        var scaling = virtualView.Stretch switch
        {
            ImageStretch.None => NSImageScale.None,
            ImageStretch.Fill => NSImageScale.AxesIndependently,
            // UniformToFill 无对应档位 —— 降级 ProportionallyUpOrDown（能力矩阵已记录）。
            _ => NSImageScale.ProportionallyUpOrDown,
        };
        if (imageView.ImageScaling != scaling) imageView.ImageScaling = scaling;
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = imageView.Frame;
        if (frame.Width != w)
            imageView.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = imageView.Frame;
        if (frame.Height != h)
            imageView.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (imageView.Frame != frame) imageView.Frame = frame;
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static NSImageView? GetImageView(IImageHander? handler)
        => handler?.PlatformView?.View as NSImageView;
}
