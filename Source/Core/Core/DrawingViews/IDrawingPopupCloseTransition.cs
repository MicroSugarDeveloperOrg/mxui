namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional retained presentation after logical close. Closing visuals do not accept input.</summary>
public interface IDrawingPopupCloseTransition
{
    bool IsClosing { get; }
    /// <summary>Cancel retained presentation for teardown or an invalid placement target.</summary>
    void CloseImmediately(bool restoreFocus = false);
}
