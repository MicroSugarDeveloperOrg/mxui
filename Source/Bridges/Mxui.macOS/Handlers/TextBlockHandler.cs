using AppKit;
using CoreGraphics;
using Foundation;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using ITextBlockHander = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<AppKit.NSTextField>>;

namespace MicroSugar.Mxui.macOS;

/// <summary>
/// <see cref="ITextBlock"/> 的 macOS 落地：宿主 <see cref="AppKit.NSTextField"/>（非编辑态）。
///
/// <para>
/// <b>本平台的能力边界</b>：
/// 文本/字体/颜色/对齐/换行/省略/行数都有原生表达（NSControl 的 <c>Font</c>/
/// <c>TextColor</c>/<c>Alignment</c>/<c>LineBreakMode</c>/<c>MaximumNumberOfLines</c>）；
/// <b>LineHeight 降级</b>（要 NSAttributedString 段落样式，与 <c>Font</c> 通道互相覆盖）；
/// <b>Direction 是布局级语义</b>（<c>UserInterfaceLayoutDirection</c>，非纯文字方向）。
/// </para>
///
/// <para>
/// <b>为什么不像 NSButton 那样纠结 Title/AttributedTitle 互斥</b>：NSButton 的坑
/// （见 ButtonHandler 的注释）来自"一边设 Title、一边设 AttributedTitle"两路并存；
/// 本控件全程只用 NSControl 的属性通道（StringValue + Font + TextColor），
/// 不碰 AttributedStringValue —— 两条路不会打架。
/// </para>
///
/// <para>
/// <b>单位是点（pt）</b>：AppKit 的 Frame/字号收的就是逻辑像素（与 Core 同单位），
/// 本桥<b>没有任何换算</b>（ButtonHandler 同例）。
/// </para>
///
/// <para>
/// <b>⚠️ 本平台未经真机验证</b>：改动侧的机器没有 macOS，只有编译期检查
///（与 ButtonHandler 同一条注记），观感请在有设备的环境复跑确认。
/// </para>
///
/// <para>
/// <b>测量同源</b>：<see cref="TextMeasurer"/> 用 NSAttributedString 度量 +
/// <b>同一份字体构造语义</b>（见 <see cref="BuildFont"/>）。
/// </para>
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<NSTextField>>, ITextBlockHander, IBackgroundSetter, IForegroundSetter
{
    public TextBlockHandler()
        : base(TextBlockMapper, TextBlockCommandMapper)
    {
    }

    // 值记账（ButtonHandler 同法：Media.Color 值相等，不碰 NSColor 的相等性）。
    bool _hasBackground;
    Color _appliedColor;
    bool _hasForeground;
    Color _appliedForegroundColor;

    // 前景留底（主题给的语义色跟随深浅色，"不干预"必须原样还回）。
    NSColor? _originalTextColor;
    bool _capturedTextColor;

    public static IPropertyMapper<ITextBlock, ITextBlockHander> TextBlockMapper = new PropertyMapper<ITextBlock, ITextBlockHander>(ViewHandler.ViewMapper)
    {
        [nameof(ITextBlock.Text)] = MapText,
        [nameof(ITextBlock.TextStyle)] = MapTextStyle,
        [nameof(ITextBlock.Wrapping)] = MapLineLayout,
        [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
        [nameof(ITextBlock.Trimming)] = MapLineLayout,
        [nameof(ITextBlock.Direction)] = MapDirection,
        [nameof(ITextBlock.MaxLines)] = MapLineLayout,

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
    /// 建非编辑态 NSTextField：不可编辑、无边框、无底色、不可选中 ——
    /// 这就是 AppKit 的"静态文本"形态（与 Storyboard 里的 Label 同一套设置）。
    /// </summary>
    protected override PlatformView<NSTextField> CreatePlatformElement()
    {
        var label = CreateLabel();
        return new PlatformView<NSTextField>(label, label.Handle, label.Dispose);
    }

    // TextBlock 是只读叶子：没有可订阅的原生事件要回传。
    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<NSTextField> platformView)
    {
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<NSTextField> platformView)
    {
        // handler 会被复用，记账归零（平台视图本身由基类 Dispose）。
        _hasBackground = false;
        _appliedColor = default;
        _hasForeground = false;
        _appliedForegroundColor = default;
        _originalTextColor = null;
        _capturedTextColor = false;
    }

    /// <summary>
    /// <see cref="IBackgroundSetter.SetBackground"/> 的 AppKit 落地：
    /// 纯色 → <c>DrawsBackground = true</c> + <c>BackgroundColor</c>；
    /// 其余形态（含 null）→ <c>DrawsBackground = false</c>（回到出生时的透明态，
    /// 比"置透明色"更干净 —— 那样还会留一层背景绘制）。
    /// </summary>
    void IBackgroundSetter.SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } label) return;

        if (!brush.TryGetSolid(out var c))
        {
            if (!_hasBackground) return;
            _hasBackground = false;
            _appliedColor = default;
            label.DrawsBackground = false;
            return;
        }

        if (_hasBackground && _appliedColor == c) return;
        _hasBackground = true;
        _appliedColor = c;

        label.DrawsBackground = true;
        label.BackgroundColor = c.ToNSColor();
    }

    /// <summary>
    /// <see cref="IForegroundSetter.SetForeground"/> 的 AppKit 落地：写 <c>TextColor</c>。
    /// 一切 <see cref="Color"/> 值都能落地，无降级分支；"不干预"是<b>还回捕获的原生色</b>
    ///（Android 桥留底 <c>ColorStateList</c> 的同一道理：主题给的语义色跟随深浅色，
    /// 置任何一个具体色都等价不了它）。
    /// </summary>
    void IForegroundSetter.SetForeground(Color? color)
    {
        if (PlatformView?.View is not { } label) return;

        // 第一次进来先留底：此刻的 TextColor 还是主题给的那一份。
        if (!_capturedTextColor)
        {
            _originalTextColor = label.TextColor;
            _capturedTextColor = true;
        }

        if (color is not { } c)
        {
            if (!_hasForeground) return;
            _hasForeground = false;
            _appliedForegroundColor = default;
            if (_originalTextColor is not null) label.TextColor = _originalTextColor;
            return;
        }

        if (_hasForeground && _appliedForegroundColor == c) return;

        _hasForeground = true;
        _appliedForegroundColor = c;
        label.TextColor = c.ToNSColor();
    }

    static void MapText(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;
        var text = virtualView.Text ?? string.Empty;
        if (label.StringValue != text) label.StringValue = text;
    }

    /// <summary>
    /// 字体、内边距和断行策略由显示和测量共用。
    /// </summary>
    internal static NSTextField CreateLabel() => new(new CGRect(0, 0, 100, 24))
    {
        Editable = false,
        Bordered = false,
        Bezeled = false,
        DrawsBackground = false,
        Selectable = false,
    };

    static void MapTextStyle(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is not null && GetLabel(viewHandler) is { } label)
            label.Font = BuildFont(virtualView.TextStyle);
    }

    static NSLineBreakMode BreakMode(TextLayoutWrapping wrapping, TextLayoutTrimming trimming)
        => trimming != TextLayoutTrimming.None ? NSLineBreakMode.TruncatingTail
            : wrapping == TextLayoutWrapping.Wrap ? NSLineBreakMode.ByWordWrapping : NSLineBreakMode.Clipping;

    static void MapLineLayout(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || GetLabel(viewHandler) is not { } label) return;
        ConfigureLines(label, virtualView.Wrapping, virtualView.Trimming, virtualView.MaxLines);
    }

    internal static void ConfigureLines(NSTextField label, TextLayoutWrapping wrapping, TextLayoutTrimming trimming, int? maxLines)
    {
        var lines = maxLines ?? 0;
        if (label.MaximumNumberOfLines != lines) label.MaximumNumberOfLines = lines;
        var mode = BreakMode(wrapping, trimming);
        if (label.LineBreakMode != mode) label.LineBreakMode = mode;
    }

    static void MapTextAlignment(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // NSTextAlignment 是物理口径（Left/Right）；RTL + Start 的"靠前"语义
        // 由 Direction 的 UserInterfaceLayoutDirection 负责（RTL 布局下 AppKit 镜像对齐）。
        var alignment = virtualView.TextAlignment switch
        {
            TextLayoutAlignment.Center => NSTextAlignment.Center,
            TextLayoutAlignment.End => NSTextAlignment.Right,
            _ => NSTextAlignment.Left,
        };
        if (label.Alignment != alignment) label.Alignment = alignment;
    }

    static void MapDirection(ITextBlockHander viewHandler, ITextBlock virtualView)
    {
        if (virtualView is null || viewHandler is null) return;
        var label = GetLabel(viewHandler);
        if (label is null) return;

        // AppKit 没有视图级的文字方向属性；UserInterfaceLayoutDirection 是
        // 布局镜像语义（RTL 时对齐与布局翻转）—— 与 LTR/RTL 的意图最接近的落点。
        // Auto 不写（交还系统继承）。
        var direction = virtualView.Direction switch
        {
            TextLayoutDirection.LeftToRight => NSUserInterfaceLayoutDirection.LeftToRight,
            TextLayoutDirection.RightToLeft => NSUserInterfaceLayoutDirection.RightToLeft,
            _ => (NSUserInterfaceLayoutDirection?)null,
        };
        if (direction is { } d && label.UserInterfaceLayoutDirection != d)
            label.UserInterfaceLayoutDirection = d;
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
    static NSTextField? GetLabel(ITextBlockHander? handler)
        => handler?.PlatformView?.View as NSTextField;

    internal static NSFont BuildFont(FontDescriptor style) =>
        FontFamilyResolver.UsesNativeDefault(style)
            ? AppleFonts.WithFallbacks(NSFont.SystemFontOfSize(NSFont.SystemFontSize)!, style)
            : AppleFonts.CreateAppKitFont(style);
}
