using UIKit;
using MicroSugar.Mxui.Media;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<UIKit.UIWindow>>;

namespace MicroSugar.Mxui.iOS;

public partial class WindowHandler
{
    // Standard TopLevel.SystemBarColor / AutoSafeAreaPadding. iOS bars are transparent over the window, so the colour
    // fills the areas outside the safe area (behind the status bar and home indicator) and the status bar content
    // switches to dark or light for contrast. AutoSafeAreaPadding=false pins the content host to the window edges;
    // the host's layout callback republishes the client size and WindowEnvironment still reports the insets.
    static void MapSystemBars(IWindowHandler h, IWindow v)
    {
        if (h.PlatformView?.View is not { RootViewController: { View: { } root } } || v is not IWindowSystemBars bars) return;
        var host = SafeAreaContentHost.GetOrCreate(root);
        host.SetAutoSafeAreaPadding(bars.AutoSafeAreaPadding);
        var color = bars.SystemBarColor;
        host.SetSystemBarColor(color is { } c ? UIColor.FromRGBA(c.R, c.G, c.B, c.A) : null);
        if (h is WindowHandler handler) handler.UpdateStatusBarStyle(h.PlatformView.View);
    }

    bool IsLightWindowTheme => !Equals(_themeApplication?.ActualThemeVariant, ThemeVariant.Dark);

    void UpdateStatusBarStyle(UIWindow window)
    {
        if (window.RootViewController is not MxuiRootViewController controller) return;
        var bar = (VirtualView as IWindowSystemBars)?.SystemBarColor;
        var dark = SystemBarIcons.UseDark(bar, true, _background.TryGetSolid(out var c) ? c : null, IsLightWindowTheme);
        controller.SetStatusBarStyle(dark == true ? UIStatusBarStyle.DarkContent : UIStatusBarStyle.LightContent);
    }
}
