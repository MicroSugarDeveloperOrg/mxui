using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Controls.TextBlock>>;

namespace MicroSugar.Mxui.WinUI;

/// <summary>
/// <see cref="ITextBlock"/> 的 WinUI 落地：宿主 <see cref="Microsoft.UI.Xaml.Controls.TextBlock"/>。
///
/// <para>
/// <b>本平台是八个平台里支持度最高的</b>：Text/FontFamily/FontSize/FontWeight/FontStyle/
/// TextAlignment/TextTrimming/TextWrapping/MaxLines/LineHeight 全部有原生表达；
/// Direction 走 <c>FlowDirection</c>。
/// <b>Background 与 Language 降级</b>：WinUI 的 TextBlock 没有 Background 属性
/// （与 WPF 不同，UWP 系的 TextBlock 从不支持底色）；Language 的
/// <c>XmlLanguage</c> 类型未进本桥可用的投影面。
/// </para>
///
/// <para>
/// <b>单位是 DIP</b>：WinUI 的 Width/FontSize/LineHeight 收的就是逻辑像素（与 Core 同单位），
/// 本桥<b>没有任何换算</b>（ButtonHandler 同例）。
/// </para>
///
/// <para>
/// <b>LineHeight 必须连带 LineStackingStrategy</b>：XAML 的默认策略是 MaxHeight，
/// 只设 <c>LineHeight</c> 不生效 —— 必须同时切到 <c>BlockLineHeight</c>；
/// 撤下时要两处一起还原。
/// </para>
///
/// <para>
/// <b>测量同源</b>：<see cref="TextMeasurer"/> 用<b>同一个控件类型 + 同一套属性映射</b>
/// 做脱离视觉树的同步 Measure —— 量与画同源由构造保证。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<Microsoft.UI.Xaml.Controls.TextBlock>>, ITextBlockHander, IForegroundSetter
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

    protected override PlatformView<Microsoft.UI.Xaml.Controls.TextBlock> CreatePlatformElement()
    {
        var textBlock = new Microsoft.UI.Xaml.Controls.TextBlock();
        // handle 传 Zero（PanelHandler 同例）：TextBlock 的 IWinRTObject 句柄扩展
        // 在本桥不可用，而 handle 是可选的描述性字段，布局不依赖它。
        return new PlatformView<Microsoft.UI.Xaml.Controls.TextBlock>(textBlock, nint.Zero, default!);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传，也没有要清理的记账。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<Microsoft.UI.Xaml.Controls.TextBlock> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<Microsoft.UI.Xaml.Controls.TextBlock> platformView)
    {
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 WinUI 落地 —— 与 ButtonHandler 逐行同构：
    /// 一切 <see cref="Color"/> 值转 <c>SolidColorBrush</c> 写 <c>TextBlock.Foreground</c>；
    /// "不干预"是 <c>ClearValue</c>，让主题的 <c>ThemeResource</c>（随深浅色变化）重新接管。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } textBlock) return;

        if (color is not { } c)
        {
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.ForegroundProperty);
            return;
        }

        var winColor = Windows.UI.Color.FromArgb(c.A, c.R, c.G, c.B);
        if (textBlock.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush existing
            && existing.Color == winColor)
            return;

        textBlock.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(winColor);
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (textBlock.Text != text) textBlock.Text = text;
    }

    /// <summary>
    /// 字体落地：默认实例四项全 <c>ClearValue</c>（交还主题字体，"不干预"）；
    /// 否则族名仅在显式指定时写，字号/字重/字形按描述符写。
    /// 与 <see cref="TextMeasurer"/> 的 <c>Configure</c> 逐条对应 —— 量与画同源。
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.FontFamilyProperty);
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.FontSizeProperty);
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.FontWeightProperty);
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.FontStyleProperty);
            return;
        }

        if (WinUIFonts.Resolve(style) is { } family)
            textBlock.FontFamily = new Microsoft.UI.Xaml.Media.FontFamily(family);
        else
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.FontFamilyProperty);

        textBlock.FontSize = style.FontSize;
        textBlock.FontWeight = new Windows.UI.Text.FontWeight { Weight = (ushort)Math.Min(999, Typography.FontWeightExtensions.ToOpenTypeWeight(style.Weight)) };
        textBlock.FontStyle = style.Style == FontStyle.Italic
            ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal;
    }

    static void MapWrapping(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        var wrapping = virtualView.Wrapping == TextLayoutWrapping.Wrap
            ? Microsoft.UI.Xaml.TextWrapping.Wrap : Microsoft.UI.Xaml.TextWrapping.NoWrap;
        if (textBlock.TextWrapping != wrapping) textBlock.TextWrapping = wrapping;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        // XAML 的枚举是 Left/Right（物理），不是 Start/End（逻辑）：
        // RTL + Start 的"靠前"语义由 FlowDirection 映射负责（见 MapDirection），这里按物理口径。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => TextAlignment.Center,
            TextLayoutAlignment.End => TextAlignment.Right,
            _ => TextAlignment.Left,
        };
        if (textBlock.TextAlignment != alignment) textBlock.TextAlignment = alignment;
    }

    static void MapTrimming(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        var trimming = virtualView.Trimming switch
        {
            TextLayoutTrimming.CharacterEllipsis => TextTrimming.CharacterEllipsis,
            TextLayoutTrimming.WordEllipsis => TextTrimming.WordEllipsis,
            _ => TextTrimming.None,
        };
        if (textBlock.TextTrimming != trimming) textBlock.TextTrimming = trimming;
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        // Auto 不写（交还 XAML 的方向继承）。
        var flow = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => FlowDirection.LeftToRight,
            TextLayoutDirection.RightToLeft => FlowDirection.RightToLeft,
            _ => FlowDirection.LeftToRight,
        };
        if (textBlock.FlowDirection != flow) textBlock.FlowDirection = flow;
        if (virtualView.Direction == TextLayoutDirection.Auto)
            textBlock.ClearValue(FrameworkElement.FlowDirectionProperty);
    }

    static void MapMaxLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        var maxLines = virtualView.MaxLines ?? 0; // 0 = 不限（XAML 语义）
        if (textBlock.MaxLines != maxLines) textBlock.MaxLines = maxLines;
    }

    static void MapLineHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        if (virtualView.LineHeight is not { } lineHeight)
        {
            // 两处一起还原（见类型注释：只还原 LineHeight 不切回策略，等于没撤）。
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.LineHeightProperty);
            textBlock.ClearValue(Microsoft.UI.Xaml.Controls.TextBlock.LineStackingStrategyProperty);
            return;
        }

        textBlock.LineHeight = lineHeight;
        textBlock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
    }

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;
        double w = virtualView.Width;
        if (SizeDiffers(textBlock.Width, w)) textBlock.Width = w;
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;
        double h = virtualView.Height;
        if (SizeDiffers(textBlock.Height, h)) textBlock.Height = h;
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var textBlock = GetTextBlock(viewHandler);
        if (textBlock is null) return;

        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(textBlock, rect.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(textBlock, rect.Y);
        if (SizeDiffers(textBlock.Width, rect.Width)) textBlock.Width = rect.Width;
        if (SizeDiffers(textBlock.Height, rect.Height)) textBlock.Height = rect.Height;
    }

    // WinUI 的 Width/Height 初值是 NaN，任何与 NaN 的比较都是 false ——
    // 必须先单独判掉，否则首次赋值会被跳过（ButtonHandler.SizeDiffers 同一条注释）。
    static bool SizeDiffers(double current, double target) =>
        double.IsNaN(current) || Math.Abs(current - target) > 1e-6;

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static Microsoft.UI.Xaml.Controls.TextBlock? GetTextBlock(ITextBlockHander? handler)
        => handler?.PlatformView?.View as Microsoft.UI.Xaml.Controls.TextBlock;
}
