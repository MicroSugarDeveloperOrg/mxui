namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication
{
    /// <summary>Standard NativeDock.Menu: extra items of the application's dock menu (macOS), read whenever the dock opens
    /// the menu, so changes apply the next time. Platforms without a dock menu ignore it (Windows jump lists and Linux
    /// launcher actions are configured outside the running application).</summary>
    public INativeMenu? DockMenu { get; set; }
}
