namespace MicroSugar.Mxui.Wasm;
public sealed class SystemLanguageProvider : Localization.PlatformSystemLanguageSource
{
    private int _watch;
    protected override string? ReadLanguage() => DomApiInterop.GetSystemLanguage();
    protected override void StartCore() => _watch = DomApiInterop.WatchSystemLanguage(Refresh);
    protected override void StopCore() { var watch = _watch; _watch = 0; if (watch != 0) DomApiInterop.UnwatchSystemLanguage(watch); }
}
