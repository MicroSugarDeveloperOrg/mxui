using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// iOS 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用 <c>NSString</c> 度量 API 量出文字的实际尺寸 ——
/// 与 <see cref="TextBlockHandler"/> 渲染文字用的是<b>同一个字体构造函数</b>
///（默认字体同取系统字体），UIKit 的度量与渲染是同一套引擎。
///
/// <para>
/// <b>量与画的纪律对齐</b>：Trimming/MaxLines 参与高度收敛的方式与渲染一致 ——
/// 渲染侧行数由 NumberOfLines 截（MaxLines 显式给出时优先），测量侧高度同样按
/// MaxLines × 字体行高封顶；省略号本身不改变"自然尺寸"（它是绘制期裁剪）。
/// </para>
///
/// <para>
/// <b>单位是点（pt）</b>：UIKit 度量返回的就是逻辑像素（与 Core 同单位），无换算。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            using var text = new NSString(request.Text);
            var attrs = new UIStringAttributes { Font = BuildFont(request.Style) };
            var lineHeight = attrs.Font.LineHeight;

            var wrap = request.Wrapping == TextLayoutWrapping.Wrap
                && !double.IsPositiveInfinity(request.Constraint.Width);

            CGSize measured;
            if (!wrap)
            {
                // 单行：自然宽度。
                measured = text.GetSizeUsingAttributes(attrs);
            }
            else
            {
                // 折行：UsesLineFragmentOrigin 才会按可用宽折行并给整块高度。
                measured = text.GetBoundingRect(
                    new CGSize((nfloat)request.Constraint.Width, nfloat.MaxValue),
                    NSStringDrawingOptions.UsesLineFragmentOrigin,
                    attrs, null).Size;
            }

            double height = (double)measured.Height;
            if (request.MaxLines is { } maxLines)
                height = System.Math.Min(height, maxLines * lineHeight);
            // LineHeight 测量侧忽略：渲染侧（UILabel 没映射行高，要走段落样式）不消费它 —— 降级一致。

            return new Size(
                System.Math.Ceiling((double)measured.Width),
                System.Math.Ceiling((double)height));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }

    private static UIFont BuildFont(FontDescriptor style) => FontFamilyResolver.UsesNativeDefault(style)
        ? AppleFonts.WithFallbacks(AppleFonts.SystemFont(UIFont.SystemFontSize), style)
        : AppleFonts.CreateUIKitFont(style);
}
