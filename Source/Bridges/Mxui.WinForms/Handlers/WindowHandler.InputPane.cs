using MicroSugar.Mxui.Platform;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<System.Windows.Forms.Form>>;

namespace MicroSugar.Mxui.WinForms;

public partial class WindowHandler
{
    private WindowsInputPaneObservation? _inputPaneEnvironment;
    private static void MapInputPaneEnvironment(IWindowHandler handler, IWindow window, object? args)
    {
        if (args is not WindowEnvironmentRequest request || handler is not WindowHandler owner) return;
        if (request.Invalidated is { } invalidated)
        {
            var observation = new WindowsInputPaneObservation(window,
                () => owner.PlatformView?.View is { IsHandleCreated: true } form ? form.Handle : 0, invalidated);
            request.Observation = observation; owner._inputPaneEnvironment = observation;
            observation.Start();
        }
        if (owner._inputPaneEnvironment is { } current)
        {
            var inset = owner._titleBarRoot is not null && owner.PlatformView?.View is { } form
                ? Dpi.ToLogical(form, (int)WindowTitleBarPolicy.ContentInset(window, owner.TitleBarBandDevice(form))) : 0;
            request.SetResult(current.Read(inset));
        }
        else WindowEnvironmentRequest.MapContent(window, request);
    }
}
