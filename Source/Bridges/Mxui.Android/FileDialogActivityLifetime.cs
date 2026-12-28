using Android.App;
using Android.OS;

namespace MicroSugar.Mxui.Android;

internal sealed class FileDialogActivityLifetime : Java.Lang.Object, Application.IActivityLifecycleCallbacks
{
    private readonly Activity _owner;
    private readonly Application _application;
    private readonly CancellationTokenSource _destroyed = new();

    internal FileDialogActivityLifetime(Activity owner)
    {
        _owner = owner;
        _application = owner.Application ?? throw new InvalidOperationException("The Activity has no Application.");
        _application.RegisterActivityLifecycleCallbacks(this);
    }

    internal CancellationToken Token => _destroyed.Token;

    public void OnActivityDestroyed(Activity activity)
    {
        if (ReferenceEquals(activity, _owner)) _destroyed.Cancel();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _application.UnregisterActivityLifecycleCallbacks(this);
            _destroyed.Dispose();
        }
        base.Dispose(disposing);
    }

    public void OnActivityCreated(Activity activity, Bundle? state) { }
    public void OnActivityStarted(Activity activity) { }
    public void OnActivityResumed(Activity activity) { }
    public void OnActivityPaused(Activity activity) { }
    public void OnActivityStopped(Activity activity) { }
    public void OnActivitySaveInstanceState(Activity activity, Bundle state) { }
}
