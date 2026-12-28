using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingSoftKeyboard
{
    private static readonly ConditionalWeakTable<DrawingScene, List<WeakReference<DrawingSoftKeyboard>>> AutomaticRegistrations = new();
    private DrawingScene? _automaticRegistrationScene;
    internal bool IsAutomaticKeyboard { get; set; }
    internal static DrawingSoftKeyboard[] GetLoadedKeyboards(DrawingScene scene)
    {
        if (!AutomaticRegistrations.TryGetValue(scene, out var values)) return Array.Empty<DrawingSoftKeyboard>();
        var live = new List<DrawingSoftKeyboard>();
        for (var index = values.Count - 1; index >= 0; index--)
            if (values[index].TryGetTarget(out var keyboard) && !keyboard.IsDisposed && keyboard.IsPresentationLoaded && ReferenceEquals(keyboard.VisualRoot, scene)) live.Add(keyboard);
            else values.RemoveAt(index);
        live.Reverse(); return live.ToArray();
    }
    internal void UpdateAutomaticRegistration()
    {
        var next = !IsDisposed && IsPresentationLoaded && !IsPresentationSuspended ? VisualRoot as DrawingScene : null;
        var previous = _automaticRegistrationScene;
        if (ReferenceEquals(previous, next)) return;
        _automaticRegistrationScene = next;
        if (previous is not null)
        {
            if (AutomaticRegistrations.TryGetValue(previous, out var old))
                old.RemoveAll(value => !value.TryGetTarget(out var keyboard) || ReferenceEquals(keyboard, this));
            previous.NotifySoftKeyboardsChanged();
        }
        if (next is not null)
        {
            AutomaticRegistrations.GetValue(next, static _ => new()).Add(new(this));
            next.NotifySoftKeyboardsChanged();
        }
    }
}

public sealed partial class DrawingScene
{
    internal event EventHandler? SoftKeyboardsChanged;
    internal void NotifySoftKeyboardsChanged() => SoftKeyboardsChanged?.Invoke(this, EventArgs.Empty);
}
