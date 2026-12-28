using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>
/// Tracks the standard <c>:pressed</c> state for a control that is not a button: primary-button or touch/pen press
/// inside the control (excluding sources the owner rejects, such as its popup), cleared on release, cancel, unload or
/// when input becomes disabled. The owner yields "pressed" from <see cref="IsPressed"/>.
/// </summary>
internal sealed class DrawingPressTracker : IDisposable
{
    private readonly DrawingControl _owner;
    private readonly IDisposable _press, _release, _cancel;
    public bool IsPressed { get; private set; }

    public DrawingPressTracker(DrawingControl owner, Func<IDrawingElement?, bool>? excludeSource = null)
    {
        _owner = owner;
        _press = DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerPressed, (_, args) =>
        {
            var pointer = args.Pointer;
            if (owner.IsInputEnabled && excludeSource?.Invoke(args.OriginalSource as IDrawingElement) != true &&
                (pointer.Button == MouseButton.Left || pointer.Device != PointerDeviceType.Mouse && pointer.Button == MouseButton.None))
                Set(true);
        }, handledEventsToo: true);
        _release = DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerReleased, (_, args) => { if (args.Pointer.IsPrimaryPress) Set(false); }, handledEventsToo: true);
        _cancel = DrawingTree.AddHandler(owner, DrawingInputRoutedEvents.PointerCancelled, (_, _) => Set(false), handledEventsToo: true);
        owner.Unloaded += OwnerUnloaded;
    }

    private void OwnerUnloaded(object? sender, EventArgs e) => Set(false);

    /// <summary>Call from the owner's effective-input-state change; a disabled control is never pressed.</summary>
    public void InputStateChanged() { if (!_owner.IsInputEnabled) Set(false); }

    private void Set(bool pressed)
    {
        if (IsPressed == pressed || pressed && _owner.IsDisposed) return;
        IsPressed = pressed;
        if (!_owner.IsDisposed) _owner.InvalidateVisual();
    }

    public void Dispose()
    {
        IsPressed = false;
        _press.Dispose(); _release.Dispose(); _cancel.Dispose();
        _owner.Unloaded -= OwnerUnloaded;
    }
}
