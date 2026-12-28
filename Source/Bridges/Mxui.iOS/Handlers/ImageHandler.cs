using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<UIKit.UIImageView>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="IImage"/> 的 iOS 落地：宿主 <see cref="UIKit.UIImageView"/>。
///
/// <para>
/// <b>Stretch → ContentMode 映射</b>：None→<c>Center</c>（1:1 居中、超出裁剪）、
/// Fill→<c>ScaleToFill</c>、Uniform→<c>ScaleAspectFit</c>、UniformToFill→<c>ScaleAspectFill</c>
/// —— 四档一一对应。<see cref="UIKit.UIView.ClipsToBounds"/> 出生即置 true：
/// Center / AspectFill 的"超出裁剪"语义依赖它（UIView 默认不裁）。
/// </para>
///
/// 自然尺寸来自已加载的图片。共享加载器负责调度、作废旧请求和报告失败。
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<UIImageView>>, IImageHander, INativeImageHandler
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

    protected override PlatformView<UIImageView> CreatePlatformElement()
    {
        var imageView = new UIImageView();
        // Center / AspectFill 的"超出裁剪"语义依赖它（UIView 默认不裁）—— 出生写一次。
        imageView.ClipsToBounds = true;
        return new PlatformView<UIImageView>(imageView, imageView.Handle.Handle, imageView.Dispose);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<UIImageView> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<UIImageView> platformView)
        => _loader.Disconnect(() => { if (platformView.View is { } view) view.Image = null; });

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler handler) handler._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<UIImage>
    {
        protected override UIImage Decode(NativeImageInput input)
        {
            using var pool = new NSAutoreleasePool();
            if (input.Bytes is { } bytes)
            {
                using var data = NSData.FromArray(bytes);
                using var original = UIImage.LoadFromData(data) ?? throw new InvalidDataException("Cannot decode the image.");
                return Prepare(original);
            }

            var path = input.Source.Path ?? input.Source.Asset;
            var file = input.File;
            if (path is not null && !Path.IsPathRooted(path))
            {
                if (UIImage.FromBundle(path) is { } named) return Prepare(named);
                if (NSBundle.MainBundle.ResourcePath is { } root && File.Exists(Path.Combine(root, path)))
                    file = Path.Combine(root, path);
            }
            if (file is null) throw new FileNotFoundException("The image file does not exist.", path);

            // Preserve UIKit's filename-dependent scale (for example, @2x).
            using var image = UIImage.FromFile(file);
            if (image is null)
            {
                // UIKit reports both unreadable and malformed files as nil.
                using var readable = File.OpenRead(file);
                throw new InvalidDataException("Cannot decode the image.");
            }
            return Prepare(image);
        }

        private static UIImage Prepare(UIImage original)
            => original.GetImageByPreparingForDisplay()
                ?? throw new InvalidDataException("Cannot prepare the image for display.");

        protected override void Show(UIImage? image)
        {
            if (owner.PlatformView?.View is { } view) view.Image = image;
        }

        protected override Size Measure(UIImage image)
            => new(Math.Ceiling((double)image.Size.Width), Math.Ceiling((double)image.Size.Height));
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;

        var mode = virtualView.Stretch switch
        {
            ImageStretch.None => UIViewContentMode.Center,
            ImageStretch.Fill => UIViewContentMode.ScaleToFill,
            ImageStretch.UniformToFill => UIViewContentMode.ScaleAspectFill,
            _ => UIViewContentMode.ScaleAspectFit,
        };
        if (imageView.ContentMode != mode) imageView.ContentMode = mode;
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
    static UIImageView? GetImageView(IImageHander? handler)
        => handler?.PlatformView?.View as UIImageView;
}
