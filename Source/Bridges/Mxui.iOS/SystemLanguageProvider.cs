namespace MicroSugar.Mxui.iOS;
public sealed class SystemLanguageProvider : PlatformPreferences.AppleSystemLanguageSource
{
    public SystemLanguageProvider() : base(UIApplication.DidBecomeActiveNotification) { }
}
