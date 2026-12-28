namespace MicroSugar.Mxui.GTK4;

public sealed class SystemUiPreferencesProvider : ISystemUiPreferencesProvider
{
    readonly MicroSugar.Mxui.PlatformPreferences.GtkSystemUiPreferencesProvider _source = new();
    public SystemUiPreferenceCapabilities Capabilities => _source.Capabilities;
    public SystemUiPreferenceCapabilities NotificationCapabilities => _source.NotificationCapabilities;
    public SystemUiPreferencesSnapshot Current => _source.Current;
    public SystemUiPreferencesSnapshot Refresh() => _source.Refresh();
    public void StartWatching() => _source.StartWatching();
    public void StopWatching() => _source.StopWatching();
    public event EventHandler<SystemUiPreferencesChangedEventArgs>? Changed { add => _source.Changed += value; remove => _source.Changed -= value; }
}
