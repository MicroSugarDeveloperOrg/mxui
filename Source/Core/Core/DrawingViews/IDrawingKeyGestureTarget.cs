using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional logical-tree command shortcut target. The owner controls activation,
/// command eligibility and repeat policy, including for logical-only closed content.
/// Unlike local IInputBindingHost routing, these accelerators are searched within the scene's
/// logical ownership tree; no process-wide registrations are created.</summary>
public interface IDrawingKeyGestureTarget
{
    bool TryHandleKeyGesture(KeyEventArgs args);
}
