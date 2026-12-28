using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned thumb travel and loading glyph. Input and checked value remain in Core.</summary>
public sealed class AntDesignSwitchPresenter : DrawingSwitchPresenter, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignSwitchPresenter, TimeSpan> MotionDurationProperty = BindableProperty<AntDesignSwitchPresenter, TimeSpan>.Create(nameof(MotionDuration), TimeSpan.FromMilliseconds(200), validateValue: static (_, value) => value >= TimeSpan.Zero);
    public static readonly BindableProperty<AntDesignSwitchPresenter, double> ThumbInsetProperty = BindableProperty<AntDesignSwitchPresenter, double>.Create(nameof(ThumbInset), 2d, validateValue: static (_, value) => value >= 0 && !double.IsInfinity(value), options: BindablePropertyOptions.AffectsRender);
    public TimeSpan MotionDuration { get => GetValue(MotionDurationProperty); set => SetValue(MotionDurationProperty, value); }
    public double ThumbInset { get => GetValue(ThumbInsetProperty); set => SetValue(ThumbInsetProperty, value); }
    public static readonly BindableProperty<AntDesignSwitchPresenter, bool> IsLoadingProperty = BindableProperty<AntDesignSwitchPresenter, bool>.Create(nameof(IsLoading), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSwitchPresenter, Brush?> LoadingBrushProperty = BindableProperty<AntDesignSwitchPresenter, Brush?>.Create(nameof(LoadingBrush), null, options: BindablePropertyOptions.AffectsRender);
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public Brush? LoadingBrush { get => GetValue(LoadingBrushProperty); set => SetValue(LoadingBrushProperty, value); }
    private IDisposable? _frames;
    private double _position, _from, _target, _elapsed, _phase;
    private double _duration = .2;
    private bool _initialized, _unloaded;
    public bool IsAnimating => _frames is not null;
    public double ThumbPosition => _position;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override bool DrawOwnBackground => false;
    public AntDesignSwitchPresenter()
    {
        SetDynamicResource(MotionDurationProperty, AntDesignComponentTokens.SwitchMotionDuration.Name);
        SetDynamicResource(ThumbInsetProperty, AntDesignComponentTokens.SwitchThumbInset.Name);
        Loaded += (_, _) => { _unloaded = false; Synchronize(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Stop(); _initialized = false; Synchronize(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    {
        base.OnBindablePropertyValueChanged(p, old, value);
        if (p == DragPositionProperty && double.IsNaN((double)value!))
        {
            // Released: animate from where the knob was dropped to the committed side.
            _from = _position;
            _target = IsChecked == true ? 1 : 0;
            _elapsed = 0;
            _duration = MotionDuration.TotalSeconds;
            if (_duration == 0) SetThumbPosition(_target);
        }
        if (p == DragPositionProperty || p == IsCheckedProperty || p == IsLoadingProperty || p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty || p == IsVisibleProperty) Synchronize();
    }
    private void Synchronize()
    {
        var target = IsChecked == true ? 1d : 0d;
        if (!_initialized) { _initialized = true; _position = _target = target; }
        if (!double.IsNaN(DragPosition))
        {
            // The switch is dragging the knob: follow it directly, no motion.
            Stop();
            SetThumbPosition(Math.Max(0, Math.Min(1, DragPosition)));
            return;
        }
        if (target != _target)
        {
            _from = _position;
            _target = target;
            _elapsed = 0;
            _duration = MotionDuration.TotalSeconds;
            if (_duration == 0) SetThumbPosition(target);
        }
        if (!IsMotionEnabled || !IsVisible || _unloaded || IsDisposed || VisualRoot is not IDrawingFrameClock clock)
        {
            Stop();
            SetThumbPosition(_target);
            return;
        }
        if (_position == _target && !IsLoading) { Stop(); return; }
        if (_frames is null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
    }
    private void SetThumbPosition(double position)
    {
        if (_position == position) return;
        _position = position;
        InvalidateVisual();
        if (Knob is not null) InvalidateArrange();
    }
    private bool Advance(TimeSpan delta)
    {
        if (!IsMotionEnabled || _unloaded || !IsVisible || IsDisposed) { Stop(); _position = _target; return false; }
        _elapsed += Math.Max(0, delta.TotalSeconds); var t = _duration <= 0 ? 1 : Math.Min(1, _elapsed / _duration);
        _position = t >= 1 ? _target : _from + (_target - _from) * (1 - Math.Pow(1 - t, 3));
        _phase = (_phase + Math.Max(0, delta.TotalSeconds)) % 1; InvalidateVisual(); if (Knob is not null) InvalidateArrange();
        if (_position != _target || IsLoading) return true;
        Stop(); return false;
    }
    private void Stop() { var frames = _frames; _frames = null; frames?.Dispose(); }
    protected override void OnDraw(IDrawingContext context)
    {
        Synchronize();
        var bounds = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (Background is { } rail) AntDesignBrushPainter.FillRoundedRectangle(context, bounds, CornerRadius, rail);
        var inset = Math.Min(ThumbInset, Math.Min(bounds.Width, bounds.Height) / 2);
        var d = Math.Max(0, Math.Min(bounds.Width, bounds.Height) - inset * 2); if (d <= 0 || Knob is not null || ThumbBrush is not { } brush) return;
        var position = DrawingFlowLayout.IsRightToLeft(this) ? 1 - _position : _position;
        var thumb = new Rect(inset + position * Math.Max(0, bounds.Width - d - inset * 2), inset, d, d);
        AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(thumb).Build(), thumb, brush);
        if (!IsLoading || LoadingBrush is not SolidColorBrush spin) return;
        var radius = Math.Max(1, d / 2 - 3); var cx = thumb.X + d / 2; var cy = thumb.Y + d / 2;
        var angle = _phase * Math.PI * 2;
        var path = new DrawingPathBuilder().MoveTo(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)).ArcTo(cx, cy, radius, angle, Math.PI * 1.5).Build();
        context.StrokePath(path, spin.Color, 1.5);
    }
    // A knob element (Knob slot) follows the animated position while motion runs, the settled side otherwise.
    protected override double KnobPosition
    { get { var p = !double.IsNaN(DragPosition) || _frames is not null ? _position : IsChecked == true ? 1 : 0; return DrawingFlowLayout.IsRightToLeft(this) ? 1 - p : p; } }
    protected override double KnobInset => ThumbInset;
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
