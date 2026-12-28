using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<System.Windows.Forms.PictureBox>>;
// 与 ButtonHandler/TextBlockHandler 同一套别名约定：裸名 Size/Point 被 Core 抢走、
// System.Drawing.Image 与 Core 的 MicroSugar.Mxui.Image 控件撞名 —— 平台侧一律写全名。
using WinFormsSize = System.Drawing.Size;
using WinFormsPoint = System.Drawing.Point;

namespace MicroSugar.Mxui.WinForms;

/// <summary>
/// <see cref="IImage"/> 的 WinForms 落地：宿主 <see cref="System.Windows.Forms.PictureBox"/>。
///
/// <para>
/// <b>Stretch → SizeMode 映射</b>：None→<c>Normal</c>（1:1 左上，超出被裁 —— 与
/// <see cref="Media.ImageStretch.None"/> 的"不缩放、超出裁剪"逐字一致）、Fill→<c>StretchImage</c>、
/// Uniform→<c>Zoom</c>；<b>UniformToFill 降级为 Zoom</b>（PictureBox 没有"等比铺满+裁剪"
/// 的档位，能力矩阵已记录）。解码经 <see cref="ImagePainter"/>（与 ImageBrush 背景通路
/// 同一个类、同一套缓存），失败静默为空白（契约见 <see cref="IImage"/>：纯展示叶子）。
/// </para>
///
/// <para>
/// <b>量与画同源</b>：<see cref="ImageMeasurer"/> 用同一个 <see cref="ImagePainter"/>
/// 解码 —— 自然尺寸与渲染来自同一份解码结果。
/// </para>
///
/// <para>
/// <b>纯展示叶子</b>：无可订阅事件、无双向数据流 —— Connect/Disconnect 是空实现
///（基类抽象成员必须显式落空）。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<PictureBox>>, IImageHander, INativeImageHandler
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

    protected override PlatformView<PictureBox> CreatePlatformElement()
    {
        var pictureBox = new PictureBox();
        return new PlatformView<PictureBox>(pictureBox, pictureBox.Handle, pictureBox.Dispose);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<PictureBox> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<PictureBox> platformView)
    {
        // 平台视图会被 Dispose、解码缓存归零 —— handler 会被复用，别把"上一张图"带过去。
        _loader.Disconnect(() => { if (platformView.View is { IsDisposed: false } box) box.Image = null; });
    }

    Size INativeImageHandler.NaturalSize => _loader.NaturalSize;

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<System.Drawing.Bitmap>
    {
        protected override System.Drawing.Bitmap Decode(NativeImageInput input) => ImagePainter.DecodeBitmap(input.ReadAllBytes());
        protected override void Show(System.Drawing.Bitmap? image) { if (owner.PlatformView?.View is { IsDisposed: false } box) box.Image = image; }
        // One pixel of the picture is one pixel of the display.
        protected override Size Measure(System.Drawing.Bitmap image)
        {
            var scale = owner.PlatformView?.View is { } box ? Dpi.Scale(box) : 1;
            return new Size(image.Width / scale, image.Height / scale);
        }
    }

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is not ImageHandler { PlatformView: not null } handler) return;
        handler._loader.Load(virtualView);
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var pictureBox = GetPictureBox(viewHandler);
        if (pictureBox is null) return;

        var sizeMode = virtualView.Stretch switch
        {
            Media.ImageStretch.None => PictureBoxSizeMode.Normal,
            Media.ImageStretch.Fill => PictureBoxSizeMode.StretchImage,
            // UniformToFill 无对应档位 —— 降级 Zoom（能力矩阵已记录）。
            _ => PictureBoxSizeMode.Zoom,
        };
        if (pictureBox.SizeMode != sizeMode) pictureBox.SizeMode = sizeMode;
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var pictureBox = GetPictureBox(viewHandler);
        if (pictureBox is null) return;
        int w = Dpi.ToDevice(pictureBox, virtualView.Width);
        if (pictureBox.Width != w) pictureBox.Width = w;
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var pictureBox = GetPictureBox(viewHandler);
        if (pictureBox is null) return;
        int h = Dpi.ToDevice(pictureBox, virtualView.Height);
        if (pictureBox.Height != h) pictureBox.Height = h;
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var pictureBox = GetPictureBox(viewHandler);
        if (pictureBox is null) return;

        int x = Dpi.ToDevice(pictureBox, rect.X);
        int y = Dpi.ToDevice(pictureBox, rect.Y);
        int w = Dpi.ToDevice(pictureBox, rect.Width);
        int h = Dpi.ToDevice(pictureBox, rect.Height);
        if (pictureBox.Location != new WinFormsPoint(x, y)) pictureBox.Location = new WinFormsPoint(x, y);
        if (pictureBox.Size != new WinFormsSize(w, h)) pictureBox.Size = new WinFormsSize(w, h);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static PictureBox? GetPictureBox(IImageHander? handler)
        => handler?.PlatformView?.View as PictureBox;
}
