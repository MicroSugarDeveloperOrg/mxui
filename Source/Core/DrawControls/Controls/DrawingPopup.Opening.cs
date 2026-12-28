using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

// Standard Opening event (ContextMenu.Opening and other popups): raised before the popup opens; Cancel keeps it closed.
public partial class DrawingPopup
{
    /// <summary>Raised before the popup opens; set <see cref="CancelEventArgs.Cancel"/> to keep it closed.</summary>
    public event EventHandler<CancelEventArgs>? Opening;
    private bool CancelOpening(EventHandler<CancelEventArgs> opening)
    {
        var args = new CancelEventArgs();
        opening(this, args);
        return args.Cancel;
    }
}
