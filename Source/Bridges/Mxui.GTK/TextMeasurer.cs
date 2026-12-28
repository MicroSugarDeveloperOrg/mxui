using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// GTK3 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用 Pango 量出文字的实际尺寸 ——
/// 与 <see cref="TextBlockHandler"/> 渲染文字用的是<b>同一个引擎、同一套字体语义</b>
/// （默认字体同取主题 <c>Settings.FontName</c>；配置语义与 GTK4 侧
/// <c>TextMeasurer</c>/<c>Gtk4TextLayout.Configure</c> 逐条对应，两桥不各拼一套）。
///
/// <para>
/// <b>单位</b>：Pango 的 <c>GetPixelSize</c>（布局像素）就是 GTK 的应用像素 ——
/// 而 GTK 应用像素在 Windows 分数缩放下是<b>物理像素</b>（与几何侧 <c>Dpi.ToPixel</c>
/// 同一套单位）。所以 <see cref="Measure"/> 在边界上把逻辑像素换算成应用像素
///（字号/约束/行高一起换），出口再用 <see cref="Dpi.ToDip"/> 换回。
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// 只能在 GTK 主线程用 —— Core 布局本来就跑在 UI 线程上。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    const double Units = 1024; // PANGO_SCALE

    /// <summary>
    /// 测量专用的离场 Label（不挂进任何窗口）：只为借它的
    /// <c>Gtk.Widget.CreatePangoLayout(string)</c>。GTK 初始化后可用；
    /// Core 布局发生在窗口创建之后，时序天然满足。
    /// </summary>
    static Native.Gtk.Label? _scratch;

    static Native.Gtk.Label Scratch
    {
        get
        {
            if (_scratch is not null) return _scratch;
            Native.GtkThread.Initialize();
            var label = new Native.Gtk.Label();
            return _scratch = label;
        }
    }

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            // 逻辑像素 → GTK 应用像素：与几何侧（Dpi.ToPixel）同一因子。
            // GTK 的应用像素在 Windows 分数缩放下是物理像素，Pango 的布局像素就是
            // 这套单位 —— 字号、约束宽、行高必须一起换算，否则 150% 缩放下
            // "量出来的"只有几何的三分之二（TextBlock 文字不随 DPI 缩放的根因）。
            // 出口用 Dpi.ToDip 换回逻辑像素。
            var factor = Dpi.FactorOf(Scratch);
            var gtkStyle = FontDescriptor.ForFamily(
                request.Style.Family,
                request.Style.FontSize * factor,
                request.Style.Weight,
                request.Style.Style);
            var gtkConstraint = new Size(
                double.IsPositiveInfinity(request.Constraint.Width) ? request.Constraint.Width : request.Constraint.Width * factor,
                double.IsPositiveInfinity(request.Constraint.Height) ? request.Constraint.Height : request.Constraint.Height * factor);
            var gtkRequest = new TextLayoutRequest(
                request.Text, gtkStyle, gtkConstraint,
                request.Wrapping, request.Alignment, request.Trimming,
                request.Direction, request.MaxLines,
                request.LineHeight is { } lineHeight ? lineHeight * factor : null,
                request.Language);

            using var layout = new Native.PangoLayout(Scratch.Handle);
            Configure(layout, gtkRequest);
            layout.GetPixelSize(out var width, out var height);
            return new Size(Dpi.ToDip(width, Scratch), Dpi.ToDip(height, Scratch));
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }

    /// <summary>与 GTK4 侧 <c>TextMeasurer.Configure</c> 同一语义（两桥硬约定：不各拼一套）。
    /// ⚠️ 入参已全部是 GTK 应用像素（换算在 <see cref="Measure"/> 的边界上做）。</summary>
    static void Configure(Native.PangoLayout layout, TextLayoutRequest request)
    {
        var style = request.Style;
        layout.SetFont(ThemeFontName(), GtkFonts.FamilyList(style), style.FontSize * Units,
            style.Weight.ToOpenTypeWeight(), style.Style == FontStyle.Italic);
        layout.SetText(request.Text, request.Wrapping == TextLayoutWrapping.Wrap,
            request.Direction == TextLayoutDirection.Auto ? null : request.Direction == TextLayoutDirection.RightToLeft);
        layout.Width = double.IsPositiveInfinity(request.Constraint.Width)
            ? -1 : ToUnits(request.Constraint.Width);
        if (request.LineHeight is > 0) layout.SetLineHeight(ToUnits(request.LineHeight.Value));
        if (request.Trimming != TextLayoutTrimming.None)
        {
            layout.EllipsizeEnd();
            var capacity = request.MaxLines ?? int.MaxValue;
            if (!double.IsPositiveInfinity(request.Constraint.Height) && request.Constraint.Height > 0)
            {
                var lineHeight = System.Math.Max(GetNaturalLineHeight(layout), request.Style.FontSize);
                var byHeight = (int)System.Math.Min(int.MaxValue,
                    System.Math.Ceiling(request.Constraint.Height / lineHeight));
                capacity = System.Math.Min(capacity, byHeight);
            }
            if (capacity != int.MaxValue)
                layout.Height = capacity <= 0 ? 0 : -capacity;
        }
    }

    /// <summary>主题字体（Gtk.Settings.FontName，如 "Cantarell 11"）。拿不到时退 "Sans 10"。</summary>
    static string ThemeFontName()
    {
        try
        {
            using var settings = new Native.Settings();
            return settings.FontName ?? "Sans 10";
        }
        catch
        {
            return "Sans 10";
        }
    }

    static double GetNaturalLineHeight(Native.PangoLayout layout)
    {
        return System.Math.Max(0, layout.FirstLineHeight() / Units);
    }

    internal static int ToUnits(double value)
    {
        var scaled = System.Math.Round(value * Units);
        if (scaled < int.MinValue || scaled > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        return (int)scaled;
    }
}
