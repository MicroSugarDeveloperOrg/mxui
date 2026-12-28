using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

// GTK settings choose a native toolkit theme; they do not style drawing controls.
// Fixed names such as Mint-Y-Dark-Aqua do not respond to prefer-dark alone.
internal static class GtkThemeVariantPolicy
{
    internal static string Select(string original, bool dark, Func<string, bool> installed,
        Func<string, bool> hasDarkVariant)
    {
        original = string.IsNullOrWhiteSpace(original) ? "Adwaita" : original;
        var parts = original.Split('-').ToList();
        var variant = parts.FindIndex(part => part.Equals("dark", StringComparison.OrdinalIgnoreCase) || part.Equals("light", StringComparison.OrdinalIgnoreCase));
        var candidates = new List<string>();
        if (variant >= 0)
        {
            var currentDark = parts[variant].Equals("dark", StringComparison.OrdinalIgnoreCase);
            if (currentDark == dark) return original;
            var replacement = new List<string>(parts);
            replacement[variant] = dark ? "Dark" : "Light";
            candidates.Add(string.Join("-", replacement));
            replacement[variant] = dark ? "dark" : "light";
            candidates.Add(string.Join("-", replacement));
            parts.RemoveAt(variant);
            candidates.Add(string.Join("-", parts));
        }
        else
        {
            // Many distributions ship a gtk-dark.css in the same theme folder.
            if (!dark || original.Equals("Adwaita", StringComparison.OrdinalIgnoreCase) || hasDarkVariant(original)) return original;
            candidates.Add(original + "-dark");
            candidates.Add(original + "-Dark");
            for (var index = parts.Count - 1; index > 0; index--)
            {
                var replacement = new List<string>(parts); replacement.Insert(index, "Dark");
                candidates.Add(string.Join("-", replacement));
            }
        }
        foreach (var candidate in candidates.Distinct(StringComparer.Ordinal))
            if (installed(candidate) && (!dark || candidate.Split('-').Any(part => part.Equals("dark", StringComparison.OrdinalIgnoreCase)) || hasDarkVariant(candidate) || candidate == "Adwaita")) return candidate;
        // An explicit application variant must work even if the installed theme
        // has no counterpart. Adwaita is bundled by GTK; retain the system name
        // in the session so returning to the system choice restores it.
        return "Adwaita";
    }

    internal static IEnumerable<string> ThemeRoots()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (string.IsNullOrWhiteSpace(dataHome)) dataHome = Path.Combine(home, ".local", "share");
        yield return Path.Combine(dataHome, "themes");
        yield return Path.Combine(home, ".themes");
        var dataDirectories = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (string.IsNullOrWhiteSpace(dataDirectories)) dataDirectories = "/usr/local/share:/usr/share";
        foreach (var directory in dataDirectories.Split(Path.PathSeparator))
            if (!string.IsNullOrWhiteSpace(directory)) yield return Path.Combine(directory, "themes");
    }

    internal static bool ThemeFileExists(string theme, int majorVersion, string file)
        => FindThemeFile(theme, majorVersion, file) is not null;

    internal static string? FindThemeFile(string theme, int majorVersion, string file)
    {
        // Theme names are identifiers, never arbitrary paths from configuration.
        if (theme.IndexOfAny(new[] { '/', '\\' }) >= 0 || theme is "." or "..") return null;
        return ThemeRoots().Select(root => Path.Combine(root, theme, $"gtk-{majorVersion}.0", file))
            .FirstOrDefault(File.Exists);
    }
}

internal sealed class GtkNativeThemeSession : IDisposable
{
    private readonly Func<string> _readName;
    private readonly Func<bool> _readDark;
    private readonly Action<string, bool> _write;
    private readonly int _majorVersion;
    private readonly NativeApplicationThemeSession _session;
    private string _systemName, _lastName;
    private bool _systemDark, _lastDark, _writing, _disposed;

    internal GtkNativeThemeSession(IMxuiApplication app, int majorVersion, Func<string> readName,
        Func<bool> readDark, Action<string, bool> write)
    {
        _readName = readName; _readDark = readDark; _write = write; _majorVersion = majorVersion;
        _systemName = _lastName = readName(); _systemDark = _lastDark = readDark();
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) GtkSystemThemeBaseline.Observe(_systemName, _systemDark);
        _session = new(app, Apply, Restore);
    }
    // Called by the bridge's typed GTK notify signal. Our own setting writes are
    // ignored, while a desktop theme change becomes the new restoration baseline.
    internal void SettingsChanged()
    {
        if (_writing || _disposed) return;
        ObserveSystemSettings(); _session.Refresh();
    }
    private void ObserveSystemSettings()
    {
        var name = _readName(); var dark = _readDark();
        if (name == _lastName && dark == _lastDark) return;
        _systemName = _lastName = name; _systemDark = _lastDark = dark;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) GtkSystemThemeBaseline.Observe(name, dark);
    }
    private void Apply(ThemeVariant variant)
    {
        ObserveSystemSettings();
        var dark = Equals(variant, ThemeVariant.Dark);
        var name = RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            ? GtkThemeVariantPolicy.Select(_systemName, dark,
                value => value == "Adwaita" || GtkThemeVariantPolicy.ThemeFileExists(value, _majorVersion, "gtk.css"),
                value => GtkThemeVariantPolicy.ThemeFileExists(value, _majorVersion, "gtk-dark.css"))
            : _systemName;
        Write(name, dark);
    }
    private void Restore() { ObserveSystemSettings(); Write(_systemName, _systemDark); }
    private void Write(string name, bool dark)
    {
        _writing = true;
        try { _lastName = name; _lastDark = dark; _write(name, dark); }
        finally { _writing = false; }
    }
    public void Dispose() { if (_disposed) return; _disposed = true; _session.Dispose(); }
}
