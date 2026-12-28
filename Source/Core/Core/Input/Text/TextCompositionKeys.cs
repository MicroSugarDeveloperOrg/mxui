using System.Runtime.CompilerServices;

namespace MicroSugar.Mxui.Input;

internal interface ITextCompositionKeySession
{
    bool HandleCompositionKey(KeyEventArgs args, bool repeated);
    bool HandleCompositionText(TextInputEventArgs args, Func<bool>? prepare);
    void CancelCompositionKeys();
}
internal interface ITextCompositionKeySource
{
    bool TryHandleCompositionKey(KeyEventArgs args);
}

// A UI-thread-only lease for an application-owned preedit. Native IME events
// never enter this route; neither the target nor its input method is retained.
internal static class TextCompositionKeys
{
    private static readonly ConditionalWeakTable<ITextInputTarget, Entry> Entries = new();
    private static readonly List<WeakReference<Entry>> Held = new();

    internal static IDisposable Register(ITextInputTarget target, ITextCompositionKeySession session, object? scope)
    {
        if (Entries.TryGetValue(target, out var previous) && previous.Owner is { } owner && !ReferenceEquals(owner, session))
            owner.CancelCompositionKeys();
        var entry = Entries.GetValue(target, static key => new(key));
        entry.Session = new(session);
        entry.Scope = scope is null ? null : new(scope);
        return new Lease(entry, ++entry.Version);
    }
    private static bool Eligible(KeyEventArgs args) => !args.Handled && !args.IsComposing && args.Key != Key.ImeProcessed;
    internal static object? NativeScope(ITextInputTarget target)
    {
        for (var view = target as IVirtualView; view is not null; view = view.Parent)
            if (view is IWindow window) return window;
        return null;
    }
    internal static bool SuppressOrphanedKey(KeyEventArgs args, object? scope)
    {
        if (!Eligible(args)) return false;
        foreach (var weak in Held)
            if (weak.TryGetTarget(out var entry) && entry.InScope(scope) && entry.Keys.Contains(args.Key) && entry.Owner is null)
            { args.Handled = true; return true; }
        return false;
    }
    internal static bool KeyDown(ITextInputTarget? target, KeyEventArgs args, object? scope = null)
    {
        if (!Eligible(args)) return false;
        scope ??= target is null ? null : NativeScope(target);
        if (SuppressOrphanedKey(args, scope)) return true;
        if (target is not null && IsEditingKey(args) && Entries.TryGetValue(target, out var paste) && paste.Owner is { } composing)
        { composing.CancelCompositionKeys(); return false; }
        var wordDelete = args.Key is Key.Backspace or Key.Delete &&
            args.Modifiers is ModifierKeys.Ctrl or ModifierKeys.Cmd;
        if (args.Modifiers != ModifierKeys.None && !wordDelete || target is null || !Entries.TryGetValue(target, out var entry)) return false;
        var repeated = entry.Keys.Contains(args.Key);
        if (entry.Owner is not { } owner) return false;
        if (entry.Keys.Count == 0) Held.Add(new(entry));
        entry.Keys.Add(args.Key); // Keep the key-up guard even when handling commits/cancels the session.
        var handled = false;
        try { handled = owner.HandleCompositionKey(args, repeated || args.IsRepeat); }
        finally
        {
            if (!handled && !repeated) entry.Keys.Remove(args.Key);
            if (entry.Keys.Count == 0)
                for (var index = Held.Count - 1; index >= 0; index--)
                    if (!Held[index].TryGetTarget(out var held) || ReferenceEquals(held, entry)) Held.RemoveAt(index);
            entry.Trim();
        }
        if (handled || repeated) args.Handled = true;
        return args.Handled;
    }
    private static bool IsEditingKey(KeyEventArgs args) => args.Key is Key.A or Key.C or Key.X or Key.V or Key.Z or Key.Y or Key.Insert &&
        (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd)) != 0 && (args.Modifiers & ModifierKeys.Alt) == 0 ||
        args.Key is Key.Insert or Key.Delete && args.Modifiers == ModifierKeys.Shift;
    internal static bool IsActive(ITextInputTarget target) => Entries.TryGetValue(target, out var entry) && entry.Owner is not null;
    internal static bool IsOutput(ITextInputTarget target) => Entries.TryGetValue(target, out var entry) && entry.OutputDepth != 0;
    internal static void CancelExternal(ITextInputTarget target)
    {
        if (Entries.TryGetValue(target, out var entry) && entry.OutputDepth == 0) entry.Owner?.CancelCompositionKeys();
    }
    internal static bool TextInput(ITextInputTarget target, TextInputEventArgs args, Func<bool>? prepare = null)
    {
        if (args.Handled || !Entries.TryGetValue(target, out var entry) || entry.OutputDepth != 0 || entry.Owner is not { } owner) return false;
        return owner.HandleCompositionText(args, prepare);
    }
    internal static void SendText(ITextInputTarget target, TextInputEventArgs args)
    {
        var entry = Entries.GetValue(target, static key => new(key)); entry.OutputDepth++;
        try { target.OnTextInput(args); }
        finally { entry.OutputDepth--; entry.Trim(); }
    }
    internal static void SendComposition(ITextInputTarget target, TextCompositionEventArgs args)
    {
        var entry = Entries.GetValue(target, static key => new(key)); entry.OutputDepth++;
        try { target.OnTextComposition(args); }
        finally { entry.OutputDepth--; entry.Trim(); }
    }
    internal static bool KeyUp(KeyEventArgs args, object? scope)
    {
        var handled = false;
        for (var index = Held.Count - 1; index >= 0; index--)
        {
            if (!Held[index].TryGetTarget(out var entry)) { Held.RemoveAt(index); continue; }
            if (!entry.InScope(scope)) continue;
            handled |= entry.Keys.Remove(args.Key);
            if (entry.Keys.Count == 0) Held.RemoveAt(index);
            entry.Trim();
        }
        if (handled && Eligible(args)) args.Handled = true;
        return args.Handled;
    }
    internal static void CancelHeld(object scope)
    {
        for (var index = Held.Count - 1; index >= 0; index--)
        {
            if (!Held[index].TryGetTarget(out var entry)) { Held.RemoveAt(index); continue; }
            if (!entry.InScope(scope)) continue;
            entry.Keys.Clear(); Held.RemoveAt(index); entry.Trim();
        }
    }
    private sealed class Entry(ITextInputTarget target)
    {
        private readonly WeakReference<ITextInputTarget> _target = new(target);
        internal WeakReference<ITextCompositionKeySession>? Session;
        internal WeakReference<object>? Scope;
        internal bool InScope(object? scope) => Scope is null ? scope is null : Scope.TryGetTarget(out var current) && ReferenceEquals(current, scope);
        internal ITextCompositionKeySession? Owner => Session is not null && Session.TryGetTarget(out var owner) ? owner : null;
        internal readonly HashSet<Key> Keys = new();
        internal int Version;
        internal int OutputDepth;
        internal void Trim()
        {
            if (OutputDepth == 0 && Keys.Count == 0 && Owner is null && _target.TryGetTarget(out var target) &&
                Entries.TryGetValue(target, out var current) && ReferenceEquals(current, this)) Entries.Remove(target);
        }
    }
    private sealed class Lease(Entry entry, int version) : IDisposable
    {
        private Entry? _entry = entry;
        public void Dispose()
        {
            var current = _entry; _entry = null;
            if (current is null || current.Version != version) return;
            current.Session = null; current.Trim();
        }
    }
}
