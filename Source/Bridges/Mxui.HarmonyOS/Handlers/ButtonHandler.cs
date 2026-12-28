using MicroSugar.Mxui.Media;
using IButtonHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IButton, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IButton"/> handler backed by an ArkUI Button node.
/// Reads <see cref="IButton.IsEnabledEffective"/> (never raw IsEnabled) so command CanExecute composes cleanly.
/// </summary>
public class ButtonHandler : ViewHandler<IButton, PlatformView<OhosArkUINode>>, IButtonHandler, IBackgroundSetter, IForegroundSetter, IIntrinsicSizeReporter, IFocusSetter, IClipBoundsSetter
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);
    void IClipBoundsSetter.SetClipToBounds(bool clip) => PlatformView.View?.SetClipToBounds(clip);

    public ButtonHandler() : base(ButtonMapper, ButtonCommandMapper) { }

    bool IIntrinsicSizeReporter.TryGetIntrinsicSize(out Size size)
    {
        size = Size.Zero;
        if (HarmonyOSArkUI.Backend is null || VirtualView is not { } button)
            return false;

        try
        {
            var measured = string.IsNullOrEmpty(button.Content)
                ? Size.Zero
                : OhosTextMeasurer.MeasureNative(button.Content, button.TextStyle, 100_000.0);
            size = new Size(Math.Max(64, measured.Width + 40), Math.Max(40, measured.Height + 20));
            return true;
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return false;
        }
    }

    public void SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } node) return;
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        node.SetBackgroundColor(color);
    }

    public void SetForeground(Color? color)
        => PlatformView?.View?.SetForegroundColor(color);

    public static IPropertyMapper<IButton, IButtonHandler> ButtonMapper =
        new PropertyMapper<IButton, IButtonHandler>(ViewHandler.ViewMapper)
        {
            [nameof(IButton.Content)] = MapContent,
            [nameof(IButton.IsEnabled)] = MapIsEnabled,
            [nameof(IButton.Foreground)] = ForegroundMapping.Map,
            [nameof(IButton.TextStyle)] = MapTextStyle,
        };

    public static ICommandMapper<IButton, IButtonHandler> ButtonCommandMapper =
        new CommandMapper<IButton, IButtonHandler>(MxuiPlatformCommands.Default);

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.Button);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(IButton virtualView, PlatformView<OhosArkUINode> platformView)
    {
        if (platformView.View is { } node)
            node.NativeClicked += RaiseNativeClick;
    }

    protected override void DisconnectHandler(IButton virtualView, PlatformView<OhosArkUINode> platformView)
    {
        if (platformView.View is { } node)
            node.NativeClicked -= RaiseNativeClick;
    }

    /// <summary>Forwards a native ArkUI ON_CLICK event to <see cref="IButton.OnClick"/>.</summary>
    public void RaiseNativeClick()
    {
        if (((ViewHandler)this).VirtualView is IButton { IsEnabledEffective: true } button)
            button.OnClick(new ClickEventArgs());
    }

    private static void MapContent(IButtonHandler handler, IButton virtualView)
        => handler.PlatformView?.View?.SetText(virtualView.Content);

    private static void MapIsEnabled(IButtonHandler handler, IButton virtualView)
        => handler.PlatformView?.View?.SetEnabled(virtualView.IsEnabledEffective);

    private static void MapTextStyle(IButtonHandler handler, IButton virtualView)
        => handler.PlatformView?.View?.SetTextStyle(virtualView.TextStyle);
}
