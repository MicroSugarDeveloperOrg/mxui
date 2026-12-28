using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned circle, number/custom icon, status glyph and optional progress ring.</summary>
public sealed class AntDesignStepsIndicator : DrawingPanel
{
    public static readonly BindableProperty<AntDesignStepsIndicator, string?> NumberProperty = BindableProperty<AntDesignStepsIndicator, string?>.Create(nameof(Number), null);
    public static readonly BindableProperty<AntDesignStepsIndicator, object?> IconProperty = BindableProperty<AntDesignStepsIndicator, object?>.Create(nameof(Icon), null);
    public static readonly BindableProperty<AntDesignStepsIndicator, IDrawingDataTemplate?> IconTemplateProperty = BindableProperty<AntDesignStepsIndicator, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null);
    public static readonly BindableProperty<AntDesignStepsIndicator, StepStatus> StatusProperty = BindableProperty<AntDesignStepsIndicator, StepStatus>.Create(nameof(Status), StepStatus.Wait, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, StepsType> TypeProperty = BindableProperty<AntDesignStepsIndicator, StepsType>.Create(nameof(Type), StepsType.Default, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, StepsVariant> VariantProperty = BindableProperty<AntDesignStepsIndicator, StepsVariant>.Create(nameof(Variant), StepsVariant.Filled, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, Brush?> ForegroundProperty = BindableProperty<AntDesignStepsIndicator, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, Brush?> AccentBrushProperty = BindableProperty<AntDesignStepsIndicator, Brush?>.Create(nameof(AccentBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, Brush?> FillBrushProperty = BindableProperty<AntDesignStepsIndicator, Brush?>.Create(nameof(FillBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, bool> HasProgressProperty = BindableProperty<AntDesignStepsIndicator, bool>.Create(nameof(HasProgress), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignStepsIndicator, double> ProgressProperty = BindableProperty<AntDesignStepsIndicator, double>.Create(nameof(Progress), 0d,
        validateValue: static (_, value) => value >= 0 && value <= 100, options: BindablePropertyOptions.AffectsRender);
    public string? Number { get => GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    public StepStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public StepsType Type { get => GetValue(TypeProperty); set => SetValue(TypeProperty, value); }
    public StepsVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public Brush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public Brush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public bool HasProgress { get => GetValue(HasProgressProperty); set => SetValue(HasProgressProperty, value); }
    public double Progress { get => GetValue(ProgressProperty); set => SetValue(ProgressProperty, value); }
    private readonly DrawingContentPresenter _content;
    private readonly DrawingTextBlock _number;
    private (double Diameter, StepStatus Status)? _glyphKey;
    private DrawingPath? _glyph;
    private (double Diameter, double Progress)? _arcKey;
    private DrawingPath? _arc;
    protected override bool DrawOwnBackground => false;
    public AntDesignStepsIndicator()
    {
        _content = new DrawingContentPresenter { Theme = null, IsHitTestVisible = false,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        _content.SetBinding(DrawingContentPresenter.ForegroundProperty, new TypedBinding<AntDesignStepsIndicator, Brush?>(this, static part => part.Foreground, nameof(Foreground)));
        _number = new DrawingTextBlock { Theme = null, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _number.SetBinding(DrawingTextBlock.ForegroundProperty, new TypedBinding<AntDesignStepsIndicator, Brush?>(this, static part => part.Foreground, nameof(Foreground)));
        Children.Add(_content); Children.Add(_number);
    }
    private void UpdateContent()
    {
        if (_content is null || IsDisposed) return;
        _content.ContentTemplate = Icon is not null ? IconTemplate : null;
        _content.Content = Icon;
        _content.IsVisible = Type != StepsType.Dot && Icon is not null;
        _number.Text = Number;
        _number.IsVisible = Type != StepsType.Dot && Icon is null && Status is StepStatus.Wait or StepStatus.Process;
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == NumberProperty || property == IconProperty || property == IconTemplateProperty || property == StatusProperty || property == TypeProperty) UpdateContent();
        if (property == HasProgressProperty) UpdateInk();
    }
    protected override Size MeasureOverride(Size constraint)
    { _content.Measure(constraint.Width, constraint.Height); _number.Measure(constraint.Width, constraint.Height); return new(Math.Max(_content.DesiredSize.Width, _number.DesiredSize.Width), Math.Max(_content.DesiredSize.Height, _number.DesiredSize.Height)); }
    protected override void ArrangeOverride(Size size) { _content.Arrange(new Rect(size)); _number.Arrange(new Rect(size)); UpdateInk(); }
    private void UpdateInk() => LocalInkBounds = HasProgress ? new Rect(-4, -4, LayoutRect.Width + 8, LayoutRect.Height + 8) : new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
    private static Color ColorOf(Brush? brush) => brush is SolidColorBrush solid ? solid.Color : Colors.Transparent;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); var d = Math.Min(LayoutRect.Width, LayoutRect.Height); if (d <= 0) return;
        var accent = ColorOf(AccentBrush); var fill = ColorOf(FillBrush); var border = ColorOf(BorderBrush); var foreground = ColorOf(Foreground);
        if (Type == StepsType.Dot) { context.FillEllipse(new Rect(0, 0, d, d), Status == StepStatus.Wait ? foreground : accent); return; }
        if (Icon is not null) return;
        var circle = DrawingRoundedRectangle.GetPath(new Rect(.5, .5, Math.Max(0, d - 1), Math.Max(0, d - 1)), new CornerRadius(d / 2));
        if (Variant == StepsVariant.Outlined)
            context.StrokePath(circle, Status == StepStatus.Wait ? border : accent, 1);
        else
        {
            var color = Status == StepStatus.Wait ? fill : Status == StepStatus.Finish ? Color.FromArgb((byte)Math.Round(accent.A * .1), accent.R, accent.G, accent.B) : accent;
            context.FillEllipse(new Rect(0, 0, d, d), color);
        }
        if (Status is StepStatus.Finish or StepStatus.Error)
        {
            var key = (d, Status);
            if (_glyphKey != key)
            {
                var builder = new DrawingPathBuilder();
                if (Status == StepStatus.Finish) builder.MoveTo(.29 * d, .5 * d).LineTo(.44 * d, .64 * d).LineTo(.72 * d, .36 * d);
                else builder.MoveTo(.36 * d, .36 * d).LineTo(.64 * d, .64 * d).MoveTo(.64 * d, .36 * d).LineTo(.36 * d, .64 * d);
                _glyph = builder.Build(); _glyphKey = key;
            }
            context.StrokePath(_glyph!, foreground, Math.Max(1.5, d / 16));
        }
        if (!HasProgress) return;
        var radius = d / 2 + 3; var center = d / 2;
        context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(-3, -3, d + 6, d + 6), new CornerRadius(radius)), fill, 2);
        if (Progress <= 0) return;
        var arcKey = (d, Progress);
        if (_arcKey != arcKey)
        {
            _arc = new DrawingPathBuilder().MoveTo(center, center - radius).ArcTo(center, center, radius, -Math.PI / 2, Math.PI * 2 * Progress / 100).Build();
            _arcKey = arcKey;
        }
        context.StrokePath(_arc!, accent, 2);
    }
    protected override void OnDispose() { try { _content.Dispose(); _number.Dispose(); } finally { base.OnDispose(); } }
}
