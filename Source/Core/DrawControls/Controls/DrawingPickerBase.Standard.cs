namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingPickerBase
{
    /// <summary>Raised after the drop-down opens.</summary>
    public event EventHandler? DropDownOpened;
    /// <summary>Raised after the drop-down closes.</summary>
    public event EventHandler? DropDownClosed;
}
