using Foundation;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>UIKit's device idiom, never the window size or a compact size class.
/// Input preference remains unknown until explicitly observed or configured.</summary>
public sealed class AdaptiveEnvironmentProvider(IMxuiApplication application) : AdaptiveEnvironmentProviderBase(application,
    "Mxui.iOS.AdaptiveEnvironment", new(AdaptivePlatform.IOS, host: "iOS"))
{
    private readonly List<NSObject> _observers = new();
    protected override AdaptiveEnvironmentSnapshot ReadCurrent() => new(AdaptivePlatform.IOS,
        UIDevice.CurrentDevice.UserInterfaceIdiom switch
        {
            UIUserInterfaceIdiom.Phone => AdaptiveIdiom.Phone,
            UIUserInterfaceIdiom.Pad => AdaptiveIdiom.Tablet,
            UIUserInterfaceIdiom.TV => AdaptiveIdiom.TV,
            _ => AdaptiveIdiom.Unknown
        }, host: "iOS");
    protected override void StartCore(long version)
    {
        var center = NSNotificationCenter.DefaultCenter;
        foreach (var name in new[] { UIApplication.DidBecomeActiveNotification, UIWindow.DidBecomeKeyNotification })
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
