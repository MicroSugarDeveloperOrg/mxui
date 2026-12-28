using Foundation;

namespace MicroSugar.Mxui;

// UI-thread registrations. The notification center can keep both the block and
// its sender filter alive, so match the sender inside the weak callback instead.
internal sealed class WeakViewNotification : IDisposable
{
    // Some names (e.g. accessibility changes) may never fire in a session.
    // Sweep once per GC on subsequent registration, even for those names.
    private static readonly HashSet<WeakViewNotification> active = new();
    private static int generation;
    private readonly WeakReference target;
    private NSObject? token;

    private WeakViewNotification(object owner) => target = new(owner);

    private static void Sweep()
    {
        int current = GC.CollectionCount(0);
        if (generation == current) return;
        generation = current;
        foreach (var observer in active.Where(o => !o.target.IsAlive).ToArray())
            observer.Dispose();
    }

    internal static WeakViewNotification Observe<T>(NSString name, T target,
        Action<T, NSNotification> dispatch, NSObject? sender = null) where T : class
    {
        Sweep();
        // NSClipView and shared field editors may outlive a managed wrapper.
        // The live owner determines the binding lifetime, not the wrapper.
        var handle = sender?.Handle;
        var registration = new WeakViewNotification(target);
        registration.token = NSNotificationCenter.DefaultCenter.AddObserver(name, notification =>
        {
            if (registration.token is null) return;
            if (registration.target.Target is not T owner)
            {
                if (NSThread.IsMain) registration.Dispose();
                else CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(registration.Dispose);
                return;
            }
            if (handle is not null && notification.Object?.Handle != handle) return;
            dispatch(owner, notification);
        });
        active.Add(registration);
        return registration;
    }

    // Native parents retain subviews. A strong event delegate on a child would
    // keep its managed parent (and consequently the whole native tree) alive.
    internal static EventHandler Handler<T>(T target, Action<T, object?, EventArgs> dispatch,
        Action<object, EventHandler> remove) where T : class
    {
        var weak = new WeakReference<T>(target);
        void Invoke(object? sender, EventArgs args)
        {
            if (weak.TryGetTarget(out var owner)) dispatch(owner, sender, args);
            else if (sender is not null) remove(sender, Invoke);
        }
        return Invoke;
    }

    public void Dispose()
    {
        var observer = token;
        active.Remove(this);
        token = null;
        if (observer is null) return;
        NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        observer.Dispose();
    }
}
