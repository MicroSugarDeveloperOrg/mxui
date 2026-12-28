using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>
/// Optional mobile system-bar settings (standard TopLevel.SystemBarColor / AutoSafeAreaPadding). Third-party IWindow
/// implementations without it keep the platform defaults. Platforms without system bars (desktop, browser) ignore it.
/// </summary>
public interface IWindowSystemBars
{
    /// <summary>Colour of the status and navigation bars; null keeps the platform's. Bar icons switch to dark or light
    /// for contrast with it. Where the bars are transparent, null lets the icons follow the window background and theme.</summary>
    Color? SystemBarColor { get; set; }
    /// <summary>Keep content inside the safe area (true, the default). False lets content extend under the system bars
    /// and cutouts; WindowEnvironment.SafeAreaInsets still reports the insets so content can pad itself.</summary>
    bool AutoSafeAreaPadding { get; set; }
}
