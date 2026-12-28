using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

/// <summary>GTK runs on multiple systems: Windows preferences on Windows, XDG Portal on Linux.</summary>
public sealed class SystemThemeProvider : ISystemThemeProvider
{
    private readonly ISystemThemeProvider? _source = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
        ? new PlatformPreferences.WindowsSystemThemeProvider()
        : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? new PortalTheme.SystemThemeProvider() : null;
    public bool IsSupported => _source?.IsSupported ?? false;
    public SystemTheme? GetCurrentTheme() => _source?.GetCurrentTheme() ?? (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? PlatformPreferences.GtkSystemThemeBaseline.Current : null);
    private bool _watching;
    public void StartWatching() { if (_watching) return; _watching = true; if (_source is not null) _source.Changed += SourceChanged; PlatformPreferences.GtkSystemThemeBaseline.Changed += BaselineChanged; _source?.StartWatching(); }
    public void StopWatching() { if (!_watching) return; _watching = false; if (_source is not null) _source.Changed -= SourceChanged; PlatformPreferences.GtkSystemThemeBaseline.Changed -= BaselineChanged; _source?.StopWatching(); }
    public event EventHandler<ThemeChangedEventArgs>? Changed;
    private void SourceChanged(object? sender, ThemeChangedEventArgs args)
    { if (_source is PortalTheme.SystemThemeProvider portal && !portal.LastSignalHasPreference) { if (PlatformPreferences.GtkSystemThemeBaseline.Current is { } baseline) Changed?.Invoke(this, new(baseline)); } else Changed?.Invoke(this, args); }
    private void BaselineChanged(SystemTheme theme) { if (_watching && RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && _source?.GetCurrentTheme() is null) Changed?.Invoke(this, new(theme)); }
}
