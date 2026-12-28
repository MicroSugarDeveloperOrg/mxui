using System.Globalization;

namespace MicroSugar.Mxui.Wasm;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    int _handle;
    Action? _callback;
    SystemUiPreferenceCapabilities _capabilities, _notifications;
    public override SystemUiPreferenceCapabilities Capabilities => _capabilities;
    public override SystemUiPreferenceCapabilities NotificationCapabilities => _notifications;
    protected override void StartCore(long version)
    {
        _callback = () => Notify(version);
        _handle = DomApiInterop.WatchSystemUiPreferences(_callback);
        if (_handle == 0) throw new InvalidOperationException("A browser document is required to observe UI preferences.");
    }
    protected override SystemUiPreferencesSnapshot ReadCurrent()
    {
        var data = DomApiInterop.GetSystemUiPreferences(_handle).Split('|');
        if (data.Length != 5 || !int.TryParse(data[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var capabilities) ||
            !int.TryParse(data[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var notifications) ||
            !int.TryParse(data[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var contrast) || contrast < 0 || contrast > 4)
            return SystemUiPreferencesSnapshot.Unknown;
        const SystemUiPreferenceCapabilities supported = SystemUiPreferenceCapabilities.Contrast | SystemUiPreferenceCapabilities.ReducedMotion | SystemUiPreferenceCapabilities.ForcedColors;
        _capabilities = (SystemUiPreferenceCapabilities)capabilities & supported;
        _notifications = (SystemUiPreferenceCapabilities)notifications & _capabilities;
        bool? Boolean(string value) => value == "1" ? true : value == "0" ? false : null;
        return new((SystemContrastPreference)contrast, Boolean(data[3]), forcedColors: Boolean(data[4]));
    }
    protected override void StopCore()
    {
        var handle = _handle; _handle = 0; _callback = null;
        if (handle != 0) DomApiInterop.UnwatchSystemUiPreferences(handle);
    }
}
