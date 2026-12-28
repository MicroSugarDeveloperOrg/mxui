using System.Globalization;
using System.Text;
using IWindowHandler = MicroSugar.Mxui.IViewHandler<MicroSugar.Mxui.IWindow, MicroSugar.Mxui.PlatformView<MicroSugar.Mxui.HarmonyOS.HarmonyOSWindow>>;

namespace MicroSugar.Mxui.HarmonyOS;

// Windows after the first one are system sub-windows of the same ability. The host creates them asynchronously,
// so the managed window starts under a provisional negative id and gets the system id when its page attaches.
public partial class WindowHandler
{
    private static long _provisionalId;
    private bool _closing, _initialized;

    private static HarmonyOSWindow CreateSecondary()
    {
        var window = new HarmonyOSWindow(Interlocked.Decrement(ref _provisionalId)) { IsSecondary = true };
        window.SetVisible(false);
        HarmonyOSContext.Windows.Register(window);
        return window;
    }

    private void ShowSecondary(HarmonyOSWindow window, IWindow view)
    {
        if (window.IsRequested)
        {
            window.IsHidden = false;
            if (window.WindowId > 0) Post("windowShow", window);
            if (window.NodeContentHandle != 0) window.SetVisible(true);
            return;
        }
        window.IsRequested = true;
        if (!HarmonyOSHostCommands.Post("windowOpen", EncodeOpen(window, view)))
        {
            window.IsRequested = false;
            throw new NotSupportedException("The HarmonyOS host cannot open another window.");
        }
    }

    internal static string EncodeOpen(HarmonyOSWindow window, IWindow view)
    {
        double density = HarmonyOSContext.Windows.Primary?.Density is > 0 and var value ? value : 1;
        string Px(double logical) => double.IsFinite(logical) && logical > 0
            ? ((int)Math.Round(logical * density)).ToString(CultureInfo.InvariantCulture) : "0";
        var owner = NativeWindowOwnership.GetOwner(view)?.Handler?.PlatformView?.View as HarmonyOSWindow;
        return new StringBuilder("{\"token\":").Append(window.WindowId.ToString(CultureInfo.InvariantCulture))
            // Zero means the main window. The host waits for an owner that is still opening, named by its negative token.
            .Append(",\"owner\":").Append(owner is { IsSecondary: true, IsRequested: true } parent ? parent.WindowId.ToString(CultureInfo.InvariantCulture) : "0")
            .Append(",\"title\":\"").Append(HarmonyOSDialogJson.Escape(view.Title))
            .Append("\",\"width\":").Append(Px(view.Width))
            .Append(",\"height\":").Append(Px(view.Height))
            .Append(",\"center\":").Append(view.StartPosition is StartPosition.CenterParent or StartPosition.CenterScreen ? "true" : "false")
            .Append(",\"decor\":").Append(view.WindowStyle == WindowStyle.None ? "false" : "true")
            .Append('}').ToString();
    }

    private static void Post(string command, HarmonyOSWindow window, string? value = null)
        => HarmonyOSHostCommands.Post(command, value is null
            ? window.WindowId.ToString(CultureInfo.InvariantCulture)
            : $"{window.WindowId.ToString(CultureInfo.InvariantCulture)},{value}");

    private void InitializeSecondary(IWindow view)
    {
        if (_initialized) return;
        _initialized = true;
        view.OnLoaded();
        view.InvalidateMeasure();
        view.OnPlatformInitialized();
    }

    /// <summary>Raises Closing. Returns false when the application keeps the window.</summary>
    internal bool ApproveClose()
    {
        if (_closing || VirtualView is not { } view) return false;
        _closing = true;
        try
        {
            var args = new WindowClosingEventArgs(isCancelable: true);
            view.OnClosing(args);
            return !args.Cancel;
        }
        finally { _closing = false; }
    }

    private void CloseSecondary(HarmonyOSWindow window)
    {
        if (window.WindowId > 0) Post("windowClose", window);
        // A window that is still opening is closed by the host reply, which no longer finds it.
        HarmonyOSContext.Windows.Unregister(window.WindowId);
    }

    private static void MapSize(IWindowHandler handler, IWindow virtualView)
    {
        if (handler.PlatformView?.View is not { IsSecondary: true, WindowId: > 0 } window) return;
        if (!double.IsFinite(virtualView.Width) || !double.IsFinite(virtualView.Height) ||
            virtualView.Width <= 0 || virtualView.Height <= 0) return;
        int width = (int)Math.Round(virtualView.Width * window.Density), height = (int)Math.Round(virtualView.Height * window.Density);
        if (width != window.WidthPx || height != window.HeightPx)
            Post("windowResize", window, string.Create(CultureInfo.InvariantCulture, $"{width},{height}"));
    }
}
