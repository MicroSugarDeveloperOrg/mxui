using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional, owner-managed input session. No native view or scene implementation dependency.</summary>
public interface IDrawingInputSessionSource
{
    /// <summary>A stable session for this owner. The owner cancels it when its root, template or lifetime ends.</summary>
    IDrawingInputSession InputSession { get; }
}

public interface IDrawingInputSession
{
    /// <summary>Scene-level activation shortcut. Use a function key or Ctrl/Cmd/Alt gesture;
    /// ordinary typing remains reserved for focused content.</summary>
    KeyGesture ActivationGesture { get; }
    /// <summary>Before logical focus enters a descendant, while the previous focus is still available.
    /// May run repeatedly. Visual, logical and template ancestry are considered by the host.</summary>
    void EnterFocus(IDrawingElement target);
    /// <summary>Handle the matching activation shortcut, including repeat policy. Return true to consume.</summary>
    bool TryActivate(KeyEventArgs args);
    /// <summary>End transient interaction without restoring focus. Must be repeatable;
    /// the host also requests cancellation on focus loss, unload and renderer detach.</summary>
    void Cancel();
}

