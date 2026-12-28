using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Immediate press activation followed by bounded host-frame repeats, without a private timer.</summary>
public class DrawingRepeatButton : DrawingButton, IDrawingRepeatButton
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingRepeatButton);
    public static readonly BindableProperty<DrawingRepeatButton, int> DelayProperty =
        BindableProperty<DrawingRepeatButton, int>.Create(nameof(Delay), 400, validateValue: static (_, v) => v >= 0);
    public static readonly BindableProperty<DrawingRepeatButton, int> IntervalProperty =
        BindableProperty<DrawingRepeatButton, int>.Create(nameof(Interval), 80, validateValue: static (_, v) => v > 0);
    public int Delay { get => GetValue(DelayProperty); set => SetValue(DelayProperty, value); }
    public int Interval { get => GetValue(IntervalProperty); set => SetValue(IntervalProperty, value); }
    private IDrawingFrameClock? _clock; private IDisposable? _repeatFrames;
    private bool _pausingClock;
    private double _remaining; private bool _holding, _keyboard, _repeating; private Key _repeatKey;
    public DrawingRepeatButton()
    {
        PointerPressed += (_, _) => { if (IsPressed && CanActivate) Start(false, ClickMode == ClickMode.Press); };
        PointerReleased += (_, _) => { if (!Interaction.HasPointer) Stop(); };
        PointerCancelled += (_, _) => { if (!Interaction.HasPointer) Stop(); }; LostFocus += (_, _) => Stop();
        PointerMoved += (_, _) => SynchronizePointerClock(); PointerEntered += (_, _) => SynchronizePointerClock(); PointerExited += (_, _) => SynchronizePointerClock();
    }
    // Keyboard repeat follows the button's (replaceable) keyboard activation, whatever its keys are.
    protected override void OnKeyActivationStarted(Key key, bool alreadyActivated) => Start(true, alreadyActivated, key);
    protected override void OnKeyActivationEnded(Key key) { if (_keyboard && key == _repeatKey) Stop(); }
    private void Start(bool keyboard, bool alreadyActivated = false, Key key = Key.None)
    {
        if (_holding || IsDisposed) return;
        _holding = true; _keyboard = keyboard; _repeatKey = key; _remaining = Delay;
        _clock = VisualRoot as IDrawingFrameClock; SubscribeRepeat();
        try { if (_holding && !alreadyActivated) Activate(); } catch { Stop(); throw; }
        if (_holding) InvalidateVisual();
    }
    private void SynchronizePointerClock()
    { if (_holding && !_keyboard) { if (IsPressed) SubscribeRepeat(); else PauseClock(); } }
    private void SubscribeRepeat()
    {
        if (_repeatFrames is not null || _clock is not { } clock) return;
        IDisposable? frames;
        try { frames = clock.SubscribeFrames(this, delta =>
        { AdvanceRepeat(delta); return _holding && (_keyboard || IsPressed); },
            () => { if (!_pausingClock) Stop(); },
            RepeatFrameOptions); }
        catch { Stop(); throw; }
        if (!_holding || !ReferenceEquals(_clock, clock)) { frames?.Dispose(); return; }
        _repeatFrames = frames;
    }
    private void PauseClock()
    {
        var frames = _repeatFrames; _repeatFrames = null;
        _pausingClock = true;
        try { frames?.Dispose(); } finally { _pausingClock = false; }
    }
    private void Activate() { _repeating = true; try { base.OnClick(new ClickEventArgs(isKeyboardOriginated: _keyboard)); } finally { _repeating = false; } }
    public override void OnClick(ClickEventArgs? e = null) { if (!_holding || _repeating) base.OnClick(e); }
    internal void AdvanceRepeat(TimeSpan delta)
    {
        if (!_holding) return;
        if (_clock is not null && !ReferenceEquals(VisualRoot, _clock)) { Stop(); return; }
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node.IsDisposed || !node.IsVisible || !node.IsInputEnabled) { Stop(); return; }
        if (!CanActivate || !CanContinueRepeat) { Stop(); return; }
        _remaining -= Math.Max(0, delta.TotalMilliseconds);
        if (_remaining > 0) return;
        // One activation per frame, never a catch-up storm after a blocked UI thread.
        _remaining = Interval;
        if (IsPressed || _keyboard) { try { Activate(); } catch { Stop(); throw; } }
    }
    private void Stop() { _holding = false; _clock = null; PauseClock(); Interaction.Cancel(); }
    protected virtual DrawingFrameOptions RepeatFrameOptions => DrawingFrameOptions.CancelOnFocusLost | DrawingFrameOptions.CancelWhenHidden;
    protected virtual bool CanContinueRepeat => true;
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { Stop(); base.OnVisualRootChanged(e); }
    protected override void OnEffectiveInputStateChanged() { if (!CanActivate) Stop(); base.OnEffectiveInputStateChanged(); }
    protected override void OnTemplateRemoving(DrawingTemplateAppliedEventArgs e) { Stop(); base.OnTemplateRemoving(e); }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
