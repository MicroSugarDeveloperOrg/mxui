using CoreGraphics;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的 <c>IMeasureCapability&lt;ImageSource&gt;</c>：用 <see cref="ImageDecoder"/>
/// （与 <see cref="ImageHandler"/> 渲染同一套解码器）量出图片的原始尺寸。
///
/// <para>
/// <b>单位</b>：<c>UIImage.Size</c> 本身就是<b>点（pt）</b> —— 对 @2x/@3x 资产
/// UIKit 已经按 scale 除过了，所以这里<b>不做</b>任何换算（与 Frame 同一单位口径，
/// 直接是 Core 的逻辑像素）。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在布局链上被调用；来源不存在/格式不支持/解码失败
/// 返回 <see cref="Size.Zero"/> —— 与"没注册"在调用方眼里同义）。
/// </para>
/// </summary>
public class ImageMeasurer : IMeasureCapability<ImageSource>
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(ImageSource source)
    {
        try
        {
            var decoded = ImageDecoder.TryDecode(source);
            if (decoded is null) return Size.Zero;

            return new Size(
                System.Math.Ceiling((double)decoded.Size.Width),
                System.Math.Ceiling((double)decoded.Size.Height));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<ImageSource>.Measure）。
            return Size.Zero;
        }
    }
}
