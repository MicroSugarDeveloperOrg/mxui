using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// Wasm 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：把请求交给 mxui.js 的 <c>measureTextBlock</c>，
/// 用一个<b>隐藏的真实 div</b> 让浏览器排版引擎量出尺寸。
///
/// <para>
/// <b>量与画同源由构造保证</b>：<see cref="TextBlockHandler"/> 渲染的宿主就是一个 div ——
/// 同一个排版引擎、同一套字体解析、同一条折行逻辑。不用 <c>canvas.measureText</c> 的原因：
/// 它只给单行度量，折行得自己抄浏览器的断行算法，两套实现必然漂移。
/// </para>
///
/// <para>
/// <b>与渲染侧的纪律对齐</b>：Trimming/MaxLines 不参与测量（渲染侧它们只影响
/// "画进盒子里的样子"，不改变内容的自然尺寸；handler 的省略态也是浏览器在绘制期做的）。
/// </para>
///
/// <para>
/// <b>单位是 CSS px</b>：浏览器布局返回的就是逻辑像素（与 Core 同单位），无换算。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// <c>offsetWidth/Height</c> 读取会强制同步排版，<c>JSImport</c> 是同步互操作 —— 整条链同步。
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
            // 完整 font 简写与 Render 桥 drawing.js 的拼法同一格式（family 缺省 = sans-serif）。
            // 默认实例传空串 = 浏览器默认字体（与 handler"默认实例不写字体"同义 ——
            // 真正的同源：渲染侧和测量侧都用页面默认字体）。
            var fontCss = FontFamilyResolver.UsesNativeDefault(request.Style)
                ? string.Empty
                : $"{(request.Style.Style == FontStyle.Italic ? "italic " : "")}" +
                  $"{(request.Style.Weight.ToOpenTypeWeight().ToString(System.Globalization.CultureInfo.InvariantCulture) + " ")}" +
                  $"{request.Style.FontSize:0.###}px " +
                  $"{WasmFonts.FamilyList(request.Style) ?? "sans-serif"}";

            var wrap = request.Wrapping == TextLayoutWrapping.Wrap;
            var maxWidth = wrap ? request.Constraint.Width : double.PositiveInfinity;

            var measured = DomApiInterop.MeasureTextBlock(request.Text, fontCss, wrap, maxWidth,
                request.LineHeight is { } lineHeight ? $"{lineHeight:0.###}px" : string.Empty);
            return new Size(measured[0], measured[1]);
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }
}
