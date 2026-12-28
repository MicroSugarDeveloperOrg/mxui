using global::Android.App;
using global::Android.Content;
using global::Android.Content.Res;

namespace MicroSugar.Mxui.Android;

/// <summary>Device configuration observations independent of the current viewport and renderer.
/// A touchscreen or attached mouse is a capability, not an input preference.</summary>
public sealed class AdaptiveEnvironmentProvider(IMxuiApplication application) : AdaptiveEnvironmentProviderBase(application,
    "Mxui.Android.AdaptiveEnvironment", new(AdaptivePlatform.Android, host: "Android"))
{
    private global::Android.App.Application? _application;
    private Components? _components;
    private AdaptiveEnvironmentSnapshot _observed = new(AdaptivePlatform.Android, host: "Android");
    protected override AdaptiveEnvironmentSnapshot ReadCurrent() => _observed;
    private static AdaptiveEnvironmentSnapshot Read(Configuration? configuration)
    {
        var idiom = configuration is null ? AdaptiveIdiom.Unknown :
            (configuration.UiMode & UiMode.TypeMask) == UiMode.TypeTelevision ? AdaptiveIdiom.TV :
            configuration.SmallestScreenWidthDp >= 600 ? AdaptiveIdiom.Tablet :
            configuration.SmallestScreenWidthDp > 0 ? AdaptiveIdiom.Phone : AdaptiveIdiom.Unknown;
        return new(AdaptivePlatform.Android, idiom, host: "Android");
    }
    protected override void StartCore(long version)
    {
        var application = _application = AndroidContext.CurrentActivity?.Application ?? global::Android.App.Application.Context as global::Android.App.Application
            ?? throw new InvalidOperationException("Android Application has not been initialized.");
        _components = new Components(configuration =>
        {
            if (!IsCurrent(version)) return;
            _observed = Read(configuration); Notify(version);
        });
        application.RegisterComponentCallbacks(_components);
        if (!IsCurrent(version)) return;
        _observed = Read(AndroidContext.CurrentActivity?.Resources?.Configuration ?? application.Resources?.Configuration);
    }
    protected override void StopCore()
    {
        var application = _application; var components = _components; _application = null; _components = null;
        try { if (components is not null) application?.UnregisterComponentCallbacks(components); }
        finally { components?.Dispose(); _observed = new(AdaptivePlatform.Android, host: "Android"); }
    }
    private sealed class Components(Action<Configuration> changed) : Java.Lang.Object, IComponentCallbacks2
    {
        public void OnConfigurationChanged(Configuration configuration) => changed(configuration);
        public void OnLowMemory() { }
        public void OnTrimMemory(TrimMemory level) { }
    }
}
