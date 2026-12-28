using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>
/// HarmonyOS global pointer monitor. Mobile/sandboxed windows only receive pointer
/// events targeting the app itself; global cross-app polling is unsupported and
/// reported honestly as PointerMonitorMode.None (matching Android/iOS).
/// </summary>
public sealed class PointerMonitorProvider : IPointerMonitorProvider
{
    public bool IsSupported => true;
    public PointerMonitorMode Mode => PointerMonitorMode.None;
    public PointerState? Poll() => null;
    public bool IsPointerDown(MouseButton button) => false;
    public void StartWatching() { }
    public void StopWatching() { }

    public event EventHandler<PointerStateChangedEventArgs>? Changed
    {
        add { }
        remove { }
    }
}
