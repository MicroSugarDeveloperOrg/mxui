namespace MicroSugar.Mxui.iOS;

/// <summary>UIApplication 汇总所有 scene；后台通知不是 OS 已挂起的证明。</summary>
internal sealed class iOSApplicationStateSource : ApplicationStateSourceBase
{
    readonly List<NSObject> _observers = new();
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Visibility | ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version)
    {
        var center = NSNotificationCenter.DefaultCenter;
        void Observe(NSString name, ApplicationVisibility visibility, ApplicationActivity activity) =>
            _observers.Add(center.AddObserver(name, _ => Publish(version, new(visibility, activity))));
        Observe(UIApplication.DidBecomeActiveNotification, ApplicationVisibility.Foreground, ApplicationActivity.Active);
        Observe(UIApplication.WillResignActiveNotification, ApplicationVisibility.Foreground, ApplicationActivity.Inactive);
        Observe(UIApplication.DidEnterBackgroundNotification, ApplicationVisibility.Background, ApplicationActivity.Inactive);
        Observe(UIApplication.WillEnterForegroundNotification, ApplicationVisibility.Foreground, ApplicationActivity.Inactive);
        var state = UIApplication.SharedApplication.ApplicationState;
        Publish(version, new(state == UIApplicationState.Background ? ApplicationVisibility.Background : ApplicationVisibility.Foreground,
            state == UIApplicationState.Active ? ApplicationActivity.Active : ApplicationActivity.Inactive));
    }
    protected override void StopCore()
    {
        var observers = _observers.ToArray(); _observers.Clear();
        var errors = new List<Exception>();
        foreach (var observer in observers)
        {
            try { NSNotificationCenter.DefaultCenter.RemoveObserver(observer); } catch (Exception error) { errors.Add(error); }
            try { observer.Dispose(); } catch (Exception error) { errors.Add(error); }
        }
        if (errors.Count != 0) throw new AggregateException(errors);
    }
}
