using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

public static class ToolTipAssist
{
    public static readonly BindableProperty<DrawingToolTip, bool> ShowArrowProperty = BindableProperty<DrawingToolTip, bool>.CreateAttached("ShowArrow", true, options: BindablePropertyOptions.AffectsArrange);
    public static bool GetShowArrow(DrawingToolTip tip) => tip.GetValue(ShowArrowProperty);
    public static void SetShowArrow(DrawingToolTip tip, bool value) => tip.SetValue(ShowArrowProperty, value);
}

/// <summary>Optional Ant Design bubble, arrow, text formatting and motion. No input or lifetime policy.</summary>
public sealed class AntDesignToolTipPresenter : DrawingContentPresenter
{
    public static readonly BindableProperty<AntDesignToolTipPresenter, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignToolTipPresenter, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(100), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    private DrawingToolTip? _owner;
    private DrawingTextBlock? _text;
    private readonly object _appearance = new();
    private readonly object _motionAppearance = new();
    private static readonly BindableProperty<AntDesignToolTipPresenter, double> ScaleProperty = BindableProperty<AntDesignToolTipPresenter, double>.Create("ToolTipScale", 1d,
        propertyChanged: static (part, _, _) => part.UpdateTransform());
    private bool _motionActive;
    private DrawingTransform _baseline;
    private DrawingAnimationHandle? _fade;
    private DrawingValueAnimationHandle? _zoom;
    private IDisposable? _deferral, _frames;
    protected override bool DrawOwnBackground => false;
    public AntDesignToolTipPresenter() { SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.ToolTipMotionDuration.Name); Unloaded += (_, _) => Stop(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = VisualRoot is null ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingToolTip;
        if (ReferenceEquals(owner, _owner)) return;
        Disconnect(); _owner = owner;
        if (owner is not null) { owner.Opened += Opened; owner.Closing += Closing; owner.Closed += Closed; owner.PropertyChanged += Changed; Appearance(); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "ShowArrow" or "Background") { Appearance(); InvalidateVisual(); }
        if (e.PropertyName == nameof(DrawingToolTip.AnchorPoint)) UpdateTransform();
    }
    private void Appearance()
    {
        if (_owner is not { } owner) return;
        owner.SetValueFromProvider(DrawingToolTip.PlacementGapProperty, ToolTipAssist.GetShowArrow(owner) ? 12d : 4d, BindableValuePriority.ThemeTrigger, _appearance);
        if (owner.Background is SolidColorBrush brush)
        {
            var c = brush.Color;
            // Contrast against an sRGB color; use the WCAG relative-luminance threshold.
            static double Linear(byte channel) { var v = channel / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
            var luminance = .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
            owner.SetValueFromProvider(DrawingContentControl.ForegroundProperty, new SolidColorBrush(luminance > .179 ? Color.FromArgb(255,0,0,0) : Color.FromArgb(255,255,255,255)), BindableValuePriority.ThemeTrigger, _appearance);
        }
        else owner.ClearValueFromProvider(DrawingContentControl.ForegroundProperty, _appearance);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        var text = PresentationContent is string && PresentationTemplate is null ? PresentedContent as DrawingTextBlock : null;
        if (!ReferenceEquals(text, _text))
        {
            ClearText(); _text = text;
            if (text is not null)
            {
                text.SetValueFromProvider(DrawingTextBlock.WrappingProperty, TextLayoutWrapping.Wrap, BindableValuePriority.Theme, _appearance);
                text.SetValueFromProvider(DrawingTextBlock.LineHeightProperty, (double?)22d, BindableValuePriority.Theme, _appearance);
            }
        }
        return base.MeasureOverride(constraint);
    }
    protected override void ArrangeOverride(Size size)
    { base.ArrangeOverride(size); LocalInkBounds = new Rect(-14, -14, size.Width + 28, size.Height + 32); }
    protected override void OnDraw(IDrawingContext context)
    {
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        // Small vector falloff avoids an offscreen blur surface for every tooltip frame.
        for (var i = 6; i >= 1; i--)
        {
            var spread = i * 1.5;
            context.FillPath(DrawingRoundedRectangle.GetPath(new Rect(-spread, 3 - spread, bounds.Width + spread * 2, bounds.Height + spread * 2), new CornerRadius(6 + spread)), Color.FromArgb((byte)(i == 1 ? 16 : 5), 0, 0, 0));
        }
        if (Background is { } background)
        {
            var bodyPath = BubblePath(bounds);
            if (background is SolidColorBrush solid) context.FillPath(bodyPath, solid.Color);
            else if (context is IBrushDrawingContext brushes) brushes.FillPath(bodyPath, LocalInkBounds ?? bounds, background);
        }
    }
    private DrawingPath BubblePath(Rect bounds)
    {
        if (_owner is not { } owner || !ToolTipAssist.GetShowArrow(owner)) return DrawingRoundedRectangle.GetPath(bounds, CornerRadius);
        // One contour avoids a darker overlap seam with translucent backgrounds.
        var w = bounds.Width; var h = bounds.Height; var limit = Math.Min(w, h) / 2;
        var tl = Math.Min(CornerRadius.TopLeft, limit); var tr = Math.Min(CornerRadius.TopRight, limit);
        var br = Math.Min(CornerRadius.BottomRight, limit); var bl = Math.Min(CornerRadius.BottomLeft, limit);
        var a = owner.AnchorPoint; var side = (int)owner.ActualPlacement / 3;
        var path = new DrawingPathBuilder().MoveTo(tl, 0);
        if (side == 1) Arrow(path, a, 1, 0, 0, -1);
        path.LineTo(w - tr, 0).CubicTo(w - tr * .447715, 0, w, tr * .447715, w, tr);
        if (side == 2) Arrow(path, a, 0, 1, 1, 0);
        path.LineTo(w, h - br).CubicTo(w, h - br * .447715, w - br * .447715, h, w - br, h);
        if (side == 0) Arrow(path, a, -1, 0, 0, 1);
        path.LineTo(bl, h).CubicTo(bl * .447715, h, 0, h - bl * .447715, 0, h - bl);
        if (side == 3) Arrow(path, a, 0, -1, -1, 0);
        return path.LineTo(0, tl).CubicTo(0, tl * .447715, tl * .447715, 0, tl, 0).Close().Build();
    }
    private static void Arrow(DrawingPathBuilder path, Point anchor, double tx, double ty, double nx, double ny)
    {
        Point P(double t, double n) => new(anchor.X + tx * t + nx * n, anchor.Y + ty * t + ny * n);
        var start = P(-8, 0); path.LineTo(start.X, start.Y);
        void Curve(double t1, double n1, double t2, double n2, double t3, double n3)
        { var p1 = P(t1, n1); var p2 = P(t2, n2); var p3 = P(t3, n3); path.CubicTo(p1.X, p1.Y, p2.X, p2.Y, p3.X, p3.Y); }
        Curve(-5, 0, -2, 6, -.7, 7.3); Curve(-.3, 8, .3, 8, .7, 7.3); Curve(2, 6, 5, 0, 8, 0);
    }
    private void Opened(object? sender, EventArgs e) => Animate(false, null);
    private void Closing(object? sender, DrawingPopupClosingEventArgs e) => Animate(true, e);
    private void Closed(object? sender, EventArgs e) => Stop();
    private void Animate(bool closing, DrawingPopupClosingEventArgs? args)
    {
        var currentScale = GetValue(ScaleProperty); var currentOpacity = Opacity;
        var interrupted = _zoom is not null;
        Stop();
        if (!IsMotionEnabled || MotionDuration <= TimeSpan.Zero || VisualRoot is not DrawingScene scene || _owner is null ||
            GetValueSource(RenderTransformProperty) is ValueSource.Local or ValueSource.Binding || GetValueSource(OpacityProperty) is ValueSource.Local or ValueSource.Binding) return;
        _baseline = RenderTransform; _motionActive = true;
        if (closing) _deferral = args?.GetDeferral();
        try
        {
            var duration = MotionDuration;
            _fade = scene.Animations.Start(this, OpacityProperty, new DrawingDoubleTimeline(closing || interrupted ? currentOpacity : 0, closing ? 0 : Opacity, duration, easing: DrawingEasing.EaseOut));
            _zoom = scene.Animations.StartKeyframes(this, ScaleProperty, new DrawingKeyframeTimeline<double>(new[] {
                new DrawingKeyframe<double>(0, closing || interrupted ? currentScale : .8), new DrawingKeyframe<double>(1, closing ? .8 : 1) },
                duration, DrawingInterpolators.Double, easing: DrawingEasing.EaseOut));
            _zoom.Completed += Completed;
            _frames = scene.SubscribeFrames(this, _ => {
                if (_zoom is { IsDisposed: false, IsCompleted: false } && _fade?.IsDisposed != true &&
                    GetValueSource(RenderTransformProperty) is not (ValueSource.Local or ValueSource.Binding) && GetValueSource(OpacityProperty) is not (ValueSource.Local or ValueSource.Binding)) return true;
                Stop(); return false;
            }, Stop, DrawingFrameOptions.CancelWhenHidden);
            if (_frames is null) Stop();
        }
        catch { Stop(); throw; }
    }
    private void Completed(object? sender, EventArgs e) => Stop();
    private void UpdateTransform()
    {
        if (!_motionActive || _owner is null) return;
        var scale = GetValue(ScaleProperty); var anchor = _owner.AnchorPoint;
        SetValueFromProvider(RenderTransformProperty, new DrawingTransform(scale, 0, 0, scale, anchor.X * (1 - scale), anchor.Y * (1 - scale)).Concat(_baseline),
            BindableValuePriority.StyleTrigger, _motionAppearance);
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if ((property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) && !IsMotionEnabled) Stop();
    }
    private void Stop()
    {
        _motionActive = false;
        var zoom = _zoom; _zoom = null; var fade = _fade; _fade = null;
        var frames = _frames; _frames = null; var deferral = _deferral; _deferral = null;
        try { if (zoom is not null) { zoom.Completed -= Completed; zoom.Dispose(); } }
        finally
        {
            try { fade?.Dispose(); }
            finally
            {
                try { ClearValueFromProvider(RenderTransformProperty, _motionAppearance); }
                finally { try { frames?.Dispose(); } finally { deferral?.Dispose(); } }
            }
        }
    }
    private void ClearText()
    {
        if (_text is { IsDisposed: false } text) { text.ClearValueFromProvider(DrawingTextBlock.WrappingProperty, _appearance); text.ClearValueFromProvider(DrawingTextBlock.LineHeightProperty, _appearance); }
        _text = null;
    }
    private void Disconnect()
    {
        Stop(); ClearText();
        if (_owner is { } owner)
        {
            owner.Opened -= Opened; owner.Closing -= Closing; owner.Closed -= Closed; owner.PropertyChanged -= Changed;
            if (!owner.IsDisposed) { owner.ClearValueFromProvider(DrawingToolTip.PlacementGapProperty, _appearance); owner.ClearValueFromProvider(DrawingContentControl.ForegroundProperty, _appearance); }
        }
        _owner = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

