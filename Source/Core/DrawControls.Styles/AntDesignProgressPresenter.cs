using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Line, circle, dashboard and step drawing with theme-owned interpolation and active sheen.</summary>
public sealed class AntDesignProgressPresenter : DrawingPanel, ICompositionContentRequirementsProvider
{
    private static readonly BindableProperty<AntDesignProgressPresenter, Brush?> SuccessBrushProperty = BindableProperty<AntDesignProgressPresenter, Brush?>.Create("SuccessBrush", null, options: BindablePropertyOptions.AffectsRender);
    private static readonly BindableProperty<AntDesignProgressPresenter, Brush?> ErrorBrushProperty = BindableProperty<AntDesignProgressPresenter, Brush?>.Create("ErrorBrush", null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignProgressPresenter, Brush?> ForegroundProperty = BindableProperty<AntDesignProgressPresenter, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private readonly DrawingTextBlock _text = new() { Theme = null, FontSize = 14, IsHitTestVisible = false };
    private readonly object _appearance = new();
    private static readonly BindableProperty<AntDesignProgressPresenter, Brush?> InsideTextBrushProperty = BindableProperty<AntDesignProgressPresenter, Brush?>.Create("InsideTextBrush", null, options: BindablePropertyOptions.AffectsRender);
    private static readonly BindableProperty<AntDesignProgressPresenter, Brush?> TextBrushProperty = BindableProperty<AntDesignProgressPresenter, Brush?>.Create("TextBrush", null, options: BindablePropertyOptions.AffectsRender);
    private DrawingProgressBar? _owner;
    private IDisposable? _frames;
    private double _fraction, _from, _target, _elapsed, _phase;
    private bool _initialized, _unloaded;
    public bool IsAnimating => _frames is not null;
    public double DisplayedFraction => _fraction;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override bool DrawOwnBackground => false;
    public AntDesignProgressPresenter()
    {
        IsHitTestVisible = false; Children.Add(_text);
        SetDynamicResource(SuccessBrushProperty, "antd.success"); SetDynamicResource(ErrorBrushProperty, "antd.error");
        SetDynamicResource(TextBrushProperty, "antd.text"); SetDynamicResource(InsideTextBrushProperty, "antd.text-light");
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Disconnect(); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingProgressBar;
        if (!ReferenceEquals(owner, _owner))
        { Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; }
        Synchronize();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) { Synchronize(); InvalidateMeasure(); InvalidateVisual(); }
    private ProgressShape Shape => _owner is { } owner ? ProgressAssist.GetShape(owner) : ProgressShape.Line;
    private ProgressStatus Status => _owner is { } owner ? ProgressAssist.GetStatus(owner) : ProgressStatus.Normal;
    private bool Cycling => _owner is { IsIndeterminate: true } || Status == ProgressStatus.Active && _target < 1;
    private void Synchronize()
    {
        if (_owner is not { } owner) return;
        var target = Math.Max(0, Math.Min(1, owner.RangeFraction));
        if (!_initialized) { _initialized = true; _fraction = _target = target; }
        if (_target != target) { _from = _fraction; _target = target; _elapsed = 0; }
        _text.Text = !owner.ShowProgressText || owner.IsIndeterminate ? "" : owner.ProgressTextFormat != "{0:0}%" ? owner.ProgressText : Status == ProgressStatus.Exception ? "×" : Status == ProgressStatus.Success || target >= 1 ? "✓" : owner.ProgressText;
        var labelBrush = Shape == ProgressShape.Line && ProgressAssist.GetTextPosition(owner) != ProgressTextPosition.OutsideEnd ? GetValue(InsideTextBrushProperty) : Status == ProgressStatus.Exception ? GetValue(ErrorBrushProperty) : Status == ProgressStatus.Success || target >= 1 ? GetValue(SuccessBrushProperty) : GetValue(TextBrushProperty);
        _text.SetValueFromProvider(DrawingTextBlock.ForegroundProperty, labelBrush, BindableValuePriority.ThemeTrigger, _appearance);
        _text.FontSize = Shape == ProgressShape.Line ? owner.FontSize : owner.StyleClasses.Contains("small") ? 14 : 20;
        if (!IsMotionEnabled || !IsVisible || IsDisposed || _unloaded || VisualRoot is not IDrawingFrameClock clock)
        { Stop(); _fraction = _target; return; }
        if (_fraction == _target && !Cycling) { Stop(); return; }
        if (_frames is null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
    }
    private bool Advance(TimeSpan delta)
    {
        if (!IsMotionEnabled || !IsVisible || IsDisposed || _unloaded) { Stop(); _fraction = _target; return false; }
        var seconds = Math.Max(0, delta.TotalSeconds); _elapsed += seconds;
        var t = Math.Min(1, _elapsed / .3); _fraction = t >= 1 ? _target : _from + (_target - _from) * (1 - Math.Pow(1 - t, 3));
        _phase = (_phase + seconds / 2.4) % 1; InvalidateVisual();
        if (_fraction != _target || Cycling) return true; Stop(); return false;
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty p, object? old, object? value)
    { base.OnBindablePropertyValueChanged(p, old, value); if (p == AreAnimationsEnabledProperty || p == IsReducedMotionPreferredProperty || p == IsVisibleProperty) Synchronize(); }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); _text.Measure(constraint.Width, constraint.Height);
        return Shape == ProgressShape.Line ? new Size(120, 24) : new Size(120, 120);
    }
    protected override void ArrangeOverride(Size size)
    {
        _text.Measure(size.Width, size.Height); var text = _text.DesiredSize;
        if (Shape != ProgressShape.Line) _text.Arrange(new Rect((size.Width - text.Width) / 2, (size.Height - text.Height) / 2, text.Width, text.Height));
        else if (_owner?.Orientation == Orientation.Vertical) _text.Arrange(new Rect((size.Width - text.Width) / 2, size.Height - text.Height, text.Width, text.Height));
        else
        {
            var position = _owner is null ? ProgressTextPosition.OutsideEnd : ProgressAssist.GetTextPosition(_owner);
            var rtl = DrawingFlowLayout.IsRightToLeft(this);
            var x = position == ProgressTextPosition.InsideCenter ? (size.Width - text.Width) / 2 : position == ProgressTextPosition.InsideStart ? 8 : Math.Max(0, size.Width - text.Width - (position == ProgressTextPosition.OutsideEnd ? 0 : 8));
            _text.Arrange(new Rect(rtl ? size.Width - x - text.Width : x, (size.Height - text.Height) / 2, text.Width, text.Height));
        }
        Synchronize();
    }
    protected override void OnDraw(IDrawingContext context)
    {
        if (_owner is not { } owner) return;
        Synchronize();
        var brush = owner.GetValueSource(DrawingRangeBase.ForegroundProperty) is ValueSource.Local or ValueSource.Binding ? Foreground : Status == ProgressStatus.Exception ? (Brush?)GetValue(ErrorBrushProperty) : Status == ProgressStatus.Success || _target >= 1 ? (Brush?)GetValue(SuccessBrushProperty) : Foreground;
        var steps = ProgressAssist.GetSteps(owner); var shape = Shape;
        var small = owner.StyleClasses.Contains("small");
        var successBrush = ProgressAssist.GetSuccessBrush(owner) ?? GetValue(SuccessBrushProperty);
        if (shape != ProgressShape.Line)
        {
            var d = Math.Min(LayoutRect.Width, LayoutRect.Height); var stroke = Math.Min(d, ProgressAssist.GetStrokeThickness(owner) is > 0 and var customStroke ? customStroke : small ? 4d : 6d); var radius = (d - stroke) / 2; if (radius <= 0) return;
            var cx = LayoutRect.Width / 2; var cy = LayoutRect.Height / 2;
            var gap = shape == ProgressShape.Dashboard ? ProgressAssist.GetGapDegrees(owner) * Math.PI / 180 : 0;
            var gapCenter = ProgressAssist.GetGapPosition(owner) switch { ProgressGapPosition.Top => -Math.PI / 2, ProgressGapPosition.Left => Math.PI, ProgressGapPosition.Right => 0, _ => Math.PI / 2 };
            var start = shape == ProgressShape.Dashboard ? gapCenter + gap / 2 : -Math.PI / 2;
            var sweep = Math.PI * 2 - gap;
            var bounds = new Rect(cx - d / 2, cy - d / 2, d, d);
            void Arc(double a, double b, Brush? color)
            {
                if (color is null || b <= a) return;
                var angle = start + sweep * a; var length = sweep * (b - a);
                var outer = radius + stroke / 2; var inner = Math.Max(0, radius - stroke / 2);
                // Filled annulus supports the same public brush contract as line progress, including gradients.
                var builder = new DrawingPathBuilder().MoveTo(cx + outer * Math.Cos(angle), cy + outer * Math.Sin(angle)).ArcTo(cx, cy, outer, angle, length);
                if (inner > 0) builder.LineTo(cx + inner * Math.Cos(angle + length), cy + inner * Math.Sin(angle + length)).ArcTo(cx, cy, inner, angle + length, -length);
                else builder.LineTo(cx, cy);
                var path = builder.Close().Build();
                AntDesignBrushPainter.FillPath(context, path, bounds, color);
                if (steps == 0 && length < Math.PI * 2 - .001 && ProgressAssist.GetLineCap(owner) != ProgressLineCap.Butt)
                    foreach (var end in new[] { angle, angle + length })
                    {
                        var x = cx + radius * Math.Cos(end); var y = cy + radius * Math.Sin(end);
                        var cap = ProgressAssist.GetLineCap(owner) == ProgressLineCap.Round
                            ? new DrawingPathBuilder().AddEllipse(new Rect(x - stroke / 2, y - stroke / 2, stroke, stroke)).Build()
                            : new DrawingPathBuilder().MoveTo(x + Math.Cos(end) * stroke / 2 - Math.Sin(end) * stroke / 2, y + Math.Sin(end) * stroke / 2 + Math.Cos(end) * stroke / 2)
                                .LineTo(x - Math.Cos(end) * stroke / 2 - Math.Sin(end) * stroke / 2, y - Math.Sin(end) * stroke / 2 + Math.Cos(end) * stroke / 2)
                                .LineTo(x - Math.Cos(end) * stroke / 2 + Math.Sin(end) * stroke / 2, y - Math.Sin(end) * stroke / 2 - Math.Cos(end) * stroke / 2)
                                .LineTo(x + Math.Cos(end) * stroke / 2 + Math.Sin(end) * stroke / 2, y + Math.Sin(end) * stroke / 2 - Math.Cos(end) * stroke / 2).Close().Build();
                        AntDesignBrushPainter.FillPath(context, cap, bounds, color);
                    }
            }
            var success = Math.Min(_fraction, owner.SuccessFraction);
            if (steps > 0) for (var i = 0; i < steps; i++) Arc((double)i / steps + Math.Min(ProgressAssist.GetStepGap(owner) / (radius * sweep * 2), .25 / steps), (double)(i + 1) / steps - Math.Min(ProgressAssist.GetStepGap(owner) / (radius * sweep * 2), .25 / steps), (i + .5) / steps <= success ? successBrush : (i + .5) / steps <= _fraction ? brush : Background);
            else { Arc(0, 1, Background); if (owner.IsIndeterminate) Arc(_phase * .7, Math.Min(1, _phase * .7 + .3), brush); else { Arc(0, _fraction, brush); Arc(0, success, successBrush); } }
            return;
        }
        var vertical = owner.Orientation == Orientation.Vertical; var rtl = !vertical && DrawingFlowLayout.IsRightToLeft(owner);
        var textReserve = string.IsNullOrEmpty(_text.Text) || ProgressAssist.GetTextPosition(owner) != ProgressTextPosition.OutsideEnd ? 0 : (vertical ? _text.DesiredSize.Height : _text.DesiredSize.Width) + 8;
        var length = Math.Max(0, (vertical ? LayoutRect.Height : LayoutRect.Width) - textReserve); var cross = vertical ? LayoutRect.Width : LayoutRect.Height;
        var thickness = Math.Min(cross, ProgressAssist.GetStrokeThickness(owner) is > 0 and var custom ? custom : small ? 6 : 8); var origin = rtl ? textReserve : 0;
        Rect Segment(double a, double b) => vertical ? new Rect((cross - thickness) / 2, (1 - b) * length, thickness, (b - a) * length) : new Rect(origin + (rtl ? 1 - b : a) * length, (cross - thickness) / 2, (b - a) * length, thickness);
        void Fill(Rect rect, Brush? color) { if (color is not null && rect.Width > 0 && rect.Height > 0) AntDesignBrushPainter.FillPath(context, DrawingRoundedRectangle.GetPath(rect, new CornerRadius(steps > 0 || ProgressAssist.GetLineCap(owner) != ProgressLineCap.Round ? 0 : thickness / 2)), Segment(0, 1), color); }
        if (steps > 0)
        {
            var gap = Math.Min(ProgressAssist.GetStepGap(owner), length / steps / 3);
            for (var i = 0; i < steps; i++) { var rect = Segment((double)i / steps, (double)(i + 1) / steps); rect = vertical ? new Rect(rect.X, rect.Y, rect.Width, Math.Max(0, rect.Height - gap)) : new Rect(rect.X, rect.Y, Math.Max(0, rect.Width - gap), rect.Height); Fill(rect, (i + .5) / steps <= Math.Min(_fraction, owner.SuccessFraction) ? successBrush : (i + .5) / steps <= _fraction ? brush : Background); }
        }
        else
        {
            Fill(Segment(0, 1), Background);
            if (owner.IsIndeterminate) { var phase = IsMotionEnabled ? _phase : .35; Fill(Segment(phase * .7, Math.Min(1, phase * .7 + .3)), brush); }
            else { Fill(Segment(0, _fraction), brush); Fill(Segment(0, Math.Min(_fraction, owner.SuccessFraction)), successBrush); if (Status == ProgressStatus.Active && IsMotionEnabled && _fraction > 0) Fill(Segment(_phase * _fraction, Math.Min(_fraction, _phase * _fraction + .15)), new SolidColorBrush(Color.FromArgb(80, 255, 255, 255))); }
        }
    }
    private void Stop() { var frames = _frames; _frames = null; frames?.Dispose(); }
    private void Disconnect() { Stop(); if (_owner is not null) _owner.PropertyChanged -= Changed; _owner = null; _initialized = false; }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
