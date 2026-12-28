namespace MicroSugar.Mxui.WinForms;
public sealed class SystemLanguageProvider : Localization.PlatformSystemLanguageSource
{
    private readonly PlatformPreferences.WindowsSystemLanguageSource _source = new();
    protected override string? ReadLanguage() => _source.Current.Name;
    protected override void StartCore() { _source.Changed += ChangedSource; _source.Start(); }
    private void ChangedSource(object? sender, EventArgs args) => Refresh();
    protected override void StopCore() { _source.Changed -= ChangedSource; _source.Dispose(); }
}
