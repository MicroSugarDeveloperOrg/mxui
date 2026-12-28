using MicroSugar.Mxui.Platform;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Window>>;

namespace MicroSugar.Mxui.WinUI;

public partial class WindowHandler
{
    private WindowsInputPaneObservation? _inputPaneEnvironment;
    private static void MapInputPaneEnvironment(IWindowHandler handler, IWindow window, object? args)
    {
        if (args is not WindowEnvironmentRequest request || handler is not WindowHandler owner) return;
        if (request.Invalidated is { } invalidated)
        {
            var observation = new WindowsInputPaneObservation(window,
                () => owner.WindowPlatformView?.View is { } native ? WinRT.Interop.WindowNative.GetWindowHandle(native) : 0, invalidated);
            request.Observation = observation; owner._inputPaneEnvironment = observation;
            observation.Start();
        }
        if (owner._inputPaneEnvironment is { } current)
            request.SetResult(current.Read(owner._titleBarHost is null ? 0 : WindowTitleBarPolicy.ContentInset(window, window.TitleBarHeight)));
        else WindowEnvironmentRequest.MapContent(window, request);
    }
}
