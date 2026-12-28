using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned dropdown shadow and slide/fade; Core supplies content, placement and close deferrals.</summary>
public sealed class AntDesignSelectPopupPresenter : DrawingContentPresenter
{
    public static readonly BindableProperty<AntDesignSelectPopupPresenter, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignSelectPopupPresenter, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    protected override bool DrawOwnBackground => false;
    private DrawingPopup? _owner;
    private DrawingValueAnimationHandle? _slide;
    private DrawingAnimationHandle? _fade;
    private IDisposable? _deferral, _frames;
    private DrawingBoxShadowRasterCache? _shadowCache;
    private double ShadowScale => Math.Max((VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleX ?? 1, (VisualRoot as DrawingScene)?.SurfaceInfo?.ScaleY ?? 1);
    public AntDesignSelectPopupPresenter()
    { SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.SelectMotionDuration.Name); SetDynamicResource(AntDesignShadowAssist.OverrideProperty, AntDesignComponentTokens.SelectShadow.Name); Unloaded += (_, _) => Stop(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = VisualRoot is null ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingPopup;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is not null) { owner.Opened += Opened; owner.Closing += Closing; owner.Closed += Closed; }
    }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); LocalInkBounds = AntDesignShadowAssist.GetOverride(this) is { } shadow ? DrawingBoxShadowRasterCache.GetInkBounds(new Rect(0, 0, size.Width, size.Height), shadow, ShadowScale) : new Rect(-16, -12, size.Width + 32, size.Height + 32); }
    protected override void OnDraw(IDrawingContext context)
    {
        var shadow = AntDesignShadowAssist.GetOverride(this);
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (shadow is not null) DrawShadow(context, bounds, shadow, false);
        else
        for (var i = 6; i >= 1; i--)
        {
            var spread = i * 2d;
            context.FillPath(DrawingRoundedRectangle.GetPath(new Rect(-spread, 4 - spread, LayoutRect.Width + spread * 2, LayoutRect.Height + spread * 2), CornerRadius.Deflate(-spread)), Color.FromArgb((byte)(i == 1 ? 14 : 4), 0, 0, 0));
        }
        var path = DrawingRoundedRectangle.GetPath(bounds, CornerRadius);
        if (Background is SolidColorBrush solid) context.FillPath(path, solid.Color);
        else if (Background is { } brush && context is IBrushDrawingContext brushes) brushes.FillPath(path, bounds, brush);
        if (shadow is not null) DrawShadow(context, bounds, shadow, true);
    }
    private void DrawShadow(IDrawingContext context, Rect bounds, DrawingBoxShadowCollection shadow, bool inset) => (_shadowCache ??= new()).Draw(context, bounds, CornerRadius, BorderThickness, shadow,
        Foreground is SolidColorBrush ink ? ink.Color : Colors.Black, ShadowScale, (VisualRoot as DrawingScene)?.LayerBudgetBytes ?? 64L * 1024 * 1024, inset);
    private void Opened(object? sender, EventArgs e) => Animate(false, null);
    private void Closing(object? sender, DrawingPopupClosingEventArgs e) => Animate(true, e);
    private void Closed(object? sender, EventArgs e) => Stop();
    private void Animate(bool closing, DrawingPopupClosingEventArgs? args)
    {
        var current = RenderTransform; var opacity = Opacity; var interrupted = _slide is not null; Stop();
        if (!IsMotionEnabled || MotionDuration <= TimeSpan.Zero || VisualRoot is not DrawingScene scene || _owner is null ||
            GetValueSource(RenderTransformProperty) is ValueSource.Local or ValueSource.Binding || GetValueSource(OpacityProperty) is ValueSource.Local or ValueSource.Binding) return;
        var above=OpensAbove();
        var small = new DrawingTransform(1, 0, 0, .8, 0, above ? LayoutRect.Height * .2 : 0);
        if (closing) _deferral = args?.GetDeferral();
        try
        {
            var duration = MotionDuration;
            _fade = scene.Animations.Start(this, OpacityProperty, new DrawingDoubleTimeline(closing || interrupted ? opacity : 0, closing ? 0 : Opacity, duration, easing: DrawingEasing.EaseOut));
            _slide = scene.Animations.StartTransform(this, RenderTransformProperty, new DrawingTransformTimeline(closing || interrupted ? current : small, closing ? small : RenderTransform, duration, easing: DrawingEasing.EaseOut));
            _slide.Completed += Completed;
            _frames = scene.SubscribeFrames(this, _ => { if (_slide is { IsDisposed: false, IsCompleted: false } && _fade?.IsDisposed != true) return true; Stop(); return false; }, Stop, DrawingFrameOptions.CancelWhenHidden);
            if (_frames is null) Stop();
        }
        catch { Stop(); throw; }
    }
    private bool OpensAbove()
    {
        if(_owner is null)return false;
        if(_owner.PresentationMode==DrawingPopupPresentationMode.Native)
        {
            if(_owner.NativePlacementResult is { } result)return result.ContentBounds.Bottom<=result.AnchorBounds.Top+.1;
            if(_owner is IDrawingNativePopupPlacement placement&&_owner.PlacementTarget is { } target)
                return placement.GetNativePlacement(target.LayoutRect.Size,_owner.LayoutRect.Size,DrawingFlowLayout.IsRightToLeft(target)).Placement==PopupPlacement.Top;
            return _owner.Placement==PopupPlacement.Top;
        }
        var matrix=DrawingTransform.Identity;
        for(var node=_owner.PlacementTarget;node is not null&&!ReferenceEquals(node,VisualRoot);node=node.VisualParent)
            matrix=DrawingTransform.Translation(node.LayoutRect.X,node.LayoutRect.Y).Concat(DrawingPresentation.GetTransform(node)).Concat(matrix);
        var width=_owner.PlacementTarget?.LayoutRect.Width??0;
        var top=Math.Min(matrix.TransformPoint(Point.Zero).Y,matrix.TransformPoint(new(width,0)).Y);
        return _owner.LayoutRect.Bottom<=top+.1;
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) && !IsMotionEnabled) Stop(); }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void Stop()
    {
        var slide = _slide; _slide = null; var fade = _fade; _fade = null; var frames = _frames; _frames = null; var deferral = _deferral; _deferral = null;
        try { if (slide is not null) { slide.Completed -= Completed; slide.Dispose(); } }
        finally { try { fade?.Dispose(); } finally { try { frames?.Dispose(); } finally { deferral?.Dispose(); } } }
    }
    private void Disconnect() { Stop(); if (_owner is { } owner) { owner.Opened -= Opened; owner.Closing -= Closing; owner.Closed -= Closed; } _owner = null; }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
    protected override void OnReleaseDrawingResources() { _shadowCache = null; base.OnReleaseDrawingResources(); }
}
