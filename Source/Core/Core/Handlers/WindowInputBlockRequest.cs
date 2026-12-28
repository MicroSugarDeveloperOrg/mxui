namespace MicroSugar.Mxui;

/// <summary>
/// Asks a window handler to refuse or accept user input for its window. The framework decides which windows a dialog blocks;
/// the platform only carries it out.
/// </summary>
/// <remarks>
/// A blocked window takes no pointer or keyboard input and cannot be closed from its title bar. Clicking it activates
/// <see cref="BlockedBy"/>. Closing it from code still works. A handler that maps <see cref="Command"/> supports dialogs.
/// </remarks>
public sealed class WindowInputBlockRequest(IWindow? blockedBy)
{
    /// <summary>The handler command.</summary>
    public const string Command = "SetWindowInputBlock";

    /// <summary>The dialog in front, or null when the window accepts input again.</summary>
    public IWindow? BlockedBy { get; } = blockedBy;
}
