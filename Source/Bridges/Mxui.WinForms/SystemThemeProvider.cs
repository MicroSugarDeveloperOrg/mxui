namespace MicroSugar.Mxui.WinForms;

/// <summary>Windows application-color preference and broadcasts, available before windows exist.</summary>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    private readonly PlatformPreferences.WindowsSystemThemeProvider _source = new();
    public bool IsSupported => _source.IsSupported;
    public SystemTheme? GetCurrentTheme() => _source.GetCurrentTheme();
    public void StartWatching() => _source.StartWatching();
    public void StopWatching() => _source.StopWatching();
    public event EventHandler<ThemeChangedEventArgs>? Changed { add => _source.Changed += value; remove => _source.Changed -= value; }
}
