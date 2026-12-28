using MicroSugar.Mxui.PlatformPreferences;
using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace MicroSugar.Mxui.WinUI;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    UISettings? _ui;
    WindowsUiPreferenceWatch? _contrastWatch;
    TypedEventHandler<UISettings, object>? _text;
    TypedEventHandler<UISettings, UISettingsAnimationsEnabledChangedEventArgs>? _motion;
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion |
        SystemUiPreferenceCapabilities.TextScale | SystemUiPreferenceCapabilities.ForcedColors;
    public override SystemUiPreferenceCapabilities NotificationCapabilities => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)
        ? Capabilities : Capabilities & ~SystemUiPreferenceCapabilities.ReducedMotion;
    protected override SystemUiPreferencesSnapshot ReadCurrent()
    {
        var ui = _ui;
        if (ui is null) return SystemUiPreferencesSnapshot.Unknown;
        var preferences = WindowsUiPreferenceReader.Read();
        return new(preferences.Contrast, !ui.AnimationsEnabled, ui.TextScaleFactor, forcedColors: preferences.ForcedColors);
    }
    protected override void StartCore(long version)
    {
        _ui = new UISettings();
        _text = (_, _) => Notify(version); _ui.TextScaleFactorChanged += _text;
        // AccessibilitySettings.HighContrastChanged can fail with ERROR_NOT_FOUND
        // in an unpackaged desktop app. Use the existing application-level Win32
        // broadcast watcher; it works before any WinUI window has been created.
        _contrastWatch = new WindowsUiPreferenceWatch(() => Notify(version));
        _contrastWatch.Start();
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        { _motion = (_, _) => Notify(version); _ui.AnimationsEnabledChanged += _motion; }
    }
    protected override void StopCore()
    {
        var ui = _ui; var text = _text; var motion = _motion; var contrastWatch = _contrastWatch;
        _ui = null; _text = null; _motion = null; _contrastWatch = null;
        try { if (ui is not null && text is not null) ui.TextScaleFactorChanged -= text; }
        finally
        {
            try { if (ui is not null && motion is not null && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041)) ui.AnimationsEnabledChanged -= motion; }
            finally { contrastWatch?.Dispose(); }
        }
    }
}
