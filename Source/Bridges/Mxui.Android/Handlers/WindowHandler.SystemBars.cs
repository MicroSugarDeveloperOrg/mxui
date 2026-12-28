using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.Android.AndroidWindow>>;

namespace MicroSugar.Mxui.Android;

public partial class WindowHandler
{
    // Standard TopLevel.SystemBarColor / AutoSafeAreaPadding; a padding change republishes the client area and
    // re-arranges the content root with the new offset.
    static void MapSystemBars(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } window || v is not IWindowSystemBars bars) return;
        if (!window.SetSystemBars(bars.SystemBarColor, bars.AutoSafeAreaPadding)) return;
        handler._publishClientArea?.Invoke();
        v.InvalidateMeasure();
    }
}
