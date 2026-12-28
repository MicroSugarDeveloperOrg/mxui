using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Windows application-color preference, independent of any toolkit window or app override.
/// The broadcast watch is created/stopped on the application thread after DPI initialization.</summary>
internal sealed class WindowsSystemThemeProvider : ISystemThemeProvider
{
    private WindowsUiPreferenceWatch? _watch;
    private readonly Func<SystemTheme?> _read;
    private SystemTheme? _last;
    public bool IsSupported => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public event EventHandler<ThemeChangedEventArgs>? Changed;
    public WindowsSystemThemeProvider() : this(ReadPreference) { }
    internal WindowsSystemThemeProvider(Func<SystemTheme?> read) => _read = read;
    public SystemTheme? GetCurrentTheme() => IsSupported ? _read() : null;
    private static SystemTheme? ReadPreference()
    {
        uint size = 4;
        var result = RegGetValueW(new IntPtr(unchecked((int)0x80000001)),
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme",
            0x10, out _, out var value, ref size);
        // A missing preference uses Windows' light default; other read failures remain unknown.
        return result == 2 ? SystemTheme.Light : result == 0 && size == 4
            ? value == 0 ? SystemTheme.Dark : SystemTheme.Light : null;
    }
    public void StartWatching()
    {
        if (!IsSupported || _watch is not null) return;
        _last = GetCurrentTheme();
        var watch = new WindowsUiPreferenceWatch(OnChanged);
        try { watch.Start(); _watch = watch; }
        catch { watch.Dispose(); throw; }
    }
    private void OnChanged()
    {
        var current = GetCurrentTheme();
        if (current == _last) return;
        _last = current;
        if (current is SystemTheme theme) Changed?.Invoke(this, new ThemeChangedEventArgs(theme));
    }
    public void StopWatching() { _watch?.Dispose(); _watch = null; }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegGetValueW(IntPtr key, string subkey, string value, uint flags,
        out uint type, out uint data, ref uint size);
}
