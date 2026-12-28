namespace MicroSugar.Mxui;

/// <summary>Optional application-level root navigation; does not add mandatory members to IMxuiApplication.</summary>
public interface IApplicationMainViewHost
{
    /// <summary>The current root, not necessarily the first window returned by OnCreating.</summary>
    IWindow? MainWindow { get; }
    /// <summary>Query before constructing a replacement window. Single-window hosts always report false.</summary>
    bool IsMainWindowReplacementSupported { get; }
    /// <summary>UI thread, after OnRunning. Show and adopt the new desktop window before optionally closing the old one.
    /// False means no supported handoff or the target closed while being shown. A cancelled old Close does not undo adoption.</summary>
    bool TryReplaceMainWindow(IWindow window, bool closePrevious = true);
    /// <summary>Reuse the existing root window on every platform, including single-window/mobile hosts.
    /// Detached content is not disposed: the caller retains ownership. New content must be non-null and unparented.
    /// Never pass another top-level window as content.</summary>
    void ReplaceMainContent(IVirtualView content);
}

/// <summary>Optional desktop lifecycle capability. The message loop must outlive the initial window.
/// Rebind native application-state/activation observers to this window without showing it or restarting the application.
/// False must leave the previous binding intact; exceptions are followed by a best-effort rebind to the previous window.</summary>
public interface IApplicationMainWindowLifeCycle
{
    bool TrySetMainWindow(IWindow window);
}
