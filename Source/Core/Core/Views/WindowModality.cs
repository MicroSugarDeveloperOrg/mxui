namespace MicroSugar.Mxui;

/// <summary>Which windows cannot be used while a window is shown as a dialog.</summary>
public enum WindowModality
{
    /// <summary>All other windows of the application that are open when the dialog appears.</summary>
    Application,

    /// <summary>The owner and the owners above it. Unrelated windows stay usable.</summary>
    Owner
}
