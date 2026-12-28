using MicroSugar.Mxui.Hosting;
using INativeViewHostHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.Hosting.INativeViewHost, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.OhosArkUINode>>;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS in-process native view host (<see cref="INativeViewHost"/>).
/// Attaches an ArkUI node handle (<see cref="OhosArkUINode"/> or raw <see cref="nint"/>)
/// returned by the subclass factory hook, keeping attach/detach idempotent.
/// </summary>
public class NativeViewHostHandler : ViewHandler<INativeViewHost, PlatformView<OhosArkUINode>>, INativeViewHostHandler, IFocusSetter, IClipBoundsSetter
{
    void IFocusSetter.SetFocusable(bool focusable) => PlatformView.View?.SetFocusable(focusable);
    void IClipBoundsSetter.SetClipToBounds(bool clip) => PlatformView.View?.SetClipToBounds(clip);

    private OhosArkUINode? _attachedChild;

    public NativeViewHostHandler() : base(NativeViewHostMapper, NativeViewHostCommandMapper) { }

    public static IPropertyMapper<INativeViewHost, INativeViewHostHandler> NativeViewHostMapper =
        new PropertyMapper<INativeViewHost, INativeViewHostHandler>(ViewHandler.ViewMapper);

    public static ICommandMapper<INativeViewHost, INativeViewHostHandler> NativeViewHostCommandMapper =
        new CommandMapper<INativeViewHost, INativeViewHostHandler>(MxuiPlatformCommands.Default);

    protected override PlatformView<OhosArkUINode> CreatePlatformElement()
    {
        var host = OhosArkUINode.ForView(OhosArkUINodeType.Custom);
        return new PlatformView<OhosArkUINode>(host, host.NativeHandle, host.Dispose);
    }

    protected override void ConnectHandler(INativeViewHost virtualView, PlatformView<OhosArkUINode> platformView)
    {
        var container = platformView.View;
        if (container is null) return;

        var native = virtualView.AttachNativeControl();
        if (native is OhosArkUINode node)
        {
            _attachedChild = node;
            container.AddChild(node);
        }
        else if (native is nint handle && handle != 0)
        {
            container.SetEmbeddedNativeView(handle);
        }
    }

    protected override void DisconnectHandler(INativeViewHost virtualView, PlatformView<OhosArkUINode> platformView)
    {
        if (platformView.View is { } container)
        {
            if (_attachedChild is not null)
            {
                container.RemoveChild(_attachedChild);
                _attachedChild = null;
            }
            container.SetEmbeddedNativeView(0);
        }
        virtualView.DetachNativeControl();
    }
}
