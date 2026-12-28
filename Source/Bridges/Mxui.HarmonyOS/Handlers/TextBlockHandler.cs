using MicroSugar.Mxui.Media;
using ITextBlockHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.ITextBlock, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="ITextBlock"/> handler backed by an ArkUI Text node.
/// </summary>
public class TextBlockHandler : ViewHandler<ITextBlock, PlatformView<OhosArkUINode>>, ITextBlockHandler, IBackgroundSetter, IForegroundSetter, IFocusSetter, IClipBoundsSetter, NativeTextTheme.ITarget, INativeThemeScope
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);
    void IClipBoundsSetter.SetClipToBounds(bool clip) => PlatformView.View?.SetClipToBounds(clip);

    private Color? _explicitForeground;
    private NativeTextTheme? _theme;
    private ThemeVariant? _scope;

    public TextBlockHandler() : base(TextBlockMapper, TextBlockCommandMapper) { }

    public void SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } node) return;
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        node.SetBackgroundColor(color);
    }

    public void SetForeground(Color? color)
    {
        _explicitForeground = color;
        ApplyEffectiveForeground();
    }

    void NativeTextTheme.ITarget.ApplyTheme() => ApplyEffectiveForeground();

    void INativeThemeScope.SetThemeScope(ThemeVariant? variant)
    {
        _scope = variant;
        ApplyEffectiveForeground();
    }

    private void ApplyEffectiveForeground()
    {
        if (((ViewHandler)this).PlatformView?.View is not OhosArkUINode node) return;
        if (_explicitForeground is { } explicitColor)
        {
            node.SetForegroundColor(explicitColor);
            return;
        }
        node.SetForegroundColor(NativeTextTheme.Colors(_scope).Text);
    }

    public static IPropertyMapper<ITextBlock, ITextBlockHandler> TextBlockMapper =
        new PropertyMapper<ITextBlock, ITextBlockHandler>(ViewHandler.ViewMapper)
        {
            [nameof(ITextBlock.Text)] = MapText,
            [nameof(ITextBlock.TextStyle)] = MapTextStyle,
            [nameof(ITextBlock.Wrapping)] = MapWrapping,
            [nameof(ITextBlock.TextAlignment)] = MapTextAlignment,
            [nameof(ITextBlock.Trimming)] = MapTrimming,
            [nameof(ITextBlock.Direction)] = MapDirection,
            [nameof(ITextBlock.MaxLines)] = MapMaxLines,
            [nameof(ITextBlock.LineHeight)] = MapLineHeight,
            [nameof(ITextBlock.Language)] = MapLanguage,
            [nameof(ITextBlock.Foreground)] = ForegroundMapping.Map,
        };

    public static ICommandMapper<ITextBlock, ITextBlockHandler> TextBlockCommandMapper =
        new CommandMapper<ITextBlock, ITextBlockHandler>(MxuiPlatformCommands.Default);

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.Text);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(ITextBlock virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _explicitForeground = virtualView.Foreground;
        ApplyEffectiveForeground();
        _theme = NativeTextTheme.Follow(this);
    }

    protected override void DisconnectHandler(ITextBlock virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _theme?.Dispose();
        _theme = null;
        _scope = null;
    }

    private static void MapText(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetText(virtualView.Text);

    private static void MapTextStyle(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetTextStyle(virtualView.TextStyle);

    private static void MapWrapping(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetWrapping(virtualView.Wrapping);

    private static void MapTextAlignment(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetTextAlignment(virtualView.TextAlignment);

    private static void MapTrimming(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetTrimming(virtualView.Trimming);

    private static void MapDirection(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetDirection(virtualView.Direction);

    private static void MapMaxLines(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetMaxLines(virtualView.MaxLines);

    private static void MapLineHeight(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetLineHeight(virtualView.LineHeight);

    private static void MapLanguage(ITextBlockHandler handler, ITextBlock virtualView)
        => handler.PlatformView?.View?.SetLanguage(virtualView.Language);
}
