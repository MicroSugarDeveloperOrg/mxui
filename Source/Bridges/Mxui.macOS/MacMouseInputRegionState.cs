namespace MicroSugar.Mxui.macOS;

/// <summary>Mouse-only compatibility policy. Only an observed native down for
/// this window owns a button; polling and foreign drag motion cannot adopt it.
/// Geometry replacement does not reset ownership. No device/atomic guarantee.</summary>
internal sealed class MacMouseInputRegionState
{
    private ulong _ownedButtons;
    private long _monitorEpoch;
    internal bool HasOwnedButtons => _ownedButtons != 0;
    internal long BeginMonitoring() => ++_monitorEpoch;
    internal bool IsCurrentMonitor(long epoch) => _monitorEpoch == epoch;
    internal void EndMonitoring() { _monitorEpoch++; Cancel(); }
    internal static ulong ButtonMask(int button) => button is >= 0 and < 64 ? 1UL << button : 0;
    internal void Down(int button, bool targetsThisWindow)
    {
        var mask = ButtonMask(button);
        _ownedButtons &= ~mask;
        if (targetsThisWindow) _ownedButtons |= mask;
    }
    internal void Up(int button) => _ownedButtons &= ~ButtonMask(button);
    internal void Reconcile(ulong pressedButtons) => _ownedButtons &= pressedButtons;
    internal bool Accepts(ulong pressedButtons, bool geometryAccepts)
    {
        Reconcile(pressedButtons);
        return HasOwnedButtons || pressedButtons == 0 && geometryAccepts;
    }
    internal void Cancel() => _ownedButtons = 0;
}
