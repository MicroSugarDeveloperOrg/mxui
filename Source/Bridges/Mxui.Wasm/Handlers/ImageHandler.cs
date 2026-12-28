using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="IImage"/> 的 Wasm 落地：在固定的 div 容器内显示加载完成的 img 元素。
///
/// <para>
/// <b>Stretch → object-fit 映射</b>：CSS 的 <c>object-fit</c> 与
/// <see cref="ImageStretch"/> 四值<b>逐字对应</b>（none/fill/contain/cover）——
/// 浏览器是八桥里缩放语义最齐的平台（与 WinUI/Android 并列）。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<JSObject>>, IImageHander, INativeImageHandler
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

    // Keep layout and input on a stable host. Each request owns a detached img
    // until the shared loader accepts its result. A picture parent would
    // restart resource selection after the temporary blob URL was revoked.
    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var host = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(host, "position", "absolute");
        DomApiInterop.SetStyle(host, "overflow", "hidden");
        return new PlatformView<JSObject>(host, nint.Zero, host.Dispose);
    }

    protected override void ConnectHandler(IImage virtualView, PlatformView<JSObject> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<JSObject> platformView)
        => _loader.Disconnect(() => { if (platformView.View is { } view) NativeImageDom.Show(view, null); });

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler { PlatformView: not null } handler && virtualView is not null)
            handler._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<JSObject>
    {
        protected override bool CanDecodeImmediately(NativeImageInput input) => false;

        protected override JSObject Decode(NativeImageInput input)
            => throw new NotSupportedException("Browser images load asynchronously.");

        protected override async Task<JSObject?> LoadAsync(NativeImageInput input, Func<bool> isCurrent)
        {
            if (input.Bytes is { } bytes)
                return await BrowserImageCodec.OpenImage(bytes)
                    ?? throw new InvalidDataException("The browser could not decode the image.");

            var url = CssImageText.ToWasmImageUrl(input.Source)
                ?? throw new FileNotFoundException("Missing image URL.");
            if (await NativeImageDom.Open(url) is { } image) return image;
            if (Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "https" or "http")
                throw new System.Net.Http.HttpRequestException("The browser could not load the image.");
            throw new IOException("The browser could not open the image.");
        }

        protected override void Show(JSObject? image)
        {
            if (GetElement(owner) is { } view) NativeImageDom.Show(view, image);
        }

        protected override Size Measure(JSObject image)
            => new Size(image.GetPropertyAsInt32("naturalWidth"), image.GetPropertyAsInt32("naturalHeight"));
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var img = GetElement(viewHandler);
        if (img is null) return;

        // object-fit 与 ImageStretch 四值逐字对应（见类型注释）。
        var fit = virtualView.Stretch switch
        {
            ImageStretch.None => "none",
            ImageStretch.Fill => "fill",
            ImageStretch.UniformToFill => "cover",
            _ => "contain",
        };
        if (DomApiInterop.GetStyle(img, "object-fit") != fit)
            DomApiInterop.SetStyle(img, "object-fit", fit);
    }

    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var img = GetElement(viewHandler);
        if (img is null) return;
        var w = $"{virtualView.Width}px";
        if (DomApiInterop.GetStyle(img, "width") != w)
            DomApiInterop.SetStyle(img, "width", w);
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var img = GetElement(viewHandler);
        if (img is null) return;
        var h = $"{virtualView.Height}px";
        if (DomApiInterop.GetStyle(img, "height") != h)
            DomApiInterop.SetStyle(img, "height", h);
    }

    static void MapSetFrame(IImageHander viewHandler, IImage virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var img = GetElement(viewHandler);
        if (img is null) return;

        var left = $"{rect.X}px";
        var top = $"{rect.Y}px";
        var width = $"{rect.Width}px";
        var height = $"{rect.Height}px";

        if (DomApiInterop.GetStyle(img, "left") != left) DomApiInterop.SetStyle(img, "left", left);
        if (DomApiInterop.GetStyle(img, "top") != top) DomApiInterop.SetStyle(img, "top", top);
        if (DomApiInterop.GetStyle(img, "width") != width) DomApiInterop.SetStyle(img, "width", width);
        if (DomApiInterop.GetStyle(img, "height") != height) DomApiInterop.SetStyle(img, "height", height);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static JSObject? GetElement(IImageHander? handler)
        => handler?.PlatformView?.View;
}

internal static partial class NativeImageDom
{
    [JSImport("openNativeImage", "mxui")]
    internal static partial Task<JSObject?> Open(string url);

    [JSImport("showNativeImage", "mxui")]
    internal static partial void Show(JSObject host, JSObject? image);
}
