using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.Platform;

// Shared by the HWND and XAML adapters. A contact ends before its callback:
// capture-loss notifications and reentrant unmounts must not release it twice.
internal sealed class WindowsPointerContacts
{
    private readonly record struct Contact(PointerEventArgs Press, double? X, double? Y);
    private readonly Dictionary<int, Contact> _active = new();
    internal int Count => _active.Count;
    internal bool TryGet(int id, out PointerEventArgs press)
    {
        var found = _active.TryGetValue(id, out var contact); press = contact.Press!; return found;
    }
    internal bool Deliver(PointerEventArgs args, Action<PointerEventArgs> report)
    {
        var id = args.PointerId ?? 0;
        switch (args.Phase)
        {
            case PointerPhase.Pressed:
                if (_active.ContainsKey(id)) return false;
                _active.Add(id, new(args, args.X, args.Y));
                break;
            case PointerPhase.Moved:
                if (_active.TryGetValue(id, out var press))
                {
                    // Retain the pressed button for a native UP with no buttons held.
                    _active[id] = press with { X = args.X, Y = args.Y };
                }
                else if (args.Device == PointerDeviceType.Touch) return false;
                break;
            case PointerPhase.Released:
                if (!_active.Remove(id)) return false;
                break;
        }
        try { report(args); }
        catch { Cancel(id, report); throw; }
        return true;
    }
    internal void Cancel(int? id, Action<PointerEventArgs> report)
    {
        if (id is int pointer)
        {
            if (_active.Remove(pointer, out var press)) report(Cancellation(press));
            return;
        }
        if (_active.Count == 0) return;
        var contacts = _active.Values.ToArray();
        _active.Clear();
        Exception? failure = null;
        foreach (var press in contacts)
            try { report(Cancellation(press)); } catch (Exception error) { failure ??= error; }
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
    private static PointerEventArgs Cancellation(Contact contact) => new(PointerPhase.Cancelled, contact.Press.Device)
    { PointerId = contact.Press.PointerId, X = contact.X, Y = contact.Y, Modifiers = contact.Press.Modifiers };
}
