using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// WinUI 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用一个<b>脱离视觉树</b>的
/// <see cref="Microsoft.UI.Xaml.Controls.TextBlock"/> 按请求配置好后同步
/// <c>Measure</c>，取 <c>DesiredSize</c>。
///
/// <para>
/// <b>量与画同源由构造保证</b>：本测量与 <see cref="TextBlockHandler"/> 消费的是
/// <b>同一个控件类型、同一套属性映射</b>（XAML 的测量引擎与渲染引擎本就是同一套）——
/// 配置逻辑与 handler 的 Map* 逐条对应，改一边必须同步另一边。
/// </para>
///
/// <para>
/// <b>单位是 DIP</b>：XAML 的 DesiredSize 就是逻辑像素（与 Core 同单位），
/// 本桥没有任何换算。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// 只能在 UI 线程用 —— Core 布局本来就跑在 UI 线程上。
/// 脱离视觉树 Measure 对 TextBlock 成立（无模板、无父级依赖），是 XAML 测量的常规做法。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <summary>测量专用的离场 TextBlock（不挂进任何视觉树），复用省去反复建对象。</summary>
    static Microsoft.UI.Xaml.Controls.TextBlock? _scratch;

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            var textBlock = _scratch ??= new Microsoft.UI.Xaml.Controls.TextBlock();
            Configure(textBlock, request);

            // 约束直接进 XAML 测量：宽 ∞ 用 PositiveInfinity（XAML 的 Size 同语义）。
            textBlock.Measure(new Windows.Foundation.Size(
                double.IsPositiveInfinity(request.Constraint.Width) ? double.PositiveInfinity : request.Constraint.Width,
                double.PositiveInfinity));
            return new Size(textBlock.DesiredSize.Width, textBlock.DesiredSize.Height);
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }

    /// <summary>
    /// 与 <see cref="TextBlockHandler"/> 的 Map* 逐条对应的测量配置（见类型注释）。
    /// 对齐/省略/换行/行数/行高都影响测量，全部如实设；Direction/Language 不影响
    /// DIP 尺寸，测量侧忽略。
    /// </summary>
    static void Configure(Microsoft.UI.Xaml.Controls.TextBlock textBlock, TextLayoutRequest request)
    {
        var style = request.Style;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            textBlock.ClearValue(TextBlock.FontFamilyProperty);
            textBlock.ClearValue(TextBlock.FontSizeProperty);
            textBlock.ClearValue(TextBlock.FontWeightProperty);
            textBlock.ClearValue(TextBlock.FontStyleProperty);
        }
        else
        {
            textBlock.FontFamily = WinUIFonts.Resolve(style) is { } family
                ? new Microsoft.UI.Xaml.Media.FontFamily(family)
                : textBlock.FontFamily;
            textBlock.FontSize = style.FontSize;
            textBlock.FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(999, Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight)) };
            textBlock.FontStyle = style.Style == FontStyle.Italic
                ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;
        }

        textBlock.TextWrapping = request.Wrapping == TextLayoutWrapping.Wrap
            ? Microsoft.UI.Xaml.TextWrapping.Wrap : Microsoft.UI.Xaml.TextWrapping.NoWrap;
        textBlock.TextTrimming = request.Trimming switch
        {
            TextLayoutTrimming.CharacterEllipsis => TextTrimming.CharacterEllipsis,
            TextLayoutTrimming.WordEllipsis => TextTrimming.WordEllipsis,
            _ => TextTrimming.None,
        };
        if (request.MaxLines is { } maxLines) textBlock.MaxLines = maxLines;
        if (request.LineHeight is { } lineHeight)
        {
            textBlock.LineHeight = lineHeight;
            textBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        }
        textBlock.Text = request.Text;
    }
}
