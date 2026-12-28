using Foundation;
namespace MicroSugar.Mxui.PlatformPreferences;
public abstract class AppleSystemLanguageSource : Localization.PlatformSystemLanguageSource
{
    private readonly List<NSObject> _observers = new();
    private readonly NSString _activeNotification;
    protected AppleSystemLanguageSource(NSString activeNotification)=>_activeNotification=activeNotification;
    protected override string? ReadLanguage() => NSLocale.PreferredLanguages.FirstOrDefault();
    protected override void StartCore()
    {
        var center = NSNotificationCenter.DefaultCenter;
        _observers.Add(center.AddObserver(NSLocale.CurrentLocaleDidChangeNotification, _ => Refresh()));
        _observers.Add(center.AddObserver(_activeNotification, _ => Refresh()));
    }
    protected override void StopCore()
    {
        var observers = _observers.ToArray(); _observers.Clear(); var errors = new List<Exception>();
        foreach (var observer in observers)
        {
            try { NSNotificationCenter.DefaultCenter.RemoveObserver(observer); } catch (Exception error) { errors.Add(error); }
            try { observer.Dispose(); } catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count > 0) throw new AggregateException(errors);
    }
}
