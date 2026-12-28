using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned exit/reopen animation; never changes the alert's business close state.</summary>
public sealed class AntDesignAlertBorder : DrawingBorder, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignAlertBorder, bool> IsClosedProperty = BindableProperty<AntDesignAlertBorder, bool>.Create(nameof(IsClosed), false,
        propertyChanged: static (owner, _, _) => owner.Synchronize());
    public bool IsClosed { get => GetValue(IsClosedProperty); set => SetValue(IsClosedProperty, value); }
    public bool IsAnimating => _frames is not null;
    public double VisibleProgress => _progress;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    private IDisposable? _frames;
    private double _progress = 1, _from = 1, _target = 1, _elapsed, _naturalHeight;
    private bool _initialized, _unloaded;
    private readonly object _opacity = new();
    private readonly object _visibility = new();
    private DrawingAlert? _owner;
    private double _publishedProgress = double.NaN;
    public AntDesignAlertBorder()
    {
        Loaded += (_, _) => { _unloaded = false; Synchronize(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs args)
    { base.OnVisualRootChanged(args); Stop(); _initialized = false; Synchronize(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs args)
    { base.OnTemplatedParentChanged(args); Synchronize(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? old, object? value)
    {
        base.OnBindablePropertyValueChanged(property, old, value);
        if (property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty || property == IsVisibleProperty) Synchronize();
    }
    private void Synchronize()
    {
        var owner = TemplatedParent as DrawingAlert;
        if (!ReferenceEquals(owner, _owner)) { ClearVisibility(); _owner = owner; }
        if (!IsClosed) ClearVisibility();
        var target = IsClosed ? 0d : 1d;
        if (!_initialized) { _initialized = true; _progress = _target = target; }
        if (target != _target) { _from = _progress; _target = target; _elapsed = 0; }
        if (!IsMotionEnabled || _unloaded || IsDisposed || !IsVisible || VisualRoot is not IDrawingFrameClock clock)
        { Stop(); _progress = _target; Publish(); return; }
        if (_progress == _target) { Stop(); Publish(); return; }
        if (_frames is null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
    }
    private bool Advance(TimeSpan delta)
    {
        if (!IsMotionEnabled || _unloaded || IsDisposed || !IsVisible) { _progress = _target; Publish(); Stop(); return false; }
        _elapsed += Math.Max(0, delta.TotalSeconds); var t = Math.Min(1, _elapsed / .2);
        _progress = t == 1 ? _target : _from + (_target - _from) * (1 - Math.Pow(1 - t, 3));
        Publish(); if (_progress != _target) return true; Stop(); return false;
    }
    private void Publish()
    {
        if (IsDisposed) return;
        var changed = _publishedProgress != _progress; _publishedProgress = _progress;
        if (_progress == 1) ClearValueFromProvider(OpacityProperty, _opacity);
        else SetValueFromProvider(OpacityProperty, _progress, BindableValuePriority.Animation, _opacity);
        if (_progress == 0 && _owner is { IsDisposed: false }) _owner.SetValueFromProvider(IsVisibleProperty, false, BindableValuePriority.StyleTrigger, _visibility);
        else ClearVisibility();
        if (changed) { InvalidateMeasure(); InvalidateVisual(); }
    }
    protected override Size MeasureOverride(Size constraint)
    { Synchronize(); var size = base.MeasureOverride(constraint); _naturalHeight = size.Height; return new Size(size.Width, size.Height * _progress); }
    protected override void ArrangeOverride(Size size) => base.ArrangeOverride(new Size(size.Width, Math.Max(size.Height, _naturalHeight)));
    private void Stop() { var frames = _frames; _frames = null; frames?.Dispose(); }
    private void ClearVisibility() { if (_owner is { IsDisposed: false }) _owner.ClearValueFromProvider(IsVisibleProperty, _visibility); }
    protected override void OnReleaseDrawingResources() { Stop(); _progress = _target; Publish(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); ClearVisibility(); _owner = null; base.OnDispose(); }
}
