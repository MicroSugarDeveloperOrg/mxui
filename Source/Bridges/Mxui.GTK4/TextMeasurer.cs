using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// GTK4 桥的 <c>IMeasureCapability&lt;TextLayoutRequest&gt;</c>：用 Pango 量出文字的实际尺寸 ——
/// 与 <see cref="TextBlockHandler"/> 渲染文字用的是<b>同一个引擎、同一套字体语义</b>。
///
/// <para>
/// <b>量与画同源的三处对齐</b>：
/// <list type="bullet">
/// <item><b>默认字体</b>：TextStyle 为默认实例时，用 <c>Gtk.Settings.GtkFontName</c>
/// （主题字体，即不挂 CSS provider 时 Label 实际用的那个）解析出 Pango 字体 ——
/// 与 WinForms 桥用 <c>Control.DefaultFont</c> 同一立场。</item>
/// <item><b>配置语义</b>：镜像 Render 桥 <c>Gtk4TextLayout.Configure</c> 的逐条选择
/// （Wrap=WordChar、Ellipsize=End、宽度单位、LineHeight→Pango 1.50 absolute height、BaseDir/Language），
/// 避免同一份语义两处漂移。差别只在：测量对 <c>MaxLines</c> 的行数截断同样只在
/// Ellipsize 开启时生效（Pango 的 <c>SetHeight</c> 语义）。</item>
/// <item><b>单位</b>：Pango 的 <c>GetPixelSize</c>（布局像素）就是 GTK 的应用像素 ——
/// 而 GTK 应用像素在 Windows 分数缩放下是<b>物理像素</b>（与几何侧 <c>Dpi.ToGtkSize</c>
/// 同一套单位）。所以 <see cref="Measure"/> 在边界上把逻辑像素换算成应用像素
///（字号/约束/行高一起换），出口再用 <see cref="Dpi.ToDip"/> 换回 ——
/// 否则 150% 缩放下文字量出来只有几何的三分之二（DPI 缺陷的根因）。</item>
/// </list>
/// </para>
///
/// <para>
/// <b>契约</b>：同步、不抛（在 Core 布局链上被调用；失败返回 <see cref="Size.Zero"/>）。
/// 只能在 GTK 主线程用 —— Core 布局本来就跑在 UI 线程上。
/// </para>
/// </summary>
public class TextMeasurer : IMeasureCapability<TextLayoutRequest>
{
    /// <summary>
    /// 测量专用的离场 Label（不挂进任何窗口）：只为借它的
    /// <see cref="Gtk.Widget.CreatePangoLayout"/>（内部走默认 Display 的 PangoContext）。
    /// GTK 初始化后可用；Core 布局发生在窗口创建之后，时序天然满足。
    /// </summary>
    static Gtk.Label? _scratch;

    static Gtk.Label Scratch => _scratch ??= Gtk.Label.New(string.Empty);

    /// <inheritdoc />
    public bool IsSupported => true;

    /// <inheritdoc />
    public Size Measure(TextLayoutRequest request)
    {
        try
        {
            // ⚠️ 字号<b>不</b>做因子换算（2026-09-29 修）：字体以<b>磅</b>落地（见
            // BuildFontDescription），Pango 按 Windows DPI 自行把磅解析成设备像素 ——
            // 与主题字体（Button 的文字）同一条路径；渲染侧 CSS 也已改用 pt。
            // 几何量（约束宽、行高）仍是 GTK 应用像素，照旧乘 FactorOf；
            // 出口 GetPixelSize 是设备像素，用 Dpi.ToDip 换回逻辑。
            var factor = Dpi.FactorOf(Scratch);
            var gtkConstraint = new Size(
                double.IsPositiveInfinity(request.Constraint.Width) ? request.Constraint.Width : request.Constraint.Width * factor,
                double.IsPositiveInfinity(request.Constraint.Height) ? request.Constraint.Height : request.Constraint.Height * factor);
            var gtkRequest = new TextLayoutRequest(
                request.Text, request.Style, gtkConstraint,
                request.Wrapping, request.Alignment, request.Trimming,
                request.Direction, request.MaxLines,
                request.LineHeight is { } lineHeight ? lineHeight * factor : null,
                request.Language);

            var layout = Scratch.CreatePangoLayout(string.Empty);
            using (layout)
            {
                Configure(layout, gtkRequest);
                layout.GetPixelSize(out var width, out var height);
                return new Size(Dpi.ToDip(width, Scratch), Dpi.ToDip(height, Scratch));
            }
        }
        catch
        {
            // 测量失败不能让布局炸掉 —— 返回 0（缺省尺寸语义，见 IMeasureCapability<TextLayoutRequest>.Measure）。
            return Size.Zero;
        }
    }

    /// <summary>
    /// 与 Render 桥 <c>Gtk4TextLayout.Configure</c> 同一语义（逐条对应，见类型注释）。
    /// ⚠️ 入参已全部是 GTK 应用像素（换算在 <see cref="Measure"/> 的边界上做）。
    /// </summary>
    static void Configure(Pango.Layout layout, TextLayoutRequest request)
    {
        using var font = BuildFontDescription(request.Style);
        layout.SetFontDescription(font);
        layout.SetText(request.Text, -1);
        layout.SetWrap(request.Wrapping == TextLayoutWrapping.Wrap
            ? Pango.WrapMode.WordChar : Pango.WrapMode.Char);
        // 对齐不影响尺寸，测量侧不需要设。
        layout.SetAutoDir(request.Direction == TextLayoutDirection.Auto);
        var context = layout.GetContext();
        if (request.Direction != TextLayoutDirection.Auto)
            context.SetBaseDir(request.Direction == TextLayoutDirection.RightToLeft
                ? Pango.Direction.Rtl : Pango.Direction.Ltr);
        // Language 测量侧忽略：渲染侧（Gtk.Label 没映射 Locale）不消费它 —— 降级一致。
        layout.ContextChanged();
        layout.SetWidth(double.IsPositiveInfinity(request.Constraint.Width)
            ? -1 : ToUnits(request.Constraint.Width));
        if (request.LineHeight is > 0)
        {
            using var attributes = LineAttributes(request.LineHeight.Value);
            if (attributes is not null) layout.SetAttributes(attributes);
        }
        if (request.Trimming != TextLayoutTrimming.None)
        {
            layout.SetEllipsize(Pango.EllipsizeMode.End);
            var capacity = request.MaxLines ?? int.MaxValue;
            if (!double.IsPositiveInfinity(request.Constraint.Height) && request.Constraint.Height > 0)
            {
                var lineHeight = Math.Max(GetNaturalLineHeight(layout), request.Style.FontSize);
                var byHeight = (int)System.Math.Min(int.MaxValue,
                    System.Math.Ceiling(request.Constraint.Height / lineHeight));
                capacity = System.Math.Min(capacity, byHeight);
            }
            if (capacity != int.MaxValue)
                layout.SetHeight(capacity <= 0 ? 0 : -capacity);
        }
    }

    /// <summary>
    /// 描述符 → Pango 字体：主题字体打底（量与画的"默认"同源），描述符逐项覆盖。
    /// <see cref="FontDescriptor.FontFamily"/> 为 null 时不 SetFamily（保留主题族）。
    /// <b>字号以磅落地</b>（逻辑像素 × 72/96，`SetSize` 是磅 × Pango.SCALE）——
    /// Pango 按 Windows DPI 自行解析，与主题字体/渲染侧 CSS pt 同一条路径
    ///（`SetAbsoluteSize` 是设备像素直通、不吃 DPI 解析，见 Measure 的注释）。
    /// </summary>
    static Pango.FontDescription BuildFontDescription(FontDescriptor style)
    {
        var font = Pango.FontDescription.FromString(ThemeFontName());
        if (GtkFonts.FamilyList(style) is { } family) font.SetFamily(family);
        font.SetSize(ToUnits(FontUnits.ToPoints(style.FontSize)));
        font.SetWeight((Pango.Weight)style.Weight.ToOpenTypeWeight());
        font.SetStyle(style.Style == FontStyle.Italic ? Pango.Style.Italic : Pango.Style.Normal);
        return font;
    }

    /// <summary>
    /// 主题字体（Gtk.Settings.GtkFontName，如 "Cantarell 11"）。
    /// 拿不到时退 "Sans 10" —— 与 Render 桥的默认族同源。
    /// </summary>
    static string ThemeFontName()
    {
        try
        {
            return Gtk.Settings.GetDefault()?.GtkFontName ?? "Sans 10";
        }
        catch
        {
            return "Sans 10";
        }
    }

    static double GetNaturalLineHeight(Pango.Layout layout)
    {
        if (layout.GetLineCount() == 0) return 0;
        using var iter = layout.GetIter();
        iter.GetLineExtents(out var ink, out var logical);
        try { return System.Math.Max(0, logical.Height / Pango.Constants.SCALE); }
        finally
        {
            ink.Handle.Dispose();
            logical.Handle.Dispose();
        }
    }

    internal static Pango.AttrList? LineAttributes(double height)
    {
        if (!(height > 0) || Pango.Functions.Version() < 15000) return null;
        var list = Pango.AttrList.New();
        list.Insert(Pango.Functions.AttrLineHeightNewAbsolute(ToUnits(height)));
        return list;
    }

    static int ToUnits(double value)
    {
        var scaled = System.Math.Round(value * Pango.Constants.SCALE);
        if (scaled < int.MinValue || scaled > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(value));
        return (int)scaled;
    }
}
