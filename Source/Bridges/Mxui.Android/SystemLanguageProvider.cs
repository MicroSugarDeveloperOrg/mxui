using global::Android.App;
using global::Android.Content;
using global::Android.Content.Res;
using global::Android.OS;
namespace MicroSugar.Mxui.Android;

/// <summary>Application callbacks work with MxuiActivity and third-party Activity hosts.</summary>
public sealed class SystemLanguageProvider : Localization.PlatformSystemLanguageSource
{
    private Application? _application;
    private Callbacks? _callbacks;
    private string? _notificationLanguage;
    protected override string? ReadLanguage()
    {
        if (_notificationLanguage is not null) return _notificationLanguage;
        var configuration = AndroidContext.CurrentActivity?.Resources?.Configuration ?? _application?.Resources?.Configuration;
        return configuration?.Locales?.Get(0)?.ToLanguageTag();
    }
    protected override void StartCore()
    {
        _application = AndroidContext.CurrentActivity?.Application ?? Application.Context as Application
            ?? throw new InvalidOperationException("Android Application is not initialized.");
        _callbacks = new Callbacks(configuration=>{_notificationLanguage=configuration.Locales?.Get(0)?.ToLanguageTag();Refresh();},()=>{_notificationLanguage=null;Refresh();});
        _application.RegisterComponentCallbacks(_callbacks);
        _application.RegisterActivityLifecycleCallbacks(_callbacks);
    }
    protected override void StopCore()
    {
        var app = _application; var callbacks = _callbacks; _application = null; _callbacks = null;
        if (callbacks is null) return;
        try { app?.UnregisterComponentCallbacks(callbacks); }
        finally { try { app?.UnregisterActivityLifecycleCallbacks(callbacks); } finally { callbacks.Dispose(); } }
    }
    private sealed class Callbacks(Action<Configuration> changed, Action resumed) : Java.Lang.Object, IComponentCallbacks2, Application.IActivityLifecycleCallbacks
    {
        public void OnConfigurationChanged(Configuration configuration) => changed(configuration);
        public void OnActivityResumed(Activity activity) => resumed();
        public void OnActivityCreated(Activity activity, Bundle? state) { }
        public void OnActivityStarted(Activity activity) { }
        public void OnActivityPaused(Activity activity) { }
        public void OnActivityStopped(Activity activity) { }
        public void OnActivitySaveInstanceState(Activity activity, Bundle state) { }
        public void OnActivityDestroyed(Activity activity) { }
        public void OnLowMemory() { }
        public void OnTrimMemory(TrimMemory level) { }
    }
}
