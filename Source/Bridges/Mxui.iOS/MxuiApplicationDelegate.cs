using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>
/// Optional UIKit application delegate base for Mxui lifecycle forwarding.
/// Applications retain FinishedLaunching and their explicit service registration.
/// </summary>
/// <remarks>
/// UIKit does not guarantee WillTerminate when an application is killed in the
/// background. This base does not convert backgrounding into application shutdown.
/// Hosts with another delegate base may keep the public notification APIs.
/// </remarks>
public class MxuiApplicationDelegate : UIApplicationDelegate
{
    private bool _terminationForwarded;
    private bool _disposed;
    private readonly List<NSObject> _observers = new();

    /// <summary>Register process lifecycle notifications without legacy delegate callbacks.</summary>
    public MxuiApplicationDelegate()
    {
        try
        {
            var center = NSNotificationCenter.DefaultCenter;
            _observers.Add(center.AddObserver(UIApplication.DidEnterBackgroundNotification,
                _ => { if (!_disposed) IOSTrayNotifications.OnApplicationDidEnterBackground(); }));
            _observers.Add(center.AddObserver(UIApplication.WillEnterForegroundNotification,
                _ => { if (!_disposed) IOSTrayNotifications.OnApplicationWillEnterForeground(); }));
        }
        catch { ReleaseObservers(); throw; }
    }
    /// <summary>Adds the key window's NativeMenu to the iPadOS / Mac Catalyst main menu bar.</summary>
    // UIKit sends buildMenuWithBuilder: along the responder chain, which ends at the application delegate.
    [Export("buildMenuWithBuilder:")]
    public virtual void BuildMenu(IUIMenuBuilder builder) => iOSNativeMenu.Build(builder);

    /// <inheritdoc />
    public override UIWindow? Window { get; set; }

    /// <inheritdoc />
    public override void WillTerminate(UIApplication application)
    {
        // UIApplicationDelegate's optional callback has no base implementation.
        if (_terminationForwarded) return;
        _terminationForwarded = true;
        var window = IOSContext.MainWindow;
        var callbacks = IOSContext.ShutdownCallbacks;
        IOSContext.ShutdownCallbacks = null;
        try
        {
            try { callbacks?.OnStopping?.Invoke(); }
            finally { callbacks?.OnStopped?.Invoke(); }
        }
        finally
        {
            if (ReferenceEquals(IOSContext.MainWindow, window)) IOSContext.MainWindow = null;
            if (ReferenceEquals(Window, window)) Window = null;
        }
    }

    private void ReleaseObservers()
    {
        _disposed = true;
        var observers = _observers.ToArray(); _observers.Clear();
        List<Exception>? errors = null;
        foreach (var observer in observers)
        {
            try { NSNotificationCenter.DefaultCenter.RemoveObserver(observer); }
            catch (Exception error) { (errors ??= new()).Add(error); }
            try { observer.Dispose(); }
            catch (Exception error) { (errors ??= new()).Add(error); }
        }
        if (errors is not null) throw new AggregateException(errors);
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        try { if (disposing) ReleaseObservers(); }
        finally { base.Dispose(disposing); }
    }
}
