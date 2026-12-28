using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.PlatformPreferences;

internal sealed class GtkSystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    WindowsUiPreferenceWatch? _windows;
    PortalUiPreferenceClient? _portal;
    const SystemUiPreferenceCapabilities WindowsCapabilities = SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion | SystemUiPreferenceCapabilities.ForcedColors;
    static bool Windows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public override SystemUiPreferenceCapabilities Capabilities => Windows ? WindowsCapabilities : _portal?.Capabilities ?? SystemUiPreferenceCapabilities.None;
    protected override SystemUiPreferencesSnapshot ReadCurrent() => Windows ? WindowsUiPreferenceReader.Read() : _portal?.Snapshot ?? SystemUiPreferencesSnapshot.Unknown;
    protected override void StartCore(long version)
    {
        if (Windows) { _windows = new(() => Notify(version)); _windows.Start(); }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) { _portal = new(() => Notify(version)); _portal.Start(); }
    }
    public override SystemUiPreferencesSnapshot Refresh() { _portal?.RequestRefresh(); return base.Refresh(); }
    protected override void StopCore()
    {
        var windows = _windows; var portal = _portal; _windows = null; _portal = null;
        try { windows?.Dispose(); } finally { portal?.Dispose(); }
    }
}
