using MicroSugar.Mxui.GTK.Native.Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.GTK.Native.Gtk.Label>>;

namespace MicroSugar.Mxui.GTK;

/// <summary>
/// <see cref="ITextBlock"/> 的 GTK3 落地：宿主 <see cref="Gtk.Label"/>。
///
/// <para>
/// <b>与 GTK4 侧逐条对应</b>（两个桥的硬约定：渲染结果一致优先，所以 CSS 文本逐字一致），
/// 差别只在 API 形态：GTK3 是 <c>new CssProvider()</c> + <c>LoadFromData</c> +
/// <c>Widget.StyleContext</c>，GTK4 是 <c>CssProvider.New()</c> + <c>LoadFromString</c> +
/// <c>GetStyleContext()</c>。
/// Pango 1.50 起标签和测量共用绝对行高，旧版均使用自然行高。
/// </para>
///
/// <para>
/// <b>GTK 默认 Fill 必须设 Start</b>：不设时 SetSizeRequest 只是"最小尺寸"请求，
/// 控件被父容器拉满整格（与 ButtonHandler 同一条注释的理由，GTK3/GTK4 同病）。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<Native.Gtk.Label>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    // 与 GTK4 侧同名同义的三个 class：font/bg/fg 各一个、各自独立 provider
    //（"为什么 font 和 fg 刻意分开"见 ButtonHandler 上同名常量的注释）。
    const string FontCssClass = "mxui-textblock-font";
    const string ForegroundCssClass = "mxui-textblock-fg";
    const string BackgroundCssClass = "mxui-textblock-bg";

    Native.CssProvider? _fontProvider;
    Native.CssProvider? _foregroundProvider;
    Native.CssProvider? _backgroundProvider;

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.Wrapping)] = MapWrapping,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapTrimming,
        [nameof(ITextBlock.Direction)] = MapDirection,
        [nameof(ITextBlock.MaxLines)] = MapMaxLines,
        [nameof(ITextBlock.LineHeight)] = MapLineHeight,

        // 前景键在本桥自己的 TextBlockMapper 上（不在全局 ViewMapper 里），
        // 映射体共用 Core 的 ForegroundMapping.Map。理由见 IForegroundSetter。
        [nameof(ITextBlock.Foreground)] = ForegroundMapping.Map,

        [nameof(ITextBlock.Width)] = MapWidth,
        [nameof(ITextBlock.Height)] = MapHeight,
    };

    public static ICommandMapper<ITextBlock, ITextBlockHander> TextBlockCommandMapper = new CommandMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewCommandMapper)
    {
        [LayoutCommands.SetFrame] = MapSetFrame,
    };

    protected override PlatformView<Native.Gtk.Label> CreatePlatformElement()
    {
        Native.GtkThread.Initialize();
        var native = new Native.Gtk.Label();
        var label = native;
        Native.Gtk.WidgetLayout.AlignStart(label.Handle);
        return new GtkPlatformView<Native.Gtk.Label>(native);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<Native.Gtk.Label> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<Native.Gtk.Label> platformView)
    {
        _scope.Apply(platformView.View, null);
        _fontProvider?.Dispose();
        _fontProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 GTK3 落地。
    /// 与 GTK4 侧同构，差别只在 API 形态（见类型注释）。
    /// Label 的主题不画 <c>background-image</c>，不需要按钮那句 <c>background-image: none</c>
    /// （那是按钮主题渐变的 antidote，见 ButtonHandler.BuildCss）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView.Peer<Label>() is not { } label) return;

        var style = Native.StyleContext.Get(label.Handle);
        if (!style.HasClass(BackgroundCssClass)) style.AddClass(BackgroundCssClass);

        if (_backgroundProvider is not null)
        {
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (!brush.TryGetSolid(out var color)) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(FormattableString.Invariant(
                $".{BackgroundCssClass} {{ background-color: {CssGradientText.ToCssColor(color)}; }}"));
        }
        catch (Exception)
        {
            // GTK 的 CSS 容错是"抛异常 + 整段作废"，而本接口不许抛 —— 收敛成"不干预"。
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _backgroundProvider = provider;
        Native.Abi.gtk_widget_queue_draw(label.Handle);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 GTK3 落地：纯 <c>color</c> 规则。
    /// 与 ButtonHandler 不同的一点：不加 <c>:not(:disabled)</c> —— Label 是静态文本，
    /// 没有"禁用态交还主题灰化"要保的场景（与 GTK4 侧同一结论）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView.Peer<Label>() is not { } label) return;

        var style = Native.StyleContext.Get(label.Handle);
        if (!style.HasClass(ForegroundCssClass)) style.AddClass(ForegroundCssClass);

        if (_foregroundProvider is not null)
        {
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        if (color is not { } c) return;

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(FormattableString.Invariant(
                $".{ForegroundCssClass} {{ color: {CssGradientText.ToCssColor(c)}; }}"));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        _foregroundProvider = provider;
        Native.Abi.gtk_widget_queue_draw(label.Handle);
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView.View;
        if (label is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (label.Text != text) label.Text = text;
    }
    /// <summary>
    /// 字体落地：CSS（<c>font-family / font-size(pt) / font-weight / font-style</c>）。
    /// 默认实例不挂 provider —— "平台默认字体"就是主题字体的观感；
    /// <see cref="TextMeasurer"/> 用 <c>Settings.FontName</c>（同一个主题字体）做度量，量与画同源。
    ///
    /// <para>
    /// <b>⚠️ font-size 用 pt 而不是 px（2026-09-29 修）</b>：Button 的主题文字在
    /// Windows 分数缩放下渲染正确，是因为主题字体是<b>磅</b>描述（如 "Segoe UI 9"），
    /// Pango 按 Windows DPI 把磅解析成设备像素 —— 缩放是字体引擎自带的。
    /// 而 CSS 的 <c>px</c> 是设备像素直通、<b>不吃</b>这个解析：直接写逻辑值会小
    /// 1/FactorOf，乘 FactorOf 又会大 FactorOf（两种写法实测都不对 —— 几何侧的
    /// <c>Dpi.ToPixel</c> 因子语义对字体不成立）。改用 <c>pt</c>
    ///（逻辑像素 × 72/96）让我们的字体走与主题字体<b>完全相同的解析路径</b>。
    /// 测量侧（<see cref="TextMeasurer"/>）同样以磅落地，量与画同源。
    /// </para>
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        var handler = (TextBlockHandler)viewHandler;
        var style = Native.StyleContext.Get(label.Handle);
        if (!style.HasClass(FontCssClass)) style.AddClass(FontCssClass);

        if (BuildFontCss(virtualView.TextStyle, label) is not { } css)
        {
            if (handler._fontProvider is null) return;
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
            return;
        }

        var provider = new Native.CssProvider();
        try
        {
            provider.LoadFromData(css);
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        style.AddProvider(provider, StyleProviderPriority.Application);
        handler._fontProvider = provider;
        Native.Abi.gtk_widget_queue_draw(label.Handle);
    }

    /// <summary>
    /// 拼字体 CSS；默认实例返回 <c>null</c>（= 不干预，撤下 provider）。
    /// font-size 用 pt（逻辑像素 × 72/96，96 基准下 14px = 10.5pt）——
    /// 让 Pango 按 Windows DPI 解析，与主题字体同一条路径（见 <see cref="MapTextStyle"/>）。
    /// </summary>
    static string? BuildFontCss(Typography.FontDescriptor style, Label label)
    {
        if (Typography.FontFamilyResolver.UsesNativeDefault(style)) return null;

        var parts = new List<string>(4);
        if (GtkFonts.CssFamilyList(style) is { } family)
            parts.Add(FormattableString.Invariant($"font-family: {family};"));
        parts.Add(FormattableString.Invariant(
            $"font-size: {Typography.FontUnits.ToPoints(style.FontSize):0.###}pt;"));
        parts.Add("font-weight: " + Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight).ToString(System.Globalization.CultureInfo.InvariantCulture) + ";");
        if (style.Style == Typography.FontStyle.Italic) parts.Add("font-style: italic;");
        return $".{FontCssClass} {{ {string.Join(" ", parts)} }}";
    }

    static void MapWrapping(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView.View;
        if (label is null) return;

        var wrap = virtualView.Wrapping == TextLayoutWrapping.Wrap;
        if (label.Wrap != wrap) label.Wrap = wrap;
        // 与 Render 桥同一档位：WordChar 是"能在词内断"的安全档（GTK4 侧同此选择）。
        // 旧版 GtkSharp 把这个属性叫 LineWrapMode（不是 WrapMode）。
        int wrapMode = wrap ? 2 : 1; // PANGO_WRAP_WORD_CHAR / CHAR
        if (label.LineWrapMode != wrapMode) label.LineWrapMode = wrapMode;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView.View;
        if (label is null) return;

        // Xalign 是 0(左)~1(右)；RTL + Start 的差异记录在能力矩阵（GTK4 侧同）。
        var xalign = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => 0.5f,
            TextLayoutAlignment.End => 1.0f,
            _ => 0.0f,
        };
        if (System.Math.Abs(label.Xalign - xalign) > 0.0001f) label.Xalign = xalign;
    }

    static void MapTrimming(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView.View;
        if (label is null) return;

        var ellipsize = virtualView.Trimming == TextLayoutTrimming.None
            ? 0 : 3; // PANGO_ELLIPSIZE_NONE / END
        if (label.Ellipsize != ellipsize) label.Ellipsize = ellipsize;
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // Auto 不写（交还 GTK 的系统方向继承）。
        var direction = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => Native.Gtk.TextDirection.Ltr,
            TextLayoutDirection.RightToLeft => Native.Gtk.TextDirection.Rtl,
            _ => Native.Gtk.TextDirection.None,
        };
        if (Native.Abi.gtk_widget_get_direction(label.Handle) != (int)direction)
            Native.Abi.gtk_widget_set_direction(label.Handle, (int)direction);
    }

    static void MapLineHeight(ITextBlockHander handler, ITextBlock view)
    {
        if (handler.PlatformView?.View is not { } label) return;
        var height = view.LineHeight.GetValueOrDefault() * Dpi.FactorOf(label);
        Native.PangoLayout.SetLineHeight(label.Handle, height > 0 ? TextMeasurer.ToUnits(height) : 0, label: true);
    }

    static void MapMaxLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = viewHandler.PlatformView.View;
        if (label is null) return;

        // ⚠️ GTK 的 Lines 属性只在 Ellipsize 开启时生效（与 GTK4 侧同一限制）。
        var lines = virtualView.MaxLines ?? -1;
        if (label.Lines != lines) label.Lines = lines;
    }

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        int w = Dpi.ToPixel(virtualView.Width, label);
        Native.Gtk.WidgetLayout.Width(label.Handle, w);
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        int h = Dpi.ToPixel(virtualView.Height, label);
        Native.Gtk.WidgetLayout.Height(label.Handle, h);
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // ① 尺寸；② 位置转交能力查询 —— 与 ButtonHandler.MapSetFrame 完全同构
        //（单位一致性的血案史、GtkFrameHosts 的能力查询设计，逐条理由见那边的注释）。
        Native.Abi.gtk_widget_set_size_request(label.Handle, Dpi.ToPixel(rect.Width, label), Dpi.ToPixel(rect.Height, label));
        GtkFrameHosts.From(GtkPeers.Parent(label))?.SetChildFrame(label, rect);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Label? GetLabel(ITextBlockHander? handler)
        => handler?.PlatformView.Peer<Label>();
}
