namespace MicroSugar.Mxui;

public abstract partial class ViewHandler<TVirtualView, TPlatformView> : ViewHandler, IViewHandler, IViewHandler<TVirtualView, TPlatformView>
    where TVirtualView : IVirtualView
    where TPlatformView : IPlatformView
{
    protected ViewHandler(IPropertyMapper mapper, ICommandMapper? commandMapper = null)
            : base(mapper, commandMapper)
    {
    }

    //public static new IPropertyMapper<TVirtualView, IViewHandler<TVirtualView, TPlatformView>> ViewMapper = new PropertyMapper<TVirtualView, IViewHandler<TVirtualView, TPlatformView>>();
    //public static new ICommandMapper<IVirtualView, IViewHandler<TVirtualView, TPlatformView>> ViewCommandMapper = new CommandMapper<IVirtualView, IViewHandler<TVirtualView, TPlatformView>>();

    public new TPlatformView PlatformView
    {
        get => (TPlatformView?)base.PlatformView ?? throw new InvalidOperationException($"PlatformView cannot be null here");
        private set => base.PlatformView = value;
    }

    public new TVirtualView VirtualView
    {
        get => (TVirtualView?)base.VirtualView ?? throw new InvalidOperationException($"VirtualView cannot be null here");
        private protected set => base.VirtualView = value;
    }

    // The untyped contract is nullable during creation/disconnection. Keep the
    // typed getters strict without making an untyped null check throw.
    IVirtualView? IViewHandler.VirtualView => base.VirtualView;
    IPlatformView? IViewHandler.PlatformView => base.PlatformView;

    protected abstract TPlatformView CreatePlatformElement();

    protected abstract void ConnectHandler(TVirtualView virtualView, TPlatformView platformView);
    protected abstract void DisconnectHandler(TVirtualView virtualView, TPlatformView platformView);
   

    private protected override IPlatformView OnCreatePlatformElement() => CreatePlatformElement();
    private protected override void OnConnectHandler(IVirtualView virtualView, IPlatformView platformView) => ConnectHandler((TVirtualView)virtualView, (TPlatformView)platformView);
    private protected override void OnDisconnectHandler(IVirtualView virtualView, IPlatformView platformView) => DisconnectHandler((TVirtualView)virtualView, (TPlatformView)platformView);
}
