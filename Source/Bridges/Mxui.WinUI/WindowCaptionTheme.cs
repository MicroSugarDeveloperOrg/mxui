using Microsoft.UI.Windowing;
using Windows.UI.ViewManagement;

namespace MicroSugar.Mxui.WinUI;

/// <summary>Use the native caption theme, leaving application-supplied colors intact.</summary>
internal sealed class WindowCaptionTheme(AppWindow window, nint handle)
{
    internal void Apply(ThemeVariant variant)
    {
        var dark = Equals(variant, ThemeVariant.Dark);
        var highContrast = new AccessibilitySettings().HighContrast;
        DwmApiInterop.SetImmersiveDarkMode(handle, dark && !highContrast);
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;
        // Native getters return resolved colors as well as explicit overrides.
        // Inferring ownership from them can abandon individual color slots and
        // leave dark glyphs on a dark background. Select the complete native
        // palette while preserving explicit colors and accessibility settings.
        window.TitleBar.PreferredTheme = highContrast ? TitleBarTheme.UseDefaultAppMode :
            dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
    }
}
