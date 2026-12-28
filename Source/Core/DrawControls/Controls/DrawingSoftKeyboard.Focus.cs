using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingSoftKeyboard
{
    public static readonly BindableProperty<DrawingSoftKeyboard, bool> AutoHideOnFocusLostProperty =
        BindableProperty<DrawingSoftKeyboard, bool>.Create(nameof(AutoHideOnFocusLost), true,
            propertyChanged: static (owner, _, _) => owner.RefreshFocusLoss());

    /// <summary>Close after editing focus leaves this input area. Moving between
    /// editors or operating the keyboard itself keeps it open.</summary>
    public bool AutoHideOnFocusLost
    { get => GetValue(AutoHideOnFocusLostProperty); set => SetValue(AutoHideOnFocusLostProperty, value); }

    private bool _hadEditableFocus;
    private IDisposable? _focusLossFrame;

    private bool HasInputScope => _scene is null || _scene.AllowsSoftKeyboardInput(this) ||
        IsAutomaticKeyboard && _scene.AllowsSoftKeyboardInput(_scene.FocusedElement);

    internal static bool IsEditableTarget(ITextInputTarget? target) => target is not null &&
        target is not IDrawingElement { IsDisposed: true } and not IDrawingElement { IsInputEnabled: false } and
        not IDrawingElement { IsVisible: false } and not MxObject { IsDisposed: true } and
        not DrawingTextBox { IsReadOnly: true } and not ITextBox { IsReadOnly: true };

    internal bool CanServeAutomaticTarget(ITextInputTarget target) => !IsDisposed && IsInputEnabled &&
        IsPresentationLoaded && !IsPresentationSuspended && HasOpenPopupAncestry(this) && HasInputScope &&
        (Target is null || ReferenceEquals(Target, target)) && IsEditableTarget(target) &&
        (_scene?.AllowsSoftKeyboardInput(target as IDrawingElement) != false);

    private ITextInputTarget? FocusedInputTarget()
    {
        if (_scene is { IsFocused: true, FocusedElement: { } focused })
        {
            if (focused is ITextInputTarget editor) return editor;
            if (!DrawingInputOwnership.IsWithin(focused, this)) return null;
        }
        // A keyboard surface deliberately retains the native editor's input
        // ownership while a non-focusable key is pressed.
        return _nativeFocus is { IsNativeScope: true } native ? native.Target : null;
    }

    private void KeyboardOpenChanged()
    {
        CancelFocusLoss(); _hadEditableFocus = false;
        if (IsOpen) RefreshFocusLoss();
    }
    private void FocusTargetChanged() { CheckTarget(); RefreshFocusLoss(); }
    private void InputFocusChanged(object? sender, EventArgs args) => FocusTargetChanged();

    private void CancelFocusLoss()
    { var frame = _focusLossFrame; _focusLossFrame = null; frame?.Dispose(); }

    private void RefreshFocusLoss(bool settled = false)
    {
        if (IsDisposed || !IsOpen || !IsPresentationLoaded || IsPresentationSuspended || !HasOpenPopupAncestry(this))
        { CancelFocusLoss(); return; }
        var target = FocusedInputTarget();
        if (IsEditableTarget(target))
        { if (CanServeAutomaticTarget(target!)) _hadEditableFocus = true; CancelFocusLoss(); return; }
        if (!AutoHideOnFocusLost || !_hadEditableFocus || !HasInputScope)
        { CancelFocusLoss(); return; }
        if (_scene?.FocusedElement is { } focused && DrawingInputOwnership.IsWithin(focused, this))
        { CancelFocusLoss(); return; }
        // A popup may initially focus its close button before the application
        // focuses an editor. Native LostFocus/GotFocus can also arrive separately.
        // Settle all focus exits once at the next ordinary frame, not mid-handoff.
        if (settled)
        { CancelFocusLoss(); IsOpen = false; return; }
        if (_focusLossFrame is null && _scene is { } scene)
            _focusLossFrame = scene.SubscribeFrames(this, _ =>
            { _focusLossFrame = null; RefreshFocusLoss(settled: true); return false; });
    }

    private void HideForWindowDeactivation()
    {
        CancelFocusLoss();
        if (AutoHideOnFocusLost && _hadEditableFocus && IsOpen && IsPresentationLoaded && HasInputScope)
            IsOpen = false;
    }
}
