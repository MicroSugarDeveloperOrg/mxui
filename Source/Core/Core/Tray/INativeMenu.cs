namespace MicroSugar.Mxui;

/// <summary>
/// A window's native application menu (standard NativeMenu): the macOS main menu, the Windows / Linux window menu bar,
/// and the closest native equivalent on mobile. Items are the tray menu item types (TrayMenuItem / TrayMenuSeparator).
/// Item changes reach the window handler as the <see cref="TrayCommands.RefreshMenu"/> command; replacing the menu remaps
/// <see cref="IWindow.NativeMenu"/>.
/// </summary>
public interface INativeMenu : ITrayMenu { }
