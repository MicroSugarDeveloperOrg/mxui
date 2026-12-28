using System;

namespace MicroSugar.Mxui.Wasm;

internal static class ViewCallbacks
{
    internal static Action Weak(Action callback)
    {
        var weak = new WeakReference<Action>(callback);
        return () => { if (weak.TryGetTarget(out var target)) target(); };
    }

    internal static Func<bool> Weak(Func<bool> callback)
    {
        var weak = new WeakReference<Func<bool>>(callback);
        return () => weak.TryGetTarget(out var target) && target();
    }
}
