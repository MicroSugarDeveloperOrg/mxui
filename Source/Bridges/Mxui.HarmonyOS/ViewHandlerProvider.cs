using MicroSugar.Mxui.Hosting;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS 5.0 core handler provider. Registers all native ArkUI control handlers
/// and virtual-object dialog presenters in strict specificity order
/// (<see cref="IScrollViewer"/> before <see cref="IPanel"/>).
/// Drawing surfaces are registered via sub-providers (Mxui.HarmonyOS.Render*).
/// </summary>
public class ViewHandlerProvider : ViewHandlerProviderBase, IViewHandlerProvider
{
    protected override IViewFocusAdapter FocusAdapter => NativeViewFocusAdapter.Instance;

    protected override IViewHandler? OnCreateViewHandler(Type type)
    {
        if (typeof(IForeignWindowHost).IsAssignableFrom(type))
            return new ForeignWindowHostStubHandler();
        else if (typeof(IWindow).IsAssignableFrom(type))
            return new WindowHandler();
        else if (typeof(IPopup).IsAssignableFrom(type))
            return new PopupHandler();
        else if (typeof(IFileDialog).IsAssignableFrom(type))
            return new FileDialogHandler();
        else if (typeof(IMessageBox).IsAssignableFrom(type))
            return new MessageBoxHandler();
        else if (typeof(IScrollViewer).IsAssignableFrom(type))
            return new ScrollViewerHandler();
        else if (typeof(IPanel).IsAssignableFrom(type))
            return new PanelHandler();
        else if (typeof(ITextBlock).IsAssignableFrom(type))
            return new TextBlockHandler();
        else if (typeof(ITextBox).IsAssignableFrom(type))
            return new TextBoxHandler();
        else if (typeof(INativeViewHost).IsAssignableFrom(type))
            return new NativeViewHostHandler();
        else if (typeof(IImage).IsAssignableFrom(type))
            return new ImageHandler();
        else if (typeof(IButton).IsAssignableFrom(type))
            return new ButtonHandler();

        return default;
    }
}

/// <summary>
/// Sandbox degradation stub for IForeignWindowHost (no cross-app window embedding).
/// Deliberately does not implement IForeignWindowHostPresenter so IsSupported stays false.
/// </summary>
public sealed class ForeignWindowHostStubHandler : ViewHandler<IForeignWindowHost, PlatformView<object>>
{
    private static readonly object Placeholder = new();

    public ForeignWindowHostStubHandler() : base(Mapper, CommandMapper) { }

    public static readonly IPropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler> Mapper =
        new PropertyMapper<IForeignWindowHost, ForeignWindowHostStubHandler>(ViewHandler.ViewMapper);

    public static readonly ICommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler> CommandMapper =
        new CommandMapper<IForeignWindowHost, ForeignWindowHostStubHandler>();

    protected override PlatformView<object> CreatePlatformElement()
        => new(Placeholder, 0, static () => { });

    protected override void ConnectHandler(IForeignWindowHost virtualView, PlatformView<object> platformView) { }
    protected override void DisconnectHandler(IForeignWindowHost virtualView, PlatformView<object> platformView) { }
}
