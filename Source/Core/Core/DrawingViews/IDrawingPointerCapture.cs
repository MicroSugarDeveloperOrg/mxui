namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional per-pointer capture coordination. Native capture remains host-owned.</summary>
public interface IDrawingPointerCapture
{
    /// <summary>Transfer an existing capture from the expected leaf to a usable visual ancestor
    /// in this root. Never creates a capture or steals another pointer's capture. No cancellation
    /// is raised: callers must coordinate their own interaction state before transferring.</summary>
    bool TryTransferPointerCapture(int pointerId, IDrawingElement expected, IDrawingElement target);
}
