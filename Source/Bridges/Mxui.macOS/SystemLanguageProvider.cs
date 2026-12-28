namespace MicroSugar.Mxui.macOS;
public sealed class SystemLanguageProvider : PlatformPreferences.AppleSystemLanguageSource
{
    public SystemLanguageProvider() : base(NSApplication.DidBecomeActiveNotification) { }
}
