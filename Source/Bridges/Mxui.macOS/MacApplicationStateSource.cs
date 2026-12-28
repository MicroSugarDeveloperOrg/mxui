namespace MicroSugar.Mxui.macOS;

/// <summary>应用激活不等于窗口激活，也不等于移动平台的前后台/挂起。</summary>
internal sealed class MacApplicationStateSource : ApplicationStateSourceBase
{
    NSObject? _active, _inactive;
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version)
    {
        var center = NSNotificationCenter.DefaultCenter;
        _active = center.AddObserver(NSApplication.DidBecomeActiveNotification,
            _ => Publish(version, new(activity: ApplicationActivity.Active)));
        _inactive = center.AddObserver(NSApplication.DidResignActiveNotification,
            _ => Publish(version, new(activity: ApplicationActivity.Inactive)));
        Publish(version, new(activity: NSApplication.SharedApplication.Active ? ApplicationActivity.Active : ApplicationActivity.Inactive));
    }
    protected override void StopCore()
    {
        var active = _active; var inactive = _inactive; _active = _inactive = null;
        try { Remove(active); } finally { Remove(inactive); }
    }
    static void Remove(NSObject? token)
    {
        if (token is null) return;
        try { NSNotificationCenter.DefaultCenter.RemoveObserver(token); } finally { token.Dispose(); }
    }
}
