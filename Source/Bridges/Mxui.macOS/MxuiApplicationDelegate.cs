using AppKit;

namespace MicroSugar.Mxui.macOS;

/// <summary>Application delegate installed when the app has none: serves the standard dock menu
/// (<see cref="MxuiApplication.DockMenu"/>). An app that sets its own delegate can forward applicationDockMenu: to
/// <see cref="DockMenu"/>.</summary>
public class MxuiApplicationDelegate : NSApplicationDelegate
{
    // AppKit permits nil for this selector, even when the managed binding is annotated non-null.
    public override NSMenu ApplicationDockMenu(NSApplication sender) => DockMenu()!;
    /// <summary>The dock menu built from the current <see cref="MxuiApplication.DockMenu"/>, or null.</summary>
    public static NSMenu? DockMenu() => (MxuiApplication.SharedApplication as MxuiApplication)?.DockMenu is { } menu ? WindowHandler.BuildDockMenu(menu) : null;
}
