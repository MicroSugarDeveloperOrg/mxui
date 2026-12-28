using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<UIKit.UILabel>>;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// <see cref="ITextBlock"/> 的 iOS 落地：宿主 <see cref="UIKit.UILabel"/>。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// 文本/字体/颜色/对齐/换行/省略/行数/方向都有原生表达；
/// <b>LineHeight 降级</b>（要 NSAttributedString 段落样式，与 UILabel 的
/// <c>Font</c> 通道会互相覆盖，不值得为它换宿主形态）。
/// </para>
///
/// <para>
/// <b>行数的统一口径</b>：iOS 的换行与行数上限是同一个属性（<c>NumberOfLines</c>）——
/// <c>NumberOfLines = MaxLines ?? (Wrap ? 0 : 1)</c>（0 = 不限），
/// 撤下省略/放开换行时也走同一条公式恢复。
/// </para>
///
/// <para>
/// <b>单位是点（pt）</b>：UIKit 的 Frame/字体字号收的就是逻辑像素（与 Core 同单位），
/// 本桥<b>没有任何换算</b>（ButtonHandler 同例）。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经真机验证</b>：与 ButtonHandler 同一条注记 —— 只有编译期检查，
/// 观感（尤其 RTL + Start 的对齐）请在有设备的环境复跑确认。
/// </para>
///
/// <para>
/// <b>测量同源</b>：<see cref="TextMeasurer"/> 用 <c>NSString</c> 度量 API +
/// <b>同一个字体构造函数</b>（见 <see cref="AppleFonts.CreateUIKitFont"/>）测量。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<UILabel>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter
{
    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    // "值没变就别写原生属性"用 Media.Color 的值相等记账（ButtonHandler 同法，
    // 不碰 UIColor 的相等性语义）。
    bool _hasBackground;
    Color _appliedColor;
    bool _hasForeground;
    Color _appliedForegroundColor;

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.Wrapping)] = MapWrapping,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapTrimming,
        [nameof(ITextBlock.Direction)] = MapDirection,
        [nameof(ITextBlock.MaxLines)] = MapMaxLines,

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

    protected override PlatformView<UILabel> CreatePlatformElement()
    {
        var label = new UILabel();
        return new PlatformView<UILabel>(label, label.Handle.Handle, label.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<UILabel> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<UILabel> platformView)
    {
        // handler 会被复用，记账归零（平台视图本身由基类 Dispose）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 UIKit 落地 —— 与 ButtonHandler 同构：
    /// 纯色写 <c>BackgroundColor</c>，其余形态（含 null）撤下（置 <c>null</c>，
    /// "我不管"与"我要透明"是两回事）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } label) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasBackground) return;
            _hasBackground = false;
            _appliedColor = default;
            label.BackgroundColor = null;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;

        _hasBackground = true;
        _appliedColor = c;
        label.BackgroundColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A);
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 UIKit 落地：写 <c>TextColor</c>。
    /// 一切 <see cref="Color"/> 值都能落地，无降级分支；"不干预"是把颜色清回
    /// <c>UILabel</c> 的默认（系统黑 / Dynamic 色）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } label) return;

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            label.TextColor = UIColor.Label; // UILabel 的默认前景即语义色
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        label.TextColor = UIColor.FromRGBA(c.R, c.G, c.B, c.A);
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (label.Text != text) label.Text = text;
    }

    /// <summary>
    /// 字体落地（与 <see cref="TextMeasurer"/> 共用 <see cref="AppleFonts.CreateUIKitFont"/>，量与画同源）。
    /// 默认实例不写 Font（保留 <c>UILabel</c> 的系统默认 17pt）。
    /// </summary>
    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        var style = virtualView.TextStyle;
        if (FontFamilyResolver.UsesNativeDefault(style))
        {
            label.Font = AppleFonts.SystemFont(UIFont.SystemFontSize); // 恢复系统默认字体
            return;
        }

        label.Font = AppleFonts.CreateUIKitFont(style);
    }

    static void MapWrapping(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // 行数统一口径（见类型注释）。省略开启时 MapTrimming 已经把截断设好，
        // 行数那条公式在 MaxLines 侧同样成立 —— 这里只在省略未开启时按 Wrapping 恢复。
        if (virtualView.Trimming != TextLayoutTrimming.None) return;

        var lines = virtualView.Wrapping == TextLayoutWrapping.Wrap ? 0 : 1;
        if (label.Lines != lines) label.Lines = lines;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // UITextAlignment 是物理口径（Left/Right）；RTL + Start 的"靠前"语义
        // 由 Direction 的 SemanticContentAttribute 负责（RTL 布局下 UIKit 会镜像对齐）。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => UITextAlignment.Center,
            TextLayoutAlignment.End => UITextAlignment.Right,
            _ => UITextAlignment.Left,
        };
        if (label.TextAlignment != alignment) label.TextAlignment = alignment;
    }

    static void MapTrimming(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // iOS 的截断档位（UILineBreakMode）：TruncatingTail = 末尾省略号（按词/字符
        // 由系统选择），TruncatingHead/Middle 都不是我们要的；不省略时按 Wrapping
        // 选 WordWrap（折行）或 Clip（单行裁剪）。
        var mode = virtualView.Trimming switch
        {
            TextLayoutTrimming.CharacterEllipsis => UILineBreakMode.TailTruncation,
            TextLayoutTrimming.WordEllipsis => UILineBreakMode.TailTruncation,
            _ => virtualView.Wrapping == TextLayoutWrapping.Wrap
                ? UILineBreakMode.WordWrap : UILineBreakMode.Clip,
        };

        if (label.LineBreakMode != mode) label.LineBreakMode = mode;
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // Unspecified = 跟随系统（Auto 的近义）；强制 LTR/RTL 时 UIKit 会镜像布局与对齐。
        var semantic = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => UISemanticContentAttribute.ForceLeftToRight,
            TextLayoutDirection.RightToLeft => UISemanticContentAttribute.ForceRightToLeft,
            _ => UISemanticContentAttribute.Unspecified,
        };
        if (label.SemanticContentAttribute != semantic) label.SemanticContentAttribute = semantic;
    }

    static void MapMaxLines(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // 行数统一口径：0 = 不限。MaxLines 显式给出时优先于 Wrapping 的 0/1。
        var lines = virtualView.MaxLines
            ?? (virtualView.Wrapping == TextLayoutWrapping.Wrap || virtualView.Trimming != TextLayoutTrimming.None ? 0 : 1);
        if (label.Lines != lines) label.Lines = lines;
    }

    static void MapWidth(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        nfloat w = (nfloat)virtualView.Width;
        var frame = label.Frame;
        if (frame.Width != w)
            label.Frame = new CGRect(frame.X, frame.Y, w, frame.Height);
    }

    static void MapHeight(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        nfloat h = (nfloat)virtualView.Height;
        var frame = label.Frame;
        if (frame.Height != h)
            label.Frame = new CGRect(frame.X, frame.Y, frame.Width, h);
    }

    static void MapSetFrame(ITextBlockHander viewHandler, ITextBlock virtualView, object? args)
    {
        if (args is not Rect rect) return;
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        var frame = new CGRect(rect.X, rect.Y, rect.Width, rect.Height);
        if (label.Frame != frame) label.Frame = frame;
    }

    // 静态 Map* 只拿得到接口形式的 handler；退回可空的非泛型再转型（ButtonHandler 同法）。
    static UILabel? GetLabel(ITextBlockHander? handler)
        => handler?.PlatformView?.View as UILabel;
}
