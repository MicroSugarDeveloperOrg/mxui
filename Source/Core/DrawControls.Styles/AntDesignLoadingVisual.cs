using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned motion lease. Static loading remains visible when motion is disabled.</summary>
public abstract class AntDesignLoadingVisual : DrawingControl, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignLoadingVisual, bool> IsActiveProperty = BindableProperty<AntDesignLoadingVisual, bool>.Create(nameof(IsActive), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private bool _unloaded;
    public bool IsAnimating => _frames is not null;
    public double Phase { get; private set; }
    protected virtual double Period => 1.6;
    protected virtual bool CanAnimate => true;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override bool DrawOwnBackground => false;
    protected AntDesignLoadingVisual()
    {
        Loaded += (_, _) => { _unloaded = false; SynchronizeMotion(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); SynchronizeMotion(); }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); SynchronizeMotion(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsActiveProperty || property == IsVisibleProperty || property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) SynchronizeMotion();
    }
    protected void SynchronizeMotion()
    {
        var visible = true;
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (!node.IsVisible || node.IsDisposed) { visible = false; break; }
        var clock = !_unloaded && visible && IsActive && IsMotionEnabled && CanAnimate && LayoutRect.Width > 0 && LayoutRect.Height > 0 ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is not null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) _clock = null;
    }
    private bool Advance(TimeSpan delta)
    {
        SynchronizeMotion(); if (_frames is null) return false;
        Phase = (Phase + Math.Max(0, delta.TotalSeconds) % Period / Period) % 1; InvalidateVisual(); return true;
    }
    private void Stop()
    {
        var frames = _frames; var changed = frames is not null || Phase != 0;
        _frames = null; _clock = null; Phase = 0; frames?.Dispose();
        if (changed && !IsDisposed) InvalidateVisual();
    }
    protected override void OnDraw(IDrawingContext context) { base.OnDraw(context); SynchronizeMotion(); }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
