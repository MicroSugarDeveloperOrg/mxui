namespace MicroSugar.Mxui.Input;

/// <summary>A surface containing platform objects without Core View identities. Report actual native
/// focus only. While true, the window leaves ordinary Tab keys to that native subtree; this does not
/// manufacture a FocusedView or synthesize editor/IME events.</summary>
public interface INativeFocusScope
{
    bool HasNativeFocus { get; }
    /// <summary>Enters the first/last eligible stop when the window traverses into this surface.
    /// False falls back to the surface's ordinary Focus request. Activation restoration is unchanged.</summary>
    bool TryEnterFocus(bool reverse);
}

/// <summary>Optional window-level sequential navigation for a native subtree's unhandled boundary.
/// UI thread only. The source must belong to this window. False leaves the original key native.</summary>
public interface IWindowFocusNavigation
{
    bool TryMoveFocusFrom(IView source, bool reverse);
}
