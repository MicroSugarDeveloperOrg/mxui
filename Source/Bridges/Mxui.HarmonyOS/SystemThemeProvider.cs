namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS system theme provider (colorMode forwarded from UIAbility Configuration).
/// HarmonyOS ConfigurationConstant.ColorMode: COLOR_MODE_DARK = 0, COLOR_MODE_LIGHT = 1.
/// Returns null when the host is unavailable or unable to read the theme.
/// </summary>
public sealed unsafe class SystemThemeProvider : ISystemThemeProvider
{
    internal const int OhosColorModeDark = 0;
    internal const int OhosColorModeLight = 1;

    private readonly Func<SystemTheme?> _readTheme;
    private bool _watching;

    public SystemThemeProvider()
        : this(ReadFromHostApi)
    {
    }

    internal SystemThemeProvider(Func<SystemTheme?> readTheme)
    {
        _readTheme = readTheme ?? throw new ArgumentNullException(nameof(readTheme));
    }

    public bool IsSupported => true;
    public event EventHandler<ThemeChangedEventArgs>? Changed;

    public SystemTheme? GetCurrentTheme()
    {
        try
        {
            return _readTheme();
        }
        catch (Exception error)
        {
            HarmonyOSErrors.Log(error);
            return null;
        }
    }

    public void StartWatching()
    {
        if (_watching) return;
        _watching = true;
        HarmonyOSContext.ActiveThemeProvider = new(this);
    }

    public void StopWatching()
    {
        _watching = false;
        if (HarmonyOSContext.ActiveThemeProvider?.TryGetTarget(out var active) == true && ReferenceEquals(active, this))
            HarmonyOSContext.ActiveThemeProvider = null;
    }

    public void NotifyColorModeChanged(int colorMode)
    {
        if (MapColorMode(colorMode) is { } theme) NotifyChanged(theme);
    }

    internal void NotifyChanged(SystemTheme theme)
    {
        if (_watching) Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }

    internal static SystemTheme? MapColorMode(int colorMode) => colorMode switch
    {
        OhosColorModeDark => SystemTheme.Dark,
        OhosColorModeLight => SystemTheme.Light,
        _ => null,
    };

    private static SystemTheme? ReadFromHostApi()
    {
        // The host knows the mode of the application only, which can be the application's own choice.
        if (ApplicationColorMode.System is { } known) return known;
        if (!HarmonyOSContext.HasHostApi)
            return null;
        var getConfig = HarmonyOSContext.HostApi.GetSystemConfig;
        if (getConfig is null)
            return null;

        int colorMode = -1;
        float fontScale = 1.0f;
        int rc = getConfig(&colorMode, &fontScale, null, 0);
        return rc == 0 ? MapColorMode(colorMode) : null;
    }
}
