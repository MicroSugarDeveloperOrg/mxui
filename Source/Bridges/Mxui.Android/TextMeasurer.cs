using Android.Graphics;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.Android;

/// <summary>
/// Android 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用 <c>TextPaint</c>（单行）
/// 与 <c>StaticLayout</c>（折行）量出文字的实际尺寸 ——
/// 与 <see cref="TextBlockHandler"/> 渲染文字用的是<b>同一个排版引擎</b>
///（TextView 内部就是 Paint + StaticLayout），字体/字号换算也同一份 <see cref="Dpi"/>。
///
/// <para>
/// <b>量与画同源</b>：默认字体取自一个离场 <c>TextView</c> 的主题 Typeface/字号
///（即"不干预"时真正渲染的那个）；<see cref="FontDescriptor.FontFamily"/> 为 null 时
/// 同样用主题族打底。测量侧忽略 Trimming（省略是绘制期行为，不改自然尺寸），
/// 但 MaxLines 计入（渲染侧会截行）。
/// </para>
///
/// <para>
/// <b>换算</b>：内部设备像素（px），出口转 dp（<c>Dpi.ToDp</c>，与
/// <c>Dpi.ToPx</c> 严格互逆）—— Core 的尺寸统一逻辑像素。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <summary>离场 TextView：借它的主题 Typeface/字号表达"平台默认字体"。</summary>
    static global::Android.Widget.TextView? _scratch;

    static global::Android.Widget.TextView ObtainScratch()
    {
        if (_scratch is { } scratch) return scratch;
        var context = AndroidContext.CurrentActivity
            ?? global::Android.App.Application.Context
            ?? throw new InvalidOperationException("No Android context for text measurement.");
        _scratch = new global::Android.Widget.TextView(context);
        return _scratch;
    }

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            var scratch = ObtainScratch();
            float density = Dpi.Of(scratch);

            using var paint = new TextPaint(PaintFlags.AntiAlias)
            {
                Density = density,
            };
            ApplyFont(paint, request.Style, scratch);

            var wrap = request.Wrapping == TextLayoutWrapping.Wrap
                && !double.IsPositiveInfinity(request.Constraint.Width);

            if (!wrap)
            {
                // 单行：宽 = MeasureText，高 = 字体度量行高。
                var singleWidth = (int)System.Math.Ceiling(paint.MeasureText(request.Text));
                var metrics = new Paint.FontMetrics();
                paint.GetFontMetrics(metrics);
                var singleHeight = (int)System.Math.Ceiling(metrics.Descent - metrics.Ascent);
                var lineHeight = request.LineHeight is { } lh
                    ? (float)Dpi.ToPx(lh, density) : singleHeight;
                return new Size(Dpi.ToDp(singleWidth, density), Dpi.ToDp((int)System.Math.Ceiling(lineHeight), density));
            }

            // 折行：StaticLayout（与 TextView 同一排版器），行数上限计入 MaxLines。
            var widthPx = Dpi.ToPx(request.Constraint.Width, density);
            var builder = StaticLayout.Builder.Obtain(request.Text, 0, request.Text.Length, paint, System.Math.Max(1, widthPx))
                .SetAlignment(global::Android.Text.Layout.Alignment.AlignNormal!);
            if (request.LineHeight is { } requestedLineHeight)
            {
                var naturalMetrics = new Paint.FontMetrics();
                paint.GetFontMetrics(naturalMetrics);
                var natural = naturalMetrics.Descent - naturalMetrics.Ascent;
                builder.SetLineSpacing((float)(Dpi.ToPx(requestedLineHeight, density) - natural), 1f);
            }
            using var layout = builder.Build();

            var lines = layout.LineCount;
            var visible = request.MaxLines is { } maxLines ? System.Math.Min(lines, maxLines) : lines;
            var heightPx = visible > 0 ? layout.GetLineTop(visible) - layout.GetLineTop(0) : 0;
            var widthContent = 0;
            for (var line = 0; line < visible; line++)
                widthContent = System.Math.Max(widthContent, (int)System.Math.Ceiling(layout.GetLineWidth(line)));

            return new Size(Dpi.ToDp(widthContent, density), Dpi.ToDp(heightPx, density));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }

    /// <summary>
    /// 描述符 → TextPaint 字体：默认实例用主题 Typeface/字号（量与画的"默认"同源），
    /// 否则族名 null 时以主题族打底、字号换算成 px、粗斜映射 TypefaceStyle。
    /// </summary>
    static void ApplyFont(TextPaint paint, FontDescriptor style, global::Android.Widget.TextView scratch)
    {
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            paint.SetTypeface(scratch.Typeface);
            paint.TextSize = scratch.TextSize;
            return;
        }

        var typefaceStyle = (style.Weight == FontWeight.Bold, style.Style == FontStyle.Italic) switch
        {
            (true, true) => TypefaceStyle.BoldItalic,
            (true, false) => TypefaceStyle.Bold,
            (false, true) => TypefaceStyle.Italic,
            _ => TypefaceStyle.Normal,
        };
        paint.SetTypeface(AndroidFonts.Create(style));
        paint.TextSize = Dpi.ToPx(style.FontSize, scratch);
    }
}
