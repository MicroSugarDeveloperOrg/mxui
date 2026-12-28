using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingScene : IDrawingPointerCapture
{
    private bool _enteringInputSession, _dispatchingInputSessions, _cancellingInputSessions;
    private long _focusRequestVersion;
    public bool TryTransferPointerCapture(int pointerId, IDrawingElement expected, IDrawingElement target)
    {
        if (expected is null) throw new ArgumentNullException(nameof(expected));
        if (target is null) throw new ArgumentNullException(nameof(target));
        if (!_captures.TryGetValue(pointerId, out var capture) || capture.Releasing || !ReferenceEquals(capture.Target, expected) ||
            !CanUsePointerTarget(expected) || !CanUsePointerTarget(target) || !Usable(expected) || !Usable(target)) return false;
        for (var node = expected; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, target))
            {
                if (!ReferenceEquals(expected, target) && !ConfirmCaptureChange(expected, pointerId, target)) return false;
                if (!_captures.TryGetValue(pointerId, out var current) || !ReferenceEquals(current, capture) ||
                    !ReferenceEquals(current.Target, expected) || !CanUsePointerTarget(target)) return false;
                current.Target = target;
                if (!ReferenceEquals(expected, target))
                {
                    try { RaiseCaptureLost(expected, pointerId); }
                    finally { if (current.IsMouse) RefreshMouseHover(pointerId, null); }
                }
                return true;
            }
        return false;
    }

    private void EnterInputSession(IDrawingElement target)
    {
        if (_enteringInputSession || _cancellingInputSessions) return;
        // Popup visuals can be mounted separately from their logical owner. Search ancestry,
        // not a whole-tree control catalogue; nearest owner wins, with visual ancestry first.
        var pending = new Queue<IDrawingElement>();
        var seen = new HashSet<IDrawingElement>(DrawingElementIdentityComparer.Instance);
        pending.Enqueue(target);
        while (pending.Count > 0 && seen.Count < 16384)
        {
            var node = pending.Dequeue();
            if (!seen.Add(node) || node.IsDisposed) continue;
            if (node is IDrawingInputSessionSource source && Usable(node))
            {
                _enteringInputSession = true;
                try { source.InputSession.EnterFocus(target); }
                finally { _enteringInputSession = false; }
                return;
            }
            if (node.VisualParent is { } visual) pending.Enqueue(visual);
            if (node.LogicalParent is { } logical) pending.Enqueue(logical);
            if (node.TemplatedParent is { } template) pending.Enqueue(template);
        }
    }

    private bool HandleInputSessionKey(KeyEventArgs args)
    {
        if (_dispatchingInputSessions || _cancellingInputSessions || !IsCommandGesture(args)) return false;
        _dispatchingInputSessions = true;
        try
        {
            foreach (var owner in Elements(this).Where(element => element is IDrawingInputSessionSource).ToArray())
            {
                if (IsDisposed) return false;
                if (!Usable(owner)) continue; // Earlier callbacks may have removed a later owner.
                var session = ((IDrawingInputSessionSource)owner).InputSession;
                if (session.ActivationGesture.Matches(args) && Usable(owner) && session.TryActivate(args)) return true;
                if (args.Handled) return true;
            }
            return false;
        }
        finally { _dispatchingInputSessions = false; }
    }

    private void CancelInputSessions()
    {
        if (_cancellingInputSessions) return;
        _cancellingInputSessions = true;
        var cleanup = new DrawingNotificationBatch();
        try
        {
            foreach (var owner in Elements(this).Where(element => element is IDrawingInputSessionSource).ToArray())
                cleanup.Run(() => { if (!owner.IsDisposed && InputOwnerAttached(owner))
                    ((IDrawingInputSessionSource)owner).InputSession.Cancel(); });
        }
        finally { _cancellingInputSessions = false; }
        cleanup.ThrowIfAny();
    }

    private bool InputOwnerAttached(IDrawingElement owner)
    {
        for (var node = owner; node is not null; node = node.VisualParent)
            if (ReferenceEquals(node, this)) return true;
        return false;
    }

    private static bool IsCommandGesture(KeyEventArgs args) =>
        (args.Modifiers & (ModifierKeys.Ctrl | ModifierKeys.Cmd | ModifierKeys.Alt)) != 0 ||
        args.Key >= Key.F1 && args.Key <= Key.F24;
}
