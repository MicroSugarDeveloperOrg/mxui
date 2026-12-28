namespace MicroSugar.Mxui.iOS;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    readonly List<NSObject> _observers = new();
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.Contrast |
        SystemUiPreferenceCapabilities.ReducedMotion | SystemUiPreferenceCapabilities.TextSizeCategory;
    protected override SystemUiPreferencesSnapshot ReadCurrent() => new(
        UIAccessibility.DarkerSystemColorsEnabled ? SystemContrastPreference.More : SystemContrastPreference.NoPreference,
        UIAccessibility.IsReduceMotionEnabled, textSizeCategory: UIApplication.SharedApplication.PreferredContentSizeCategory.ToString());
    protected override void StartCore(long version)
    {
        var center = NSNotificationCenter.DefaultCenter;
        foreach (var name in new[] { UIApplication.DarkerSystemColorsStatusDidChangeNotification,
            UIApplication.ReduceMotionStatusDidChangeNotification, UIApplication.ContentSizeCategoryChangedNotification,
            UIApplication.DidBecomeActiveNotification })
            _observers.Add(center.AddObserver(name, _ => Notify(version)));
    }
    protected override void StopCore()
    {
        var observers = _observers.ToArray(); _observers.Clear(); var errors = new List<Exception>();
        foreach (var observer in observers)
        {
            try { NSNotificationCenter.DefaultCenter.RemoveObserver(observer); } catch (Exception error) { errors.Add(error); }
            try { observer.Dispose(); } catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count != 0) throw new AggregateException(errors);
    }
}
