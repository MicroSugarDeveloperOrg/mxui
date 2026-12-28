using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Css;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<System.Runtime.InteropServices.JavaScript.JSObject>>;

namespace MicroSugar.Mxui.Wasm;

/// <summary>
/// <see cref="ITextBlock"/> 的 Wasm 落地：宿主 <c>&lt;div&gt;</c>（文本节点）。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// 文本/字体/颜色/对齐/换行/省略/方向/行高都有原生（CSS）表达；
/// <b>MaxLines 降级</b>（CSS 的行数截断要 <c>-webkit-line-clamp</c> +
/// <c>display:-webkit-box</c>，与绝对定位布局打架，不值得为它换宿主形态）。
/// </para>
///
/// <para>
/// <b>与 ButtonHandler 同构的几件事</b>：position:absolute + overflow:hidden 出生时写一次
///（文字大于盒子的可见性决定，见按钮侧那条长注释）；前景/背景走内联样式；
/// Width/Height/SetFrame 全是 <c>Npx</c> 字符串（CSS px = 逻辑像素，<b>无换算</b>）。
/// </para>
///
/// <para>
/// <b>white-space 用 <c>pre</c>/<c>pre-wrap</c> 而不是 <c>nowrap</c>/<c>normal</c></b>：
/// 保留使用者写下的空白与换行 —— 与桌面平台"文字内容原样呈现"的语义一致
///（<c>normal</c> 会把连续空白折叠掉，窗口里看着一样，测量与选中行为却不同）。
/// </para>
///
/// <para>
/// <b>Trimming 与 Wrapping 的组合</b>：CSS 的 <c>text-overflow</c> 只在
/// <c>overflow:hidden + white-space:nowrap 类</c>下生效 —— 开省略时强制单行
///（浏览器语义如此），此时 Wrapping 即使是 Wrap 也被压成单行；
/// 撤下省略时 white-space 按Wrapping 恢复。
/// </para>
///
/// <para>
/// <b>测量同源</b>：<see cref="TextMeasurer"/> 用隐藏 div + 浏览器排版引擎测量 ——
/// 与本 handler 渲染是同一个引擎，量与画同源由构造保证。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<JSObject>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter
{
    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.Wrapping)] = MapWrapping,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapTrimming,
        [nameof(ITextBlock.Direction)] = MapDirection,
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

    /// <summary>
    /// 建 div 元素：绝对定位 + <b>显式声明 <c>overflow:hidden</c></b>。
    /// 与 ButtonHandler 同一条出生约定（见其 CreatePlatformElement 的长注释）。
    /// </summary>
    protected override PlatformView<JSObject> CreatePlatformElement()
    {
        var div = DomApiInterop.CreateElement("div");
        DomApiInterop.SetStyle(div, "position", "absolute");
        DomApiInterop.SetStyle(div, "overflow", "hidden");
        return new PlatformView<JSObject>(div, nint.Zero, div.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<JSObject> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<JSObject> platformView)
    {
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 Wasm 落地：内联 <c>background-color</c>。
    /// 与 ButtonHandler 同构（按钮侧的长注释在此同样成立：只认纯色、没有残留可清）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } div) return;

        DomApiInterop.SetBackgroundColor(
            div,
            brush.TryGetSolid(out var color) ? CssGradientText.ToCssColor(color) : string.Empty);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 Wasm 落地：内联 <c>color</c>。
    /// 与 ButtonHandler.SetForeground 逐行同构（空字符串 = 移除该条内联样式 = 不干预）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } div) return;

        var css = color is { } c ? CssGradientText.ToCssColor(c) : string.Empty;
        if (DomApiInterop.GetStyle(div, "color") != css)
            DomApiInterop.SetStyle(div, "color", css);
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (DomApiInterop.GetText(div) != text)
            DomApiInterop.SetText(div, text);
    }

    /// <summary>
    /// 字体落地：内联 <c>font-family / font-size / font-weight / font-style</c>。
    /// 默认实例四条全清（浏览器默认字体 = "不干预"）；
    /// <see cref="TextMeasurer"/> 的 font 简写由同一份语义拼出 —— 量与画同源。
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        var style = virtualView.TextStyle;
        if (Typography.FontFamilyResolver.UsesNativeDefault(style))
        {
            SetStyleIfChanged(div, "font-family", string.Empty);
            SetStyleIfChanged(div, "font-size", string.Empty);
            SetStyleIfChanged(div, "font-weight", string.Empty);
            SetStyleIfChanged(div, "font-style", string.Empty);
            return;
        }

        SetStyleIfChanged(div, "font-family",
            WasmFonts.FamilyList(style) ?? string.Empty);
        SetStyleIfChanged(div, "font-size", $"{style.FontSize:0.###}px");
        SetStyleIfChanged(div, "font-weight",
            Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight).ToString(System.Globalization.CultureInfo.InvariantCulture));
        SetStyleIfChanged(div, "font-style",
            style.Style == Typography.FontStyle.Italic ? "italic" : "normal");
    }

    static void MapWrapping(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        // Trimming 开启时 white-space 已被 MapTrimming 钉成 pre（省略只在单行下生效），
        // 这里尊重那个钉子：省略开启时本映射不动 white-space。
        if (virtualView.Trimming != TextLayoutTrimming.None) return;

        SetWhiteSpace(div, virtualView.Wrapping);
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        // CSS 的 start/end 是逻辑口径（RTL 下 start = 右），与 TextLayoutAlignment 同义。
        var align = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => "center",
            TextLayoutAlignment.End => "end",
            _ => "start",
        };
        SetStyleIfChanged(div, "text-align", align);
    }

    static void MapTrimming(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        var trimming = virtualView.Trimming != TextLayoutTrimming.None;

        // text-overflow 只在 overflow:hidden（出生即有）+ 单行 white-space 下生效。
        SetStyleIfChanged(div, "text-overflow", trimming ? "ellipsis" : string.Empty);
        if (trimming)
        {
            SetStyleIfChanged(div, "white-space", "pre");
        }
        else
        {
            // 撤下省略：white-space 按当前 Wrapping 恢复。
            SetWhiteSpace(div, virtualView.Wrapping);
        }
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        // dir 是 HTML 属性不是样式：Auto = 移除属性（交还浏览器按内容 bidi 解析，
        // 与 TextLayoutDirection.Auto 同义）。
        var dir = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => "ltr",
            TextLayoutDirection.RightToLeft => "rtl",
            _ => string.Empty,
        };
        if (dir.Length == 0)
        {
            if (DomApiInterop.HasAttribute(div, "dir"))
                DomApiInterop.RemoveAttribute(div, "dir");
        }
        else if (DomApiInterop.GetAttribute(div, "dir") != dir)
        {
            DomApiInterop.SetAttribute(div, "dir", dir);
        }
    }

    static void MapLineHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        SetStyleIfChanged(div, "line-height",
            virtualView.LineHeight is { } lineHeight ? $"{lineHeight:0.###}px" : string.Empty);
    }

    static void SetWhiteSpace(JSObject div, TextLayoutWrapping wrapping)
        => SetStyleIfChanged(div, "white-space",
            wrapping == TextLayoutWrapping.Wrap ? "pre-wrap" : "pre");

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;
        var w = $"{virtualView.Width}px";
        if (DomApiInterop.GetStyle(div, "width") != w)
            DomApiInterop.SetStyle(div, "width", w);
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;
        var h = $"{virtualView.Height}px";
        if (DomApiInterop.GetStyle(div, "height") != h)
            DomApiInterop.SetStyle(div, "height", h);
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var div = GetElement(viewHandler);
        if (div is null) return;

        var left = $"{rect.X}px";
        var top = $"{rect.Y}px";
        var width = $"{rect.Width}px";
        var height = $"{rect.Height}px";

        if (DomApiInterop.GetStyle(div, "left") != left) DomApiInterop.SetStyle(div, "left", left);
        if (DomApiInterop.GetStyle(div, "top") != top) DomApiInterop.SetStyle(div, "top", top);
        if (DomApiInterop.GetStyle(div, "width") != width) DomApiInterop.SetStyle(div, "width", width);
        if (DomApiInterop.GetStyle(div, "height") != height) DomApiInterop.SetStyle(div, "height", height);
    }

    // 值没变就不写 —— 内联样式的写入会触发样式重算（IForegroundSetter 的实现要求）。
    static void SetStyleIfChanged(JSObject element, string property, string value)
    {
        if (DomApiInterop.GetStyle(element, property) != value)
            DomApiInterop.SetStyle(element, property, value);
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static JSObject? GetElement(ITextBlockHander? handler)
        => handler?.PlatformView?.View;
}
