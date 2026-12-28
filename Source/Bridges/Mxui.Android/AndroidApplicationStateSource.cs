using global::Android.App;
using global::Android.OS;

namespace MicroSugar.Mxui.Android;

internal sealed class AndroidApplicationStateSource : ApplicationStateSourceBase
{
    Application? _application;
    Callbacks? _callbacks;
    Handler? _handler;
    public override ApplicationStateCapabilities Capabilities => ApplicationStateCapabilities.Visibility | ApplicationStateCapabilities.Activity;
    protected override void StartCore(long version)
    {
        _application = AndroidContext.CurrentActivity?.Application ?? Application.Context as Application
            ?? throw new InvalidOperationException("Android Application has not been initialized.");
        _handler = new Handler(Looper.MainLooper!);
        _callbacks = new Callbacks(this, version, _handler);
        _application.RegisterActivityLifecycleCallbacks(_callbacks);
        // OnCreate 中注册时尚未收到 OnStart；不把创建窗口猜成 Foreground。
    }
    protected override void StopCore()
    {
        var app = _application; var callbacks = _callbacks; var handler = _handler;
        _application = null; _callbacks = null; _handler = null;
        try { if (callbacks is not null) app?.UnregisterActivityLifecycleCallbacks(callbacks); }
        finally
        {
            callbacks?.Clear();
            try { handler?.RemoveCallbacksAndMessages(null); }
            finally { try { callbacks?.Dispose(); } finally { handler?.Dispose(); } }
        }
    }
    sealed class Callbacks(AndroidApplicationStateSource owner, long version, Handler handler) : Java.Lang.Object, Application.IActivityLifecycleCallbacks
    {
        readonly ApplicationActivityTracker<Activity> _tracker = new();
        long _pending;
        public void Clear() { ++_pending; _tracker.Clear(); }
        void Update()
        {
            if (!owner.IsCurrent(version)) return;
            var pending = ++_pending;
            var state = _tracker.Current;
            if (state.Activity == ApplicationActivity.Active) { owner.Publish(version, state); return; }
            // 合并同一消息轮次中 Activity 切换/重建的 pause-stop-start，旧任务由租期和序号门禁拒绝。
            handler.Post(() => { if (owner.IsCurrent(version) && pending == _pending) owner.Publish(version, _tracker.Current); });
        }
        public void OnActivityCreated(Activity activity, Bundle? bundle) { }
        public void OnActivityStarted(Activity activity) { if (!owner.IsCurrent(version)) return; _tracker.Started(activity); Update(); }
        public void OnActivityResumed(Activity activity) { if (!owner.IsCurrent(version)) return; _tracker.Resumed(activity); Update(); }
        public void OnActivityPaused(Activity activity) { if (!owner.IsCurrent(version)) return; _tracker.Paused(activity); Update(); }
        public void OnActivityStopped(Activity activity) { if (!owner.IsCurrent(version)) return; _tracker.Stopped(activity); Update(); }
        public void OnActivityDestroyed(Activity activity) { if (!owner.IsCurrent(version)) return; _tracker.Stopped(activity); Update(); }
        public void OnActivitySaveInstanceState(Activity activity, Bundle bundle) { }
    }
}
