using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml.Controls;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<Microsoft.UI.Xaml.Window>>;

namespace MicroSugar.Mxui.WinUI;

public partial class WindowHandler
{
    private OverlappedPresenter? _windowedPresenter;
    private Windows.Graphics.RectInt32 _windowedBounds;
    private bool _changingFullScreen;
    private WindowFullScreenTransition? _fullScreenTransition;
    static void MapFullScreen(IWindowHandler h, IWindow v)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } window) return;
        handler._fullScreenTransition ??= new(v, MxuiApplication.SharedApplication.Dispatcher,
            () => window.AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen, target => ApplyFullScreen(h, v, target));
        handler._fullScreenTransition.Request();
    }
    static void ApplyFullScreen(IWindowHandler h, IWindow v, bool target)
    {
        if (h is not WindowHandler handler || h.PlatformView?.View is not { } window || handler._changingFullScreen) return;
        var app = window.AppWindow;
        var full = app.Presenter.Kind == AppWindowPresenterKind.FullScreen;
        if (full == target) return;
        handler._changingFullScreen = true;
        try
        {
            if (target)
            {
                handler._windowedPresenter = app.Presenter as OverlappedPresenter;
                handler._windowedBounds = new(app.Position.X, app.Position.Y, app.Size.Width, app.Size.Height);
                window.SetTitleBar(null);
                app.SetPresenter(AppWindowPresenterKind.FullScreen);
            }
            else
            {
                if (handler._windowedPresenter is { } presenter) app.SetPresenter(presenter);
                else app.SetPresenter(AppWindowPresenterKind.Overlapped);
                handler._windowedPresenter = null;
                if (v.WindowState == WindowState.Normal) app.MoveAndResize(handler._windowedBounds);
                MapWindowState(h, v);
                if (handler._titleBarHost is { } host) window.SetTitleBar(host);
                ApplyCaptionState(h, v);
            }
            handler.UpdateClientSizeFromWindow();
        }
        finally { handler._changingFullScreen = false; }
    }
    static void MapTitleBarLayoutMode(IWindowHandler h, IWindow v)
    {
        if (h is WindowHandler handler) handler.UpdateClientSizeFromWindow();
    }
    private void ApplyTitleBarOverlay(IWindow v)
    {
        if (_titleBarRoot is not { } root || _titleBarHost is not { } host) return;
        var overlay = v.TitleBarLayoutMode == WindowTitleBarLayoutMode.Overlay || v.IsFullScreen;
        root.RowDefinitions[0].Height = overlay ? new Microsoft.UI.Xaml.GridLength(0) : Microsoft.UI.Xaml.GridLength.Auto;
        Grid.SetRowSpan(host, overlay ? 2 : 1);
        host.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Top;
        Canvas.SetZIndex(host, 1);
    }
}
