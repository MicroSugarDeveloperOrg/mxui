using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Animated navigation underline; no selection or navigation logic is owned by the skin.</summary>
public sealed class AntDesignMenuSelectionIndicator : DrawingControl, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignMenuSelectionIndicator);
    public static readonly BindableProperty<AntDesignMenuSelectionIndicator, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignMenuSelectionIndicator, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(180), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    public static readonly BindableProperty<AntDesignMenuSelectionIndicator, Orientation> OrientationProperty = BindableProperty<AntDesignMenuSelectionIndicator, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, options: BindablePropertyOptions.AffectsRender);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<AntDesignMenuSelectionIndicator, double> RevealProperty = BindableProperty<AntDesignMenuSelectionIndicator, double>.Create(nameof(Reveal), 0d, options: BindablePropertyOptions.AffectsRender);
    public double Reveal { get => GetValue(RevealProperty); set => SetValue(RevealProperty, value); }
    private DrawingButton? _owner;
    private DrawingValueAnimationHandle? _motion;
    private readonly object _appearance = new();
    private bool _unloaded;
    protected override bool DrawOwnBackground => false;
    public AntDesignMenuSelectionIndicator()
    { SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.MenuIndicatorDuration.Name); IsHitTestVisible = false; Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = !_unloaded && !IsDisposed && VisualRoot is not null ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingButton : null;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; Update(false);
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is nameof(DrawingMenuItem.IsNavigationSelected) or nameof(DrawingMenuItem.HasSelectedDescendant) or nameof(DrawingToggleButton.IsChecked) or nameof(DrawingButton.IsHovered)) Update(true); }
    private void Update(bool animate)
    {
        var from = Reveal; Stop(); var target = _owner is DrawingMenuItem { IsNavigationSelected: true } or DrawingMenuItem { HasSelectedDescendant: true } or DrawingToggleButton { IsChecked: true } || _owner is { IsHovered: true, IsEnabledEffective: true } ? 1d : 0d;
        SetValueFromProvider(RevealProperty, target, BindableValuePriority.ThemeTrigger, _appearance);
        if (!animate || !IsVisible || !IsMotionEnabled || MotionDuration <= TimeSpan.Zero || from == target || VisualRoot is not DrawingScene scene || GetValueSource(RevealProperty) is ValueSource.Local or ValueSource.Binding) return;
        _motion = scene.Animations.StartKeyframes(this, RevealProperty, new DrawingKeyframeTimeline<double>(new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, target) }, MotionDuration, DrawingInterpolators.Double, easing: DrawingEasing.EaseOut));
        _motion.Completed += Completed;
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop() { var motion = _motion; _motion = null; if (motion is not null) { motion.Completed -= Completed; motion.Dispose(); } }
    private void Disconnect() { Stop(); if (_owner is not null) _owner.PropertyChanged -= Changed; _owner = null; ClearValueFromProvider(RevealProperty, _appearance); }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    { base.OnBindablePropertyValueChanged(p, old, value); if ((p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty) && !IsMotionEnabled) Update(false); }
    protected override void OnDraw(IDrawingContext context)
    {
        var reveal = Math.Max(0, Math.Min(1, Reveal));
        var bounds = Orientation == Orientation.Vertical ? new Rect(0, LayoutRect.Height * (1 - reveal) / 2, LayoutRect.Width, LayoutRect.Height * reveal)
            : new Rect(LayoutRect.Width * (1 - reveal) / 2, 0, LayoutRect.Width * reveal, LayoutRect.Height);
        if (reveal > 0 && Background is { } brush) AntDesignBrushPainter.FillRoundedRectangle(context, bounds, new CornerRadius(0), brush);
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
