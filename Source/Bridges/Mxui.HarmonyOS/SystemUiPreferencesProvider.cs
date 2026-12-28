namespace MicroSugar.Mxui.HarmonyOS;

internal sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    private Action? _changed;
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.TextScale |
        (HarmonyOSContext.ReducedMotion.HasValue ? SystemUiPreferenceCapabilities.ReducedMotion : SystemUiPreferenceCapabilities.None);

    protected override SystemUiPreferencesSnapshot ReadCurrent()
        => new(reducedMotion: HarmonyOSContext.ReducedMotion, textScaleFactor: HarmonyOSContext.SystemFontScale);

    protected override void StartCore(long version)
    {
        _changed = () => Notify(version);
        HarmonyOSContext.PreferencesChanged += _changed;
    }

    protected override void StopCore()
    {
        HarmonyOSContext.PreferencesChanged -= _changed;
        _changed = null;
    }
}
