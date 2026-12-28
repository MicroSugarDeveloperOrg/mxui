namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Desktop toolkit baseline, captured before application theme writes.
/// Explicit portal preferences win; no preference resolves the original toolkit style.</summary>
internal static class GtkSystemThemeBaseline
{
    private static int _theme = -1;
    internal static event Action<SystemTheme>? Changed;
    internal static SystemTheme? Current { get { var value = System.Threading.Volatile.Read(ref _theme); return value < 0 ? null : (SystemTheme)value; } }
    internal static SystemTheme Resolve(string? name, bool preferDark)
        => preferDark || (name?.Split('-').Any(part => part.Equals("dark", StringComparison.OrdinalIgnoreCase)) ?? false) ? SystemTheme.Dark : SystemTheme.Light;
    internal static void Observe(string? name, bool preferDark)
    { var theme = Resolve(name, preferDark); if (System.Threading.Interlocked.Exchange(ref _theme, (int)theme) == (int)theme) return; Changed?.Invoke(theme); }
}
