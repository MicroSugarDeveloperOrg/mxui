using ObjCRuntime;
using UIKit;

namespace MicroSugar.Mxui.iOS;

/// <summary>Connects a single-window Mxui application to UIKit scenes on the UI thread.</summary>
public abstract class MxuiWindowSceneDelegate : UIWindowSceneDelegate
{
    // UIKit serializes scene callbacks on its main thread. A reconnect may arrive
    // before startup returns, even synchronously from inside StartApplicationAsync.
    private static readonly Dictionary<Type, Task<bool>> Startups = new();
    private static WeakReference<MxuiWindowSceneDelegate>? _owner;
    private UIWindowScene? _scene;
    private long _generation;

    protected MxuiWindowSceneDelegate() { }
    protected MxuiWindowSceneDelegate(NativeHandle handle) : base(handle) { }

    /// <summary>Starts the application once per concrete delegate type. False leaves the scene unattached.</summary>
    protected abstract Task<bool> StartApplicationAsync();

    public override UIWindow? Window { get; set; }

    public override async void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene next) return;
        if (_owner is not null && _owner.TryGetTarget(out var previous) && previous != this)
            previous.Detach();
        _owner = new(this);
        _scene = next;
        var generation = ++_generation;
        var type = GetType();
        if (!Startups.TryGetValue(type, out var startup))
        {
            var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Startups.Add(type, startup = pending.Task);
            try { pending.SetResult(await StartApplicationAsync()); }
            catch
            {
                pending.SetResult(false);
                throw;
            }
        }
        if (!await startup || generation != _generation || _scene != next ||
            IOSContext.MainWindow is not { } window) return;

        Window = window;
        if (window.WindowScene != next)
        {
            window.WindowScene = next;
            window.MakeKeyAndVisible();
        }
    }

    public override void DidDisconnect(UIScene scene)
    {
        if (_scene == scene) Detach();
    }

    private void Detach()
    {
        ++_generation;
        _scene = null;
        Window = null;
    }
}
