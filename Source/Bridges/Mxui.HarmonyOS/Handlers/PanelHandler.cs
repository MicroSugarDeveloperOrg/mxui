using MicroSugar.Mxui.Media;
using IPanelHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IPanel, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS <see cref="IPanel"/> handler backed by an ArkUI Stack node.
/// Preserves exact child ordering on Add / Insert / Remove / Clear because Core
/// defines higher index as visually on top (matching ArkUI Stack child order).
/// </summary>
public class PanelHandler : ViewHandler<IPanel, PlatformView<OhosArkUINode>>, IPanelHandler, IBackgroundSetter, IBorderSetter, IClipBoundsSetter, IFocusSetter
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);

    private bool? _clipToBounds;

    public PanelHandler() : base(PanelMapper, PanelCommandMapper) { }

    void IClipBoundsSetter.SetClipToBounds(bool clipToBounds)
    {
        if (_clipToBounds == clipToBounds) return;
        _clipToBounds = clipToBounds;
        PlatformView?.View?.SetClipToBounds(clipToBounds);
    }

    public void SetBackground(Brush? brush)
    {
        if (PlatformView?.View is not { } node) return;
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        node.SetBackgroundColor(color);
    }

    public void SetBorder(Thickness thickness, Brush? brush, CornerRadius cornerRadius)
    {
        if (PlatformView?.View is not { } node) return;
        Color? color = brush is not null && brush.TryGetSolid(out var solid) ? solid : null;
        node.SetBorder(thickness, color, cornerRadius);
    }

    public static IPropertyMapper<IPanel, IPanelHandler> PanelMapper =
        new PropertyMapper<IPanel, IPanelHandler>(ViewHandler.ViewMapper);

    public static ICommandMapper<IPanel, IPanelHandler> PanelCommandMapper =
        new CommandMapper<IPanel, IPanelHandler>(MxuiPlatformCommands.Default)
        {
            [LayoutCommands.Add] = MapAdd,
            [LayoutCommands.Insert] = MapInsert,
            [LayoutCommands.Remove] = MapRemove,
            [LayoutCommands.Clear] = MapClear,
        };

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var node = OhosArkUINode.ForView(OhosArkUINodeType.Stack);
        return new PlatformView<OhosArkUINode>(node, node.NativeHandle, node.Dispose);
    }

    protected override void ConnectHandler(IPanel virtualView, PlatformView<OhosArkUINode> platformView) { }

    protected override void DisconnectHandler(IPanel virtualView, PlatformView<OhosArkUINode> platformView)
    {
        _clipToBounds = null;
    }

    internal static void MapAdd(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler.PlatformView?.View is not OhosArkUINode container) return;
        if (change.Child.Handler?.PlatformView?.View is not OhosArkUINode child) return;
        container.AddChild(child);
    }

    internal static void MapInsert(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler.PlatformView?.View is not OhosArkUINode container) return;
        if (change.Child.Handler?.PlatformView?.View is not OhosArkUINode child) return;
        container.InsertChild(child, change.Index);
    }

    internal static void MapRemove(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (args is not LayoutChildChange change) return;
        if (handler.PlatformView?.View is not OhosArkUINode container) return;
        if (change.Child.Handler?.PlatformView?.View is not OhosArkUINode child) return;
        container.RemoveChild(child);
    }

    internal static void MapClear(IViewHandler handler, IVirtualView virtualView, object? args)
    {
        if (handler.PlatformView?.View is OhosArkUINode container)
            container.ClearChildren();
    }
}
