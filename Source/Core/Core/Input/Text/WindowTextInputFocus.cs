using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Input;

// A drawing surface can receive native focus while the user presses a software key.
internal interface IPreservesTextInputFocus { }

/// <summary>UI-thread-only, window-scoped native input memory. Never owns an editor or window.</summary>
internal sealed class WindowTextInputFocus
{
    private static readonly ConditionalWeakTable<IWindow, WindowTextInputFocus> Instances = new();
    private readonly WeakReference<IWindow> _window;
    private WeakReference<ITextInputTarget>? _target;
    private readonly List<WeakReference<MxObject>> _ancestry = new();
    internal event EventHandler? Changed;
    internal bool IsNativeScope { get; private set; }
    private WindowTextInputFocus(IWindow window)
    {
        _window = new(window); window.Closed += Closed;
        if (window.FocusedView is ITextInputTarget target) Set(target);
    }
    internal static WindowTextInputFocus For(IWindow window) => Instances.GetValue(window, static value => new(value));
    private static IWindow? WindowOf(IVirtualView view)
    {
        for (IVirtualView? node = view; node is not null; node = node.Parent)
            if (node is IWindow window) return window;
        return null;
    }
    internal static void NativeFocusChanged(View view)
    {
        if (view.IsDisposed || !view.IsFocused || view is IPreservesTextInputFocus || WindowOf(view) is not { } window) return;
        For(window).Set(view as ITextInputTarget);
    }
    internal ITextInputTarget? Target
    {
        get
        {
            if (_target is null || !_target.TryGetTarget(out var target)) return null;
            if (Valid(target)) return target;
            Set(null); return null;
        }
    }
    private bool Valid(ITextInputTarget target) => target is IVirtualView view && target is not MxObject { IsDisposed: true } &&
        _window.TryGetTarget(out var window) && window is not MxObject { IsDisposed: true } && ReferenceEquals(WindowOf(view), window);
    internal void Clear() => Set(null, false);
    internal bool TryRestore(ITextInputTarget target) => !IsNativeScope && Valid(target) && target is IView view && view.Focus();
    private void Set(ITextInputTarget? target, bool nativeScope = true)
    {
        if (target is not null && !Valid(target)) target = null;
        var old = _target is not null && _target.TryGetTarget(out var previous) ? previous : null;
        if (IsNativeScope == nativeScope && ReferenceEquals(old, target) && (target is not null || _target is null)) return;
        foreach (var weak in _ancestry) if (weak.TryGetTarget(out var node)) { node.ParentChanged -= AncestryChanged; node.Disposed -= AncestryChanged; }
        _ancestry.Clear(); IsNativeScope = nativeScope; _target = target is null ? null : new(target);
        for (var view = target as IVirtualView; view is not null; view = view.Parent)
        {
            if (view is MxObject node) { _ancestry.Add(new(node)); node.ParentChanged += AncestryChanged; node.Disposed += AncestryChanged; }
            if (view is IWindow) break;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
    private void AncestryChanged(object? sender, EventArgs args)
    {
        if (_target is null || !_target.TryGetTarget(out var target) || !Valid(target)) { Set(null); return; }
        // The editor can move between parents inside this same window.
        var saved = target; Clear(); if (Valid(saved)) Set(saved);
    }
    private void Closed(object? sender, EventArgs args) => Clear();
}
