using Gtk;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<Gtk.Label>>;

namespace MicroSugar.Mxui.GTK4;

/// <summary>
/// <see cref="ITextBlock"/> 的 GTK4 落地：宿主 <see cref="Gtk.Label"/>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// Pango 1.50 起标签和测量共用绝对行高，旧版均使用自然行高。
/// </para>
///
/// <para>
/// <b>与 ButtonHandler 同构的三件事</b>：CSS provider 的"挂前先撤"模式、
/// 前景/背景走 class + provider、GTK4 默认 Fill（不设 <c>Halign/Valign=Start</c>
/// 时 <c>SetSizeRequest</c> 只是"最小尺寸"请求，观感等于没生效）。
/// </para>
///
/// <para>
/// <b>UseMarkup 必须关</b>：Gtk.Label 默认不开 markup（<c>Label.New</c> 路径），
/// 但这里显式关一次 —— 文字内容来自使用者，"看起来像标记的普通文本"
/// 不该被 GTK 解析掉一半。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<Label>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter, INativeThemeScope
{
    private readonly ScopedThemeStyle _scope = new();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant) => _scope.Apply(PlatformView?.View, variant);

    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    // CSS class 命名与 ButtonHandler 同一前缀约定；font/bg/fg 各一个 class，
    // 各自独立 provider —— 用户可能只设了字体、只设了颜色，合并会让"撤字体"连带撤颜色。
    const string FontCssClass = "mxui-textblock-font";
    const string ForegroundCssClass = "mxui-textblock-fg";
    const string BackgroundCssClass = "mxui-textblock-bg";

    CssProvider? _fontProvider;
    CssProvider? _foregroundProvider;
    CssProvider? _backgroundProvider;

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

    protected override PlatformView<Label> CreatePlatformElement()
    {
        var label = Gtk.Label.New(string.Empty);
        label.UseMarkup = false;
        // GTK4 默认 Fill：不设 Start 时 SetSizeRequest 只是"最小尺寸"请求，
        // 控件会被父容器拉满整格（与 ButtonHandler 同一条注释的理由）。
        label.Halign = Align.Start;
        label.Valign = Align.Start;
        label.Hexpand = false;
        label.Vexpand = false;
        return new PlatformView<Label>(label, label.Handle.DangerousGetHandle(), label.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<Label> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<Label> platformView)
    {
        _scope.Apply(platformView.View, null);
        // provider 是我们自己 new 出来的托管资源，不主动放掉会跟着 handler 泄漏
        // （平台视图本身由基类 Dispose，管不到它）。
        _fontProvider?.Dispose();
        _fontProvider = null;
        _foregroundProvider?.Dispose();
        _foregroundProvider = null;
        _backgroundProvider?.Dispose();
        _backgroundProvider = null;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 GTK4 落地：纯色 → 一段
    /// <c>background-color</c>；渐变/贴图/认不出 → 降级为不干预（撤下 provider）。
    /// Label 与 Button 不同：主题不画 <c>background-image</c>，不需要那句
    /// <c>background-image: none</c>（那是按钮主题渐变的 antidote，见 ButtonHandler）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } label) return;

        var styleContext = label.GetStyleContext();
        if (!styleContext.HasClass(BackgroundCssClass)) styleContext.AddClass(BackgroundCssClass);

        if (_backgroundProvider is not null)
        {
            styleContext.RemoveProvider(_backgroundProvider);
            _backgroundProvider.Dispose();
            _backgroundProvider = null;
        }

        if (!brush.TryGetSolid(out var color)) return;

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(FormattableString.Invariant(
                $".{BackgroundCssClass} {{ background-color: {CssGradientText.ToCssColor(color)}; }}"));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _backgroundProvider = provider;
        label.QueueDraw();
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 GTK4 落地：给 Label 挂一段
    /// <c>color</c>。与 ButtonHandler 不同的一点：<b>不加</b> <c>:not(:disabled)</c> 限定 ——
    /// Label 是静态文本，没有"禁用态交还主题灰化"要保的场景，纯色规则保真优先。
    /// </summary>
    void IForegroundSetter.SetForeground(MicroSugar.Mxui.Media.Color? color)
    {
        if (PlatformView?.View is not { } label) return;

        var styleContext = label.GetStyleContext();
        if (!styleContext.HasClass(ForegroundCssClass)) styleContext.AddClass(ForegroundCssClass);

        if (_foregroundProvider is not null)
        {
            styleContext.RemoveProvider(_foregroundProvider);
            _foregroundProvider.Dispose();
            _foregroundProvider = null;
        }

        if (color is not { } c) return;

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(FormattableString.Invariant(
                $".{ForegroundCssClass} {{ color: {CssGradientText.ToCssColor(c)}; }}"));
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        _foregroundProvider = provider;
        label.QueueDraw();
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (label.GetLabel() != text) label.SetLabel(text);
    }

    /// <summary>
    /// 字体落地：CSS（<c>font-family / font-size(pt) / font-weight / font-style</c>）。
    /// 默认实例不挂 provider —— "平台默认字体"就是主题字体的观感。
    /// <see cref="TextMeasurer"/> 用 <c>GtkFontName</c>（同一个主题字体）做度量，
    /// 量与画同源。
    ///
    /// <para>
    /// <b>⚠️ font-size 用 pt 而不是 px（2026-09-29 修）</b>：Button 的主题文字在
    /// Windows 分数缩放下渲染正确，是因为主题字体是<b>磅</b>描述（如 "Segoe UI 9"），
    /// Pango 按 Windows DPI 把磅解析成设备像素 —— 缩放是字体引擎自带的。
    /// 而 CSS 的 <c>px</c> 是设备像素直通、<b>不吃</b>这个解析：直接写逻辑值会小
    /// 1/FactorOf，乘 FactorOf 又会大 FactorOf（两种写法实测都不对 —— 几何侧的
    /// <c>Dpi.ToGtkSize</c> 因子语义对字体不成立）。改用 <c>pt</c>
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
        var styleContext = label.GetStyleContext();
        if (!styleContext.HasClass(FontCssClass)) styleContext.AddClass(FontCssClass);

        if (BuildFontCss(virtualView.TextStyle, label) is not { } css)
        {
            if (handler._fontProvider is null) return;
            styleContext.RemoveProvider(handler._fontProvider);
            handler._fontProvider.Dispose();
            handler._fontProvider = null;
            return;
        }

        var provider = Gtk.CssProvider.New();
        try
        {
            provider.LoadFromString(css);
        }
        catch (Exception)
        {
            provider.Dispose();
            return;
        }

        styleContext.AddProvider(provider, (uint)Gtk.Constants.STYLE_PROVIDER_PRIORITY_APPLICATION);
        handler._fontProvider = provider;
        label.QueueDraw();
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
        var label = GetLabel(viewHandler);
        if (label is null) return;

        var wrap = virtualView.Wrapping == TextLayoutWrapping.Wrap;
        if (label.Wrap != wrap) label.Wrap = wrap;
        // 与 Render 桥同一档位：Pango 的 Word 对 CJK 长串会整段不折，WordChar 是
        // "能在词内断"的安全档（Gtk4TextLayout.Configure 同此选择）。
        var wrapMode = wrap ? Pango.WrapMode.WordChar : Pango.WrapMode.Char;
        if (label.WrapMode != wrapMode) label.WrapMode = wrapMode;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // Xalign 是 0(左)~1(右)：RTL 下 Start 的"靠前"语义由 GTK 的方向继承处理不了，
        // 这里按 LTR 口径映射，RTL + Start 的差异记录在能力矩阵。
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
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // Label 的省略只有"末尾"一档：CharacterEllipsis 与 WordEllipsis 收敛到 End
        //（Pango.EllipsizeMode 没有"按词"的独立档位）。
        var ellipsize = virtualView.Trimming == TextLayoutTrimming.None
            ? Pango.EllipsizeMode.None : Pango.EllipsizeMode.End;
        if (label.Ellipsize != ellipsize) label.Ellipsize = ellipsize;
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // Auto 不写（交还 GTK 的系统方向继承）。GTK 的 Auto bidi 由 Pango 按内容解析，
        // 与 TextLayoutDirection.Auto 同义。
        var direction = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => Gtk.TextDirection.Ltr,
            TextLayoutDirection.RightToLeft => Gtk.TextDirection.Rtl,
            _ => Gtk.TextDirection.None,
        };
        if (label.GetDirection() != direction) label.SetDirection(direction);
    }

    static void MapLineHeight(ITextBlockHander handler, ITextBlock view)
    {
        if (handler.PlatformView?.View is not { } label) return;
        var height = view.LineHeight.GetValueOrDefault() * Dpi.FactorOf(label);
        using var attributes = TextMeasurer.LineAttributes(height);
        label.SetAttributes(attributes);
    }

    static void MapMaxLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // ⚠️ GTK 的 Lines 属性只在 Ellipsize 开启时生效（GTK 文档如此），
        // 与 WinForms 侧"MaxLines 不支持"不同 —— 这里支持，但与 Trimming 联动。
        var lines = virtualView.MaxLines ?? -1;
        if (label.Lines != lines) label.Lines = lines;
    }

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        int w = Dpi.ToGtkSize(virtualView.Width, label);
        if (label.WidthRequest != w) label.WidthRequest = w;
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        int h = Dpi.ToGtkSize(virtualView.Height, label);
        if (label.HeightRequest != h) label.HeightRequest = h;
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // ① 尺寸落地；② 位置落地转交能力查询 —— 与 ButtonHandler.MapSetFrame
        // 完全同构（GTK 的位置只能随 Allocate 下发，逐条理由见那边的注释）。
        label.SetSizeRequest(Dpi.ToGtkSize(rect.Width, label), Dpi.ToGtkSize(rect.Height, label));
        GtkFrameHosts.From(label.Parent)?.SetChildFrame(label, rect);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Label? GetLabel(ITextBlockHander? handler)
        => handler?.PlatformView?.View as Label;
}
