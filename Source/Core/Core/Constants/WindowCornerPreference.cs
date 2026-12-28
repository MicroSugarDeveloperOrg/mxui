namespace MicroSugar.Mxui;

/// <summary>Rounding of a window's frame (standard Win32Properties.WindowCornerPreference; Windows 11 DWM).</summary>
public enum WindowCornerPreference
{
    /// <summary>The window's CornerRadius decides (rounded when it is above zero), else the system default.</summary>
    Default,
    DoNotRound,
    Round,
    RoundSmall
}

/// <summary>Optional standard window corner preference. Platforms without system window rounding control ignore it.</summary>
public interface IWindowCornerPreference
{
    WindowCornerPreference CornerPreference { get; }
}

/// <summary>Optional desktop application identity of a window (standard WaylandProperties.AppId): the Wayland app_id that
/// compositors use to match the window with its .desktop entry. Platforms without the concept ignore it.</summary>
public interface IWindowAppId
{
    string? AppId { get; }
}

/// <summary>X11 window type hint (standard X11NetWmWindowType, _NET_WM_WINDOW_TYPE).</summary>
public enum X11NetWmWindowType { Normal, Dialog, Utility, Menu, Toolbar, Splash, Dock, Desktop }

/// <summary>Optional X11 window type of a window (standard X11Properties.NetWmWindowType). Applied by GTK3 on X11;
/// GTK4 removed window type hints and other platforms have no such hint.</summary>
public interface IWindowX11Type
{
    X11NetWmWindowType NetWmWindowType { get; }
}
