using global::Android.App;
using global::Android.Content;
using global::Android.Content.Res;
using global::Android.Database;
using global::Android.OS;
using Settings = global::Android.Provider.Settings;
using System.Globalization;

namespace MicroSugar.Mxui.Android;

public sealed class SystemUiPreferencesProvider : SystemUiPreferencesProviderBase
{
    Application? _app;
    UiModeManager? _mode;
    Components? _components;
    MotionObserver? _motion;
    ContrastListener? _contrast;
    Handler? _handler;
    public override SystemUiPreferenceCapabilities Capabilities => SystemUiPreferenceCapabilities.TextScale | SystemUiPreferenceCapabilities.ReducedMotion |
        (OperatingSystem.IsAndroidVersionAtLeast(34) ? SystemUiPreferenceCapabilities.Contrast : SystemUiPreferenceCapabilities.None);
    protected override SystemUiPreferencesSnapshot ReadCurrent()
    {
        var app = _app;
        if (app is null) return SystemUiPreferencesSnapshot.Unknown;
        double? scale = app.Resources?.Configuration?.FontScale;
        if (scale is <= 0 || scale.HasValue && (double.IsNaN(scale.Value) || double.IsInfinity(scale.Value))) scale = null;
        bool? motion = null;
        var raw = Settings.Global.GetString(app.ContentResolver, Settings.Global.AnimatorDurationScale);
        if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var duration) && float.IsFinite(duration) && duration >= 0) motion = duration == 0;
        var contrast = SystemContrastPreference.Unknown;
        if (OperatingSystem.IsAndroidVersionAtLeast(34) && _mode is { } mode)
        {
            var level = mode.Contrast;
            if (float.IsFinite(level) && level >= -1 && level <= 1)
                contrast = level > 0 ? SystemContrastPreference.More : level < 0 ? SystemContrastPreference.Less : SystemContrastPreference.NoPreference;
        }
        return new(contrast, motion, scale);
    }
    protected override void StartCore(long version)
    {
        _app = AndroidContext.CurrentActivity?.Application ?? Application.Context as Application
            ?? throw new InvalidOperationException("Android Application has not been initialized.");
        _handler = new Handler(Looper.MainLooper!);
        _components = new Components(() => Notify(version)); _app.RegisterComponentCallbacks(_components);
        _motion = new MotionObserver(_handler, () => Notify(version));
        _app.ContentResolver?.RegisterContentObserver(Settings.Global.GetUriFor(Settings.Global.AnimatorDurationScale)!, false, _motion);
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            _mode = _app.GetSystemService(Context.UiModeService) as UiModeManager;
            if (_mode is not null) { _contrast = new ContrastListener(() => Notify(version)); _mode.AddContrastChangeListener(_app.MainExecutor!, _contrast); }
        }
    }
    protected override void StopCore()
    {
        var app = _app; var components = _components; var motion = _motion; var contrast = _contrast; var mode = _mode; var handler = _handler;
        _app = null; _components = null; _motion = null; _contrast = null; _mode = null; _handler = null;
        var errors = new List<Exception>();
        void Cleanup(Action action) { try { action(); } catch (Exception error) { errors.Add(error); } }
        if (components is not null) Cleanup(() => app?.UnregisterComponentCallbacks(components));
        if (motion is not null) Cleanup(() => app?.ContentResolver?.UnregisterContentObserver(motion));
        if (contrast is not null && mode is not null && OperatingSystem.IsAndroidVersionAtLeast(34)) Cleanup(() => mode.RemoveContrastChangeListener(contrast));
        Cleanup(() => handler?.RemoveCallbacksAndMessages(null));
        Cleanup(() => components?.Dispose()); Cleanup(() => motion?.Dispose()); Cleanup(() => contrast?.Dispose()); Cleanup(() => handler?.Dispose());
        if (errors.Count != 0) throw new AggregateException(errors);
    }
    sealed class Components(Action changed) : Java.Lang.Object, IComponentCallbacks2
    {
        public void OnConfigurationChanged(Configuration configuration) => changed();
        public void OnLowMemory() { }
        public void OnTrimMemory(TrimMemory level) { }
    }
    sealed class MotionObserver(Handler handler, Action changed) : ContentObserver(handler)
    { public override void OnChange(bool selfChange) => changed(); }
    sealed class ContrastListener(Action changed) : Java.Lang.Object, UiModeManager.IContrastChangeListener
    { public void OnContrastChanged(float contrast) => changed(); }
}
