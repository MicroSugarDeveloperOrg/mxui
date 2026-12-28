using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Optional overlay motion owned entirely by the theme's generated visual.</summary>
public sealed class AntDesignOverlayBorder : DrawingBorder
{
    static AntDesignOverlayBorder() => ClipToBoundsProperty.OverrideMetadata<AntDesignOverlayBorder, bool>(false);
    public static readonly BindableProperty<AntDesignOverlayBorder, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignOverlayBorder, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public static readonly BindableProperty<AntDesignOverlayBorder, TimeSpan> DrawerDurationProperty = BindableProperty<AntDesignOverlayBorder, TimeSpan>.Create(nameof(DrawerDuration), TimeSpan.FromMilliseconds(300), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    public TimeSpan DrawerDuration { get => GetValue(DrawerDurationProperty); set => SetValue(DrawerDurationProperty, value); }
    public static readonly BindableProperty<AntDesignOverlayBorder, bool> ShadowEnabledProperty =
        BindableProperty<AntDesignOverlayBorder, bool>.Create(nameof(ShadowEnabled), true, options: BindablePropertyOptions.AffectsRender);
    public bool ShadowEnabled { get => GetValue(ShadowEnabledProperty); set => SetValue(ShadowEnabledProperty, value); }
    protected override bool DrawOwnBackground => false;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignOverlayBorder);
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        var bounds = new Rect(0, 0, size.Width, size.Height);
        LocalInkBounds = GetValueSource(BoxShadowProperty) != ValueSource.Default
            ? DrawingBoxShadowRasterCache.GetInkBounds(bounds, BoxShadow, Math.Max((VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleX ?? 1, (VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleY ?? 1))
            : ShadowEnabled ? new Rect(-16, -12, size.Width + 32, size.Height + 32) : bounds;
    }
    protected override void OnDraw(IDrawingContext context)
    {
        if (ShadowEnabled && AntDesignShadowAssist.GetOverride(this) is null && GetValueSource(BoxShadowProperty) == ValueSource.Default && _owner is not null && LayoutRect.Width > 0 && LayoutRect.Height > 0)
            for (var i = 6; i >= 1; i--)
            {
                var spread = i * 2d; var corner = CornerRadius;
                var bounds = new Rect(-spread, 4 - spread, LayoutRect.Width + spread * 2, LayoutRect.Height + spread * 2);
                var radii = corner.Deflate(-spread);
                context.FillPath(DrawingRoundedRectangle.GetPath(bounds, radii), Color.FromArgb((byte)(i == 1 ? 14 : 4), 0, 0, 0));
            }
        DrawBackground(context);
    }
    public static readonly BindableProperty<AntDesignOverlayBorder, bool> MotionEnabledProperty =
        BindableProperty<AntDesignOverlayBorder, bool>.Create(nameof(MotionEnabled), true,
            propertyChanged: static (part, _, enabled) => { if (!enabled) part.Stop(); });
    public bool MotionEnabled { get => GetValue(MotionEnabledProperty); set => SetValue(MotionEnabledProperty, value); }
    public AntDesignOverlayBorder()
    {
        SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.OverlayMotionDuration.Name);
        SetDynamicResource(DrawerDurationProperty, AntDesignComponentTokens.DrawerMotionDuration.Name);
        SetDynamicResource(AntDesignShadowAssist.OverrideProperty, AntDesignComponentTokens.OverlayShadow.Name);
        Unloaded += (_, _) => Stop();
    }
    private DrawingPopup? _owner;
    private DrawingValueAnimationHandle? _motion;
    private DrawingValueAnimationHandle? _maskFade;
    private DrawingAnimationHandle? _fade;
    private IDisposable? _closingDeferral, _closingFrames;
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        DrawingPopup? owner = null;
        if (VisualRoot is not null)
            for (var node = TemplatedParent ?? VisualParent; node is not null; node = node.TemplatedParent ?? node.VisualParent)
                if (node is DrawingPopup popup && (popup is DrawingOverlayPopup or DrawingContextMenu || popup.PlacementTarget is DrawingMenuItem or DrawingPickerBase)) { owner = popup; break; }
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is not null) { owner.Opened += Opened; owner.Closed += Closed; owner.Closing += Closing; }
    }
    private DrawingTransform Offset()
    {
        return _owner switch
        {
            DrawingDrawer drawer => drawer.Edge switch
            {
                DrawerEdge.Left => DrawingTransform.Translation(-drawer.LayoutRect.Width, 0),
                DrawerEdge.Right => DrawingTransform.Translation(drawer.LayoutRect.Width, 0),
                DrawerEdge.Top => DrawingTransform.Translation(0, -drawer.LayoutRect.Height),
                _ => DrawingTransform.Translation(0, drawer.LayoutRect.Height)
            },
            DrawingNotification notice => notice.Position switch
            {
                NotificationPlacement.TopCenter => DrawingTransform.Translation(0, -24), NotificationPlacement.BottomCenter => DrawingTransform.Translation(0, 24),
                NotificationPlacement.TopLeft or NotificationPlacement.BottomLeft => DrawingTransform.Translation(-24, 0), _ => DrawingTransform.Translation(24, 0)
            },
            DrawingOverlayMessageBox => new DrawingTransform(.8, 0, 0, .8, LayoutRect.Width * .1, LayoutRect.Height * .1),
            { Placement: PopupPlacement.Left } => DrawingTransform.Translation(8, 0),
            { Placement: PopupPlacement.Right } => DrawingTransform.Translation(-8, 0),
            { Placement: PopupPlacement.Top } => DrawingTransform.Translation(0, 8),
            _ => DrawingTransform.Translation(0, -8)
        };
    }
    private void Opened(object? sender, EventArgs args) => Animate(false, null);
    private void Closing(object? sender, DrawingPopupClosingEventArgs args) => Animate(true, args);
    private void Animate(bool closing, DrawingPopupClosingEventArgs? args)
    {
        var drawer = _owner as DrawingDrawer;
        var backdrop = drawer is not null && VisualRoot is DrawingScene root ? root.FindPopupBackdrop(drawer) : null;
        var maskOpacity = backdrop?.MaskOpacity ?? 1;
        var current = RenderTransform; var opacity = Opacity; var interrupted = _motion is not null; Stop();
        var duration = drawer is not null ? DrawerDuration : MotionDuration;
        if (!MotionEnabled || !IsMotionEnabled || duration <= TimeSpan.Zero || VisualRoot is not DrawingScene scene || _owner is null ||
            GetValueSource(RenderTransformProperty) is ValueSource.Local or ValueSource.Binding) return;
        var baseline = RenderTransform; var offset = Offset().Concat(baseline);
        if (closing) _closingDeferral = args?.GetDeferral();
        try
        {
            _motion = scene.Animations.StartTransform(this, RenderTransformProperty,
                new DrawingTransformTimeline(closing || interrupted ? current : offset, closing ? offset : baseline, duration, easing: DrawingEasing.EaseOut));
            _motion.Completed += Completed;
            if (drawer is not null)
            {
                // The controller frame may include time spent before the drawer was opened.
                _motion.SynchronizeFirstAdvance(static () => TimeSpan.Zero);
                if (backdrop is not null)
                {
                    var from = closing || interrupted ? maskOpacity : 0;
                    var to = closing ? 0d : 1d;
                    _maskFade = scene.Animations.StartKeyframes(backdrop, DrawingPopupHost.ViewportBackdrop.MaskOpacityProperty,
                        new DrawingKeyframeTimeline<double>(
                            new[] { new DrawingKeyframe<double>(0, from), new DrawingKeyframe<double>(1, to) },
                            duration, DrawingInterpolators.Double, easing: DrawingEasing.EaseOut));
                    _maskFade.SynchronizeFirstAdvance(static () => TimeSpan.Zero);
                }
            }
            else if (GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding))
                _fade = scene.Animations.Start(this, OpacityProperty,
                    new DrawingDoubleTimeline(closing || interrupted ? opacity : 0, closing ? 0 : Opacity, duration, easing: DrawingEasing.EaseOut));
            _closingFrames = scene.SubscribeFrames(this, _ =>
            {
                if (_motion is { IsDisposed: false, IsCompleted: false } && _fade?.IsDisposed != true) return true;
                Stop(); return false;
            }, Stop, DrawingFrameOptions.CancelWhenHidden);
            if (_closingFrames is null) Stop();
        }
        catch { Stop(); throw; }
    }
    private void Completed(object? sender, EventArgs args) => Stop();
    private void Closed(object? sender, EventArgs args) => Stop();
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == ShadowEnabledProperty) AntDesignShadowAssist.Apply(this, AntDesignShadowAssist.GetOverride(this));
        if (property == BoxShadowProperty) InvalidateArrange();
        if ((property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) && !IsMotionEnabled) Stop();
    }
    private void Stop()
    {
        var motion = _motion; _motion = null;
        var maskFade = _maskFade; _maskFade = null;
        var fade = _fade; _fade = null;
        var frames = _closingFrames; _closingFrames = null;
        var deferral = _closingDeferral; _closingDeferral = null;
        try { if (motion is not null) { motion.Completed -= Completed; motion.Dispose(); } }
        finally
        {
            try { maskFade?.Dispose(); }
            finally
            {
                try { fade?.Dispose(); }
                finally { try { frames?.Dispose(); } finally { deferral?.Dispose(); } }
            }
        }
    }
    private void Disconnect()
    {
        Stop();
        if (_owner is { } owner) { owner.Opened -= Opened; owner.Closed -= Closed; owner.Closing -= Closing; }
        _owner = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
