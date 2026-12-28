using Bitmap = global::Android.Graphics.Bitmap;
using BitmapFactory = global::Android.Graphics.BitmapFactory;
using Android.Views;
using Android.Widget;
using MicroSugar.Mxui.Media;
using AView = global::Android.Views.View;
using IImageHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IImage, MicroSugar.Mxui.PlatformView<Android.Widget.ImageView>>;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// <see cref="IImage"/> 的 Android 落地：宿主 <c>ImageView</c>。
///
/// <para>
/// <b>Stretch → ScaleType 映射</b>：None→<c>Center</c>（1:1 居中、超出裁剪）、
/// Fill→<c>FitXY</c>、Uniform→<c>FitCenter</c>、UniformToFill→<c>CenterCrop</c> ——
/// 四档一一对应，Android 是八桥里缩放语义最齐的平台之一。
/// </para>
/// </summary>
public class ImageHandler : ViewHandler<IImage, PlatformView<ImageView>>, IImageHander, INativeImageHandler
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

    // 上游是平台级 mapper（SetFrame 在里面，含安全区换算）—— Button/TextBox 同款。
    public static ICommandMapper<IImage, IImageHander> ImageCommandMapper = new CommandMapper<IImage, IImageHander>(MxuiPlatformCommands.Default)
    {
    };

    protected override PlatformView<ImageView> CreatePlatformElement()
    {
        var context = AndroidContext.CurrentActivity
            ?? throw new InvalidOperationException(
                "AndroidContext.CurrentActivity is null. " +
                "Ensure MainActivity.OnCreate sets it before constructing views.");

        var imageView = new ImageView(context);
        return new PlatformView<ImageView>(imageView, nint.Zero, imageView.Dispose);
    }

    // 纯展示叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(IImage virtualView, PlatformView<ImageView> platformView)
    {
    }

    protected override void DisconnectHandler(IImage virtualView, PlatformView<ImageView> platformView)
        => _loader.Disconnect(() => platformView.View?.SetImageDrawable(null));

    static void MapSource(IImageHander viewHandler, IImage virtualView)
    {
        if (viewHandler is ImageHandler { PlatformView: not null } handler && virtualView is not null)
            handler._loader.Load(virtualView);
    }

    private sealed class Loader(ImageHandler owner) : NativeImageLoader<Bitmap>
    {
        // Packaged icons appear at once as well; the package knows their size without unpacking them.
        protected override bool CanDecodeImmediately(NativeImageInput input)
        {
            if (input.Length is not null) return base.CanDecodeImmediately(input);
            using var stream = AndroidImageCodec.OpenSource(input.Source);
            return stream is global::Android.Runtime.InputStreamInvoker { BaseInputStream: { } packaged } && packaged.Available() <= ImmediateLength;
        }

        protected override Bitmap Decode(NativeImageInput input)
        {
            try
            {
                using var stream = input.Bytes is { } bytes
                    ? new MemoryStream(bytes, writable: false)
                    : AndroidImageCodec.OpenSource(input.Source);
                return BitmapFactory.DecodeStream(stream)
                    ?? throw new InvalidDataException("Android could not decode the image.");
            }
            catch (Java.IO.IOException error)
            {
                throw new IOException("Android could not open the image.", error);
            }
        }

        protected override void Show(Bitmap? image)
        {
            if (GetImageView(owner) is not { } view) return;
            if (image is null) view.SetImageDrawable(null);
            else view.SetImageBitmap(image);
        }

        protected override Size Measure(Bitmap image)
        {
            var density = Dpi.Of(GetImageView(owner));
            return new Size(Dpi.ToDp(image.Width, density), Dpi.ToDp(image.Height, density));
        }
    }

    static void MapStretch(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;

        // ⚠️ 全限定 + 绑定命名：Java 的 FIT_XY 在 .NET 绑定里叫 FitXy；
        // ScaleType 是 ImageView 的嵌套类型，switch 臂里必须写全名；
        // 取值/赋值是方法形态 GetScaleType()/SetScaleType()（绑定没生成属性）。
        var scaleType = virtualView.Stretch switch
        {
            ImageStretch.None => ImageView.ScaleType.Center,
            ImageStretch.Fill => ImageView.ScaleType.FitXy,
            ImageStretch.UniformToFill => ImageView.ScaleType.CenterCrop,
            _ => ImageView.ScaleType.FitCenter,
        };
        if (imageView.GetScaleType() != scaleType) imageView.SetScaleType(scaleType);
    }

    // 注意：Width / Height 的"最终落点"是 SetFrame（见 MxuiPlatformCommands），
    // 这两个映射只在 SetFrame 尚未跑过时提供初值 —— 换算与 LayoutParameters 克隆的
    // 逐条理由见 ButtonHandler.MapWidth/MapHeight 与 TextBoxHandler 同名方法的注释。
    static void MapWidth(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;
        ApplyWidth(imageView, virtualView.Width);
    }

    static void MapHeight(IImageHander viewHandler, IImage virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var imageView = GetImageView(viewHandler);
        if (imageView is null) return;
        ApplyHeight(imageView, virtualView.Height);
    }

    static void ApplyWidth(AView view, double logicalWidth)
    {
        int w = Dpi.ToPx(logicalWidth, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumWidth(w);
            return;
        }
        if (lp.Width == w) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Width = w },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Width = w },
            _ => new ViewGroup.LayoutParams(w, lp.Height),
        };
    }

    static void ApplyHeight(AView view, double logicalHeight)
    {
        int h = Dpi.ToPx(logicalHeight, view);
        var lp = view.LayoutParameters;
        if (lp is null)
        {
            view.SetMinimumHeight(h);
            return;
        }
        if (lp.Height == h) return;

        view.LayoutParameters = lp switch
        {
            FrameLayout.LayoutParams flp => new FrameLayout.LayoutParams(flp) { Height = h },
            ViewGroup.MarginLayoutParams mlp => new ViewGroup.MarginLayoutParams(mlp) { Height = h },
            _ => new ViewGroup.LayoutParams(lp.Width, h),
        };
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static ImageView? GetImageView(IImageHander? handler)
        => handler?.PlatformView?.View as ImageView;
}
