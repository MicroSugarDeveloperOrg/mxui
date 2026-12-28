using System.ComponentModel;

namespace MicroSugar.Mxui.DrawControls;

// Standard Expanding / Collapsing: raised before IsExpanded changes; Cancel keeps the current state.
public partial class DrawingExpander
{
    public event EventHandler<CancelEventArgs>? Expanding;
    public event EventHandler<CancelEventArgs>? Collapsing;
    private bool CancelExpansionChange(bool expanding)
    {
        if ((expanding ? Expanding : Collapsing) is not { } handlers) return false;
        var args = new CancelEventArgs();
        handlers(this, args);
        return args.Cancel;
    }
}
