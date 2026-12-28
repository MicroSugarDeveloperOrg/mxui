using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using MicroSugar.Mxui.Media;
using Windows.Storage.Streams;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.Image>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="IImage"/> 的 WinUI 落地：宿主 <see cref="Microsoft.UI.Xaml.Controls.Image"/>。
///
/// <para>
/// <b>Stretch → XAML Stretch 映射</b>：四个成员<b>一一对应</b>（当初给
/// <see cref="ImageStretch"/> 选名字时就是照着这套语义取的，零歧义直译）——
/// WinUI 是八桥里缩放语义最齐的平台（与 Android 并列）。
/// </para>
///
/// <para>
/// <b>Source 转换</b>：与 PanelHandler 的 ImageBrush 通路同一套规则
///（Path/Asset 经 <c>ImageUris</c> 换成<b>绝对</b> URI；内存态经 <c>ImageBytes.ToTempFile</c>
/// 落临时文件）—— 复用同一份寿命与降级规则。解码本身是 XAML 内部异步的，
/// 首帧前空白属平台行为。
/// </para>
///
/// <para>
/// <b>纯展示叶子</b>：无可订阅事件、无双向数据流 —— Connect/Disconnect 为空实现；
/// 解码失败静默为空白（契约见 <see cref="IImage"/>）。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经运行时验证</b>：与 ButtonHandler 同一条注记 —— 只有编译期检查。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<Microsoft.UI.Xaml.Controls.Image>>, IImageHander, INativeImageHandler
{
    public ImageHandler()
        : base(ImageMapper, ImageCommandMapper)
        => _loader = new Loader(this);

    private readonly Loader _loader;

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

    protected override PlatformView<Microsoft.UI.Xaml.Controls.Image> CreatePlatformElement()
    {
        var image = new Microsoft.UI.Xaml.Controls.Image();
        // handle 传 Zero（TextBlockHandler 同例）：句柄扩展在本桥不可用，布局不依赖它。
        return new PlatformView<Microsoft.UI.Xaml.Controls.Image>(image, nint.Zero, default!);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Image> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<Microsoft.UI.Xaml.Controls.Image> platformView)
        => _loader.Disconnect(() => { if (platformView.View is { } view) view.Source = null; });

    Size INativeImageHandler.NaturalSize => _loader.NaturalSize;

    /// <summary>
    /// XAML decodes on its own threads. A bitmap with an address only loads once it is drawn with a size, which an image
    /// without a size never is; one with a stream loads at once and says why it fails.
    /// </summary>
    private sealed class Loader(ImageHandler owner) : NativeImageLoader<BitmapImage>
    {
        protected override bool CanDecodeImmediately(NativeImageInput input) => false;
        protected override BitmapImage Decode(NativeImageInput input) => throw new NotSupportedException();

        protected override async Task<BitmapImage?> LoadAsync(NativeImageInput input, Func<bool> isCurrent)
        {
            using var stream = await Open(input);
            if (!isCurrent()) return null;
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            return bitmap;
        }

        private static async Task<IRandomAccessStream> Open(NativeImageInput input)
        {
            if (input.Bytes is { } bytes) return new MemoryStream(bytes, writable: false).AsRandomAccessStream();
            if (input.File is { } file) return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true).AsRandomAccessStream();
            if (input.Source.ToLocalFilePath() is not { Length: > 0 } path || !ImageUris.TryCreateSourceUri(path, out var address) || address.IsFile)
                throw new FileNotFoundException("The image file does not exist.", input.Source.Path ?? input.Source.Asset);
            return await RandomAccessStreamReference.CreateFromUri(address).OpenReadAsync();
        }

        protected override void Show(BitmapImage? image) { if (owner.PlatformView?.View is { } view) view.Source = image; }
        protected override Size Measure(BitmapImage image) => new(image.PixelWidth, image.PixelHeight); // XAML's natural size
    }

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is not ImageHandler { PlatformView: not null } handler) return;
        handler._loader.Load(virtualView);
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;

        // 四个成员一一对应（见类型注释）。
        var stretch = virtualView.Stretch switch
        {
            ImageStretch.None => Microsoft.UI.Xaml.Media.Stretch.None,
            ImageStretch.Fill => Microsoft.UI.Xaml.Media.Stretch.Fill,
            ImageStretch.UniformToFill => Microsoft.UI.Xaml.Media.Stretch.UniformToFill,
            _ => Microsoft.UI.Xaml.Media.Stretch.Uniform,
        };
        if (image.Stretch != stretch) image.Stretch = stretch;
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;
        double w = virtualView.Width;
        if (SizeDiffers(image.Width, w)) image.Width = w;
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;
        double h = virtualView.Height;
        if (SizeDiffers(image.Height, h)) image.Height = h;
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(image, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(image, rect.Y);
        if (SizeDiffers(image.Width, rect.Width)) image.Width = rect.Width;
        if (SizeDiffers(image.Height, rect.Height)) image.Height = rect.Height;
    }

    // WinUI 的 Width/Height 初值是 NaN（TextBlockHandler.SizeDiffers 同一条注释）。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Microsoft.UI.Xaml.Controls.Image? GetImage(IImageHander? handler)
        => handler?.PlatformView?.View as Microsoft.UI.Xaml.Controls.Image;
}
