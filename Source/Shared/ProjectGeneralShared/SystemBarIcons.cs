using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui;

/// <summary>Chooses dark or light system-bar icons. Shared by the Android and iOS bridges.</summary>
internal static class SystemBarIcons
{
    /// <summary>True for dark icons, false for light ones, null to keep the platform's.</summary>
    /// <param name="barColor">The requested bar colour, if any.</param>
    /// <param name="backgroundBehindBars">Whether the window background shows under the bars (always from Android 15).</param>
    /// <param name="background">The window's own background when it is one colour.</param>
    /// <param name="lightTheme">Whether the theme, and with it the default window background, is light.</param>
    internal static bool? UseDark(Color? barColor, bool backgroundBehindBars, Color? background, bool lightTheme)
    {
        if (barColor is { } bar) return bar.A >= 128 && IsLight(bar);
        if (!backgroundBehindBars) return null;
        return background is { A: >= 128 } color ? IsLight(color) : lightTheme;
    }

    private static bool IsLight(Color color) => (0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B) / 255 > 0.5;
}
