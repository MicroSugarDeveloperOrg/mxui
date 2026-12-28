using System.Globalization;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// Gives the theme that the application chose to the parts that the system draws: the title bar, the icon of a password
/// box, message boxes. The system then reports that choice as its own color mode, so this also keeps the two apart.
/// The system draws these parts light in an application without any resource under <c>resources/dark</c>, unless the
/// application chose a dark theme itself.
/// </summary>
internal static class ApplicationColorMode
{
    /// <summary>Added to a mode that the system reported for itself, whatever the application chose (API 24).</summary>
    internal const int OfTheSystem = 2;
    private const int NotSet = -1;

    // Both belong to the process, like the mode in the system: they outlive an ability and its application.
    private static SystemTheme? _fixed;
    private static SystemTheme? _system;

    private static IMxuiApplication? _app;
    private static long _stage;
    private static bool? _sentDark;

    /// <summary>The last known theme of the system itself. Before API 24 it can be old while the application has its own.</summary>
    internal static SystemTheme? System => _system;

    internal static void Start(IMxuiApplication app, long stage)
    {
        Stop();
        (_app, _stage) = (app, stage);
        app.RequestedThemeVariantChanged += Sync;
        app.SystemTheme.Changed += Sync;
        Apply(app); // A stage attaches on the UI thread.
    }

    internal static void Stop(long? stage = null)
    {
        if (_app is not { } app || (stage is { } id && id != _stage)) return;
        app.RequestedThemeVariantChanged -= Sync;
        app.SystemTheme.Changed -= Sync;
        (_app, _stage, _sentDark) = (null, 0, null);
    }

    /// <summary>A mode from the host. While the application has its own, the system reports that one.</summary>
    internal static SystemTheme? Receive(int colorMode)
    {
        bool own = colorMode >= OfTheSystem;
        var theme = SystemThemeProvider.MapColorMode(own ? colorMode - OfTheSystem : colorMode);
        if (theme is null || (own ? theme == _system : _fixed is not null)) return null;
        _system = theme;
        return theme;
    }

    private static void Sync(object? sender, EventArgs args)
    {
        if (_app is { } app) app.Dispatcher.Invoke(() => Apply(app));
    }

    private static void Apply(IMxuiApplication app)
    {
        if (!ReferenceEquals(_app, app)) return;
        bool dark = Equals(app.ActualThemeVariant, ThemeVariant.Dark);
        SystemTheme? chosen = app.RequestedThemeVariant.Equals(ThemeVariant.Default) ? null : dark ? SystemTheme.Dark : SystemTheme.Light;
        if (_sentDark == dark && _fixed == chosen) return;

        // The second part asks for setColorMode. An application that never chose a theme never sends it.
        var payload = dark ? "dark" : "light";
        if (_fixed != chosen)
            payload += "," + (chosen is null ? NotSet : dark ? SystemThemeProvider.OhosColorModeDark : SystemThemeProvider.OhosColorModeLight)
                .ToString(CultureInfo.InvariantCulture);

        // First: the system reports the new mode, and can get here again, before the command returns.
        var before = (_fixed, _sentDark);
        (_fixed, _sentDark) = (chosen, dark);
        if (!HarmonyOSHostCommands.Post("nativeTheme", payload) && _fixed == chosen && _sentDark == dark)
            (_fixed, _sentDark) = before;
    }

    internal static void ResetForTests()
    {
        Stop();
        (_fixed, _system) = (null, null);
    }
}
