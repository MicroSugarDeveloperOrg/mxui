namespace MicroSugar.Mxui.WinUI.Rendering;

internal enum WinUISurfaceFocusLocation { Unknown, None, Surface, Outside }
internal enum WinUISurfaceFocusDecision { Keep, Defer, VerifyLoss }

// Pair the actual native events instead of interpreting a later GetFocusedElement
// snapshot as the destination of an earlier, asynchronously delivered LostFocus.
internal sealed class WinUISurfaceFocusState
{
    private int _revision;
    private System.Guid? _loss;
    private System.Guid? _move;
    internal void Changing(System.Guid correlation) { _move = correlation; Reset(); }
    // Window/island activation can report Guid.Empty without a preceding GettingFocus.
    internal bool IsCurrent(System.Guid correlation)
        => correlation == System.Guid.Empty || _move is null || _move == correlation;
    internal int Lost(System.Guid correlation)
    { if (!IsCurrent(correlation)) return -1; _loss = correlation; return ++_revision; }
    internal bool IsPending(int ticket) => _loss is not null && ticket == _revision;
    internal WinUISurfaceFocusDecision Got(System.Guid correlation, bool inside)
    {
        if (!IsCurrent(correlation)) return WinUISurfaceFocusDecision.Defer;
        if (inside) { Reset(); return WinUISurfaceFocusDecision.Keep; }
        if (_loss == correlation) { Reset(); return WinUISurfaceFocusDecision.VerifyLoss; }
        return WinUISurfaceFocusDecision.Keep;
    }
    internal void Reset() { _loss = null; _revision++; }
}

// A surface and its IME proxy are one logical focus scope. In particular, clearing
// the caret during editor -> button navigation must not remove that scope's focus.
internal static class WinUISurfaceFocusPolicy
{
    internal static WinUISurfaceFocusDecision Evaluate(WinUISurfaceFocusLocation location,
        bool nativeFocused, bool transferPending, bool settled)
    {
        if (location == WinUISurfaceFocusLocation.Outside) return WinUISurfaceFocusDecision.VerifyLoss;
        // Routed loss can still expose the old focused element. Check after the native
        // event batch even when that element currently belongs to this surface.
        if (!settled && (transferPending || nativeFocused || location != WinUISurfaceFocusLocation.Unknown))
            return WinUISurfaceFocusDecision.Defer;
        if (location == WinUISurfaceFocusLocation.Surface || nativeFocused) return WinUISurfaceFocusDecision.Keep;
        return WinUISurfaceFocusDecision.VerifyLoss;
    }
}
