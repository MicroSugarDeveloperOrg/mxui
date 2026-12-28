using MicroSugar.Mxui.PlatformPreferences;
using Microsoft.Win32;

namespace MicroSugar.Mxui.WinForms;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    UserPreferenceChangedEventHandler? _handler;
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion | SystemUiPreferenceCapabilities.ForcedColors;
    protected override SystemUiPreferencesSnapshot ReadCurrent() => WindowsUiPreferenceReader.Read();
    protected override void StartCore(long version)
    {
        _handler = (_, _) => Notify(version);
        SystemEvents.UserPreferenceChanged += _handler;
    }
    protected override void StopCore()
    {
        var handler = _handler; _handler = null;
        if (handler is not null) SystemEvents.UserPreferenceChanged -= handler;
    }
}
