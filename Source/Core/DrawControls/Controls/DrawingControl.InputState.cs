using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard InputElement state members over Mxui's existing input state (the :pointerover / :focus-within / :disabled
// pseudo-class sources). IsPointerOver and IsKeyboardFocusWithin are read-only bindable properties synchronized where
// the scene updates hover and focus; IsEffectivelyEnabled reads the (overridable) effective input state.
public abstract partial class DrawingControl
{
    private static readonly BindablePropertyKey<DrawingControl, bool> IsPointerOverKey =
        BindableProperty<DrawingControl, bool>.CreateReadOnly(nameof(IsPointerOver), false);
    /// <summary>Read-only: the pointer is over this control (the :pointerover state).</summary>
    public static readonly BindableProperty<DrawingControl, bool> IsPointerOverProperty = IsPointerOverKey.BindableProperty;
    /// <summary>True while the pointer is over this control or one of its descendants.</summary>
    public bool IsPointerOver => GetValue(IsPointerOverProperty);

    private static readonly BindablePropertyKey<DrawingControl, bool> IsKeyboardFocusWithinKey =
        BindableProperty<DrawingControl, bool>.CreateReadOnly(nameof(IsKeyboardFocusWithin), false);
    /// <summary>Read-only: keyboard focus is on this control or a descendant (the :focus-within state).</summary>
    public static readonly BindableProperty<DrawingControl, bool> IsKeyboardFocusWithinProperty = IsKeyboardFocusWithinKey.BindableProperty;
    /// <summary>True while keyboard focus is on this control or one of its descendants.</summary>
    public bool IsKeyboardFocusWithin => GetValue(IsKeyboardFocusWithinProperty);

    /// <summary>
    /// Whether the control is enabled taking ancestors and control state into account (IsEnabled alone is the local
    /// request). Computed from the effective input state; styles observe it as the :disabled pseudo-class.
    /// </summary>
    public bool IsEffectivelyEnabled => IsInputEnabled;

    internal void SyncKeyboardFocusWithin()
    {
        if (!IsDisposed) SetValue(IsKeyboardFocusWithinKey, DrawingFocus.IsFocusWithin(this));
    }
}
