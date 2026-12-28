using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Media;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Image>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="IImage"/> 的 GTK3 落地：宿主 <see cref="Gtk.Image"/>。
///
/// <para>
/// <b>Stretch 全降级</b>：Gtk.Image 没有缩放语义（永远按 Pixbuf 原始尺寸显示，
/// 超出分配区的部分由容器裁剪）—— 四档在本桥全部呈现为"1:1 + 裁剪"
///（即 <see cref="ImageStretch.None"/> 的语义），能力矩阵已记录。
/// 要精确落地 Fill/Uniform/UniformToFill 需换 cairo 自绘（ImageProjection 的数学
/// 现成），是后续工作。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<Native.Gtk.Image>>, IImageHander, INativeImageHandler
{
    private readonly Loader _loader;

    public ImageHandler() : base(ImageMapper, ImageCommandMapper) => _loader = new Loader(this);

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

    protected override PlatformView<Native.Gtk.Image> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var image = new Native.Gtk.Image();
        return new GtkPlatformView<Native.Gtk.Image>(image);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<Native.Gtk.Image> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<Native.Gtk.Image> platformView)
        => _loader.Disconnect(() => platformView.View?.Clear());

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler { PlatformView: not null } handler && virtualView is not null)
            handler._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<Native.Pixbuf>
    {
        protected override Native.Pixbuf Decode(NativeImageInput input)
        {
            using var stream = new MemoryStream(input.ReadAllBytes(), writable: false);
            return new Native.Pixbuf(stream);
        }

        protected override void Show(Native.Pixbuf? image)
        {
            if (GetImage(owner) is not { } view) return;
            if (image is null) view.Clear();
            else view.Pixbuf = image;
        }

        protected override Size Measure(Native.Pixbuf image)
            => GetImage(owner) is { } view
                ? new Size(Dpi.ToDip(image.Width, view), Dpi.ToDip(image.Height, view))
                : Size.Zero;
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        // 全降级：Gtk.Image 没有缩放语义（见类型注释）。键收下、无平台动作。
        // 若将来精确落地，落点是 cairo 自绘（ImageProjection 数学现成）。
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;
        int w = Dpi.ToPixel(virtualView.Width, image);
        Native.Gtk.WidgetLayout.Width(image.Handle, w);
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;
        int h = Dpi.ToPixel(virtualView.Height, image);
        Native.Gtk.WidgetLayout.Height(image.Handle, h);
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var image = GetImage(viewHandler);
        if (image is null) return;

        // ① 尺寸；② 位置转交能力查询 —— 与 TextBlockHandler.MapSetFrame 完全同构
        //（逐条理由见那边的注释）。
        Native.Abi.gtk_widget_set_size_request(image.Handle, Dpi.ToPixel(rect.Width, image), Dpi.ToPixel(rect.Height, image));
        GtkFrameHosts.From(GtkPeers.Parent(image))?.SetChildFrame(image, rect);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Image? GetImage(IImageHander? handler)
        => handler?.PlatformView.Peer<Image>();
}
