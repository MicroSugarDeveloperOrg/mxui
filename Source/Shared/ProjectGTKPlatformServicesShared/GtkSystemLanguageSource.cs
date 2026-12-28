using MicroSugar.Mxui.Localization;
namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>GTK is multi-platform: select OS language notifications without referencing a GTK binding.</summary>
public class GtkSystemLanguageSource : PlatformSystemLanguageSource
{
    private IPlatformSystemLanguageSource? _source;
    protected override string? ReadLanguage() => _source?.Current.Name;
    protected override void StartCore()
    {
        _source = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? new WindowsSystemLanguageSource() :
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) ? new CoreFoundationLanguageSource() : new LinuxSystemLanguageSource();
        _source.Changed += ChangedSource; _source.Start();
    }
    private void ChangedSource(object? sender, EventArgs args) => Refresh();
    protected override void StopCore() { var source = _source; _source = null; if (source is not null) { source.Changed -= ChangedSource; source.Dispose(); } }
}
