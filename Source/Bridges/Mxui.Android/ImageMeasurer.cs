using Android.Graphics;
using Android.Widget;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的 <c>IMeasureCapability&lt;ImageSource&gt;</c>：用 <see cref="ImageDecoder"/>
/// （与 <see cref="ImageHandler"/> 渲染同一套解码器）量出图片的原始尺寸。
///
/// <para>
/// <b>换算链</b>：解码器给的是图片的<b>像素</b>尺寸；按本机 density 转回 dp
///（<c>Dpi.ToDp</c>，与 <c>Dpi.ToPx</c> 严格互逆）——
/// Core 的尺寸统一逻辑像素。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在布局链上被调用；来源不存在/格式不支持/解码失败
/// 返回 <see cref="Size.Zero"/> —— 与"没注册"在调用方眼里同义）。
/// </para>
/// </summary>
public class ImageMeasurer : IMeasureCapability<ImageSource>
{
    // 与 ImageHandler 渲染共用一套解码语义：static（进程生命周期，GdiFonts 同一风格），
    // 测量解码过的图渲染时直接命中，不重复解码。
    static readonly ImageDecoder Painter = new();

    /// <summary>离场 ImageView：只为借它的 Context 拿 density（同 TextMeasurer 的 scratch 模式）。</summary>
    static ImageView? _scratch;

    static ImageView ObtainScratch()
    {
        if (_scratch is { } scratch) return scratch;
        var context = AndroidContext.CurrentActivity
            ?? global::Android.App.Application.Context
            ?? throw new InvalidOperationException("No Android context for image measurement.");
        _scratch = new ImageView(context);
        return _scratch;
    }

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(ImageSource source)
    {
        try
        {
            var scratch = ObtainScratch();
            float density = Dpi.Of(scratch);

            // 刻意不用 scratch 的缓存视图解码 —— 直接走共享解码器，量与画同一份缓存。
            if (!Painter.TryGetBitmap(source, scratch.Context, out var bitmap)
                || bitmap is null)
                return Size.Zero;

            return new Size(Dpi.ToDp(bitmap.Width, density), Dpi.ToDp(bitmap.Height, density));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<ImageSource>.Measure）。
            return Size.Zero;
        }
    }
}
