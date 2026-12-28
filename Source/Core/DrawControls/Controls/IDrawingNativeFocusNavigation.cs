using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional focus boundary for a factory-created platform view. Implementations own native
/// descendant traversal; they never synthesize a Mxui View or steal editor/IME keys.</summary>
public interface IDrawingNativeFocusNavigation
{
    /// <summary>Whether the mounted object or one of its native descendants actually holds focus.</summary>
    bool IsFocusWithin { get; }

    /// <summary>Attempts to focus the first/last native stop. False means no eligible native stop.</summary>
    bool TryFocus(bool reverse);

    /// <summary>Subscribes on the UI thread for this mount only. Notify focus changes after updating
    /// IsFocusWithin. Invoke leave for a native-unhandled Tab at the corresponding subtree edge,
    /// or Escape left unhandled by the native editor/IME to cancel an owned popup. Carry the original
    /// composing/reserved/repeat/modifier flags. True consumes the original key;
    /// false leaves it to the native owner. Do not forward internal Tab steps or replay keys.
    /// Disposing the lease must unsubscribe, without destroying the platform view.</summary>
    IDisposable Bind(Action focusChanged, Func<KeyEventArgs, bool> leave);
}

/// <summary>Optional exact return target for a factory's temporary popup handoff.
/// Capture only the currently focused native descendant. The returned callback must
/// reject disposed, detached, hidden or disabled targets and must not replay input.
/// It is retained only by the popup session; the framework validates the host mount
/// and modal ownership before invoking it. Without this capability, return enters
/// the factory's first eligible stop through IDrawingNativeFocusNavigation.</summary>
public interface IDrawingNativeFocusRestoration
{
    Func<bool>? CaptureFocusRestore();
}
