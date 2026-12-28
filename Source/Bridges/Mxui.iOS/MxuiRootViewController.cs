using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>Root view controller created by Mxui for a window: lets the window choose the status bar's content style
/// (TopLevel.SystemBarColor picks dark or light icons for contrast).</summary>
internal sealed class MxuiRootViewController : UIViewController
{
    private UIStatusBarStyle _statusBarStyle = UIStatusBarStyle.Default;
    public override UIStatusBarStyle PreferredStatusBarStyle() => _statusBarStyle;
    internal void SetStatusBarStyle(UIStatusBarStyle style)
    {
        if (_statusBarStyle == style) return;
        _statusBarStyle = style;
        SetNeedsStatusBarAppearanceUpdate();
    }
}
