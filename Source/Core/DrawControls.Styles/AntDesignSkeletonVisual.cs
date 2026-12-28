using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Cached vector placeholders with one shared moving gradient across all article rows.</summary>
public sealed class AntDesignSkeletonVisual : AntDesignLoadingVisual
{
    public static readonly BindableProperty<AntDesignSkeletonVisual, SkeletonKind> KindProperty = BindableProperty<AntDesignSkeletonVisual, SkeletonKind>.Create(nameof(Kind), SkeletonKind.Article, validateValue: static (_, v) => v >= SkeletonKind.Article && v <= SkeletonKind.Node, options: BindablePropertyOptions.AffectsMeasure);
    public SkeletonKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, SkeletonSize> SizeProperty = BindableProperty<AntDesignSkeletonVisual, SkeletonSize>.Create(nameof(Size), SkeletonSize.Medium, validateValue: static (_, v) => v >= SkeletonSize.Small && v <= SkeletonSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public SkeletonSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, SkeletonShape> ShapeProperty = BindableProperty<AntDesignSkeletonVisual, SkeletonShape>.Create(nameof(Shape), SkeletonShape.Default, validateValue: static (_, v) => v >= SkeletonShape.Default && v <= SkeletonShape.Round, options: BindablePropertyOptions.AffectsMeasure);
    public SkeletonShape Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, bool> IsRoundProperty = BindableProperty<AntDesignSkeletonVisual, bool>.Create(nameof(IsRound), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsRound { get => GetValue(IsRoundProperty); set => SetValue(IsRoundProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, bool> ShowAvatarProperty = BindableProperty<AntDesignSkeletonVisual, bool>.Create(nameof(ShowAvatar), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool ShowAvatar { get => GetValue(ShowAvatarProperty); set => SetValue(ShowAvatarProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, bool> ShowTitleProperty = BindableProperty<AntDesignSkeletonVisual, bool>.Create(nameof(ShowTitle), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool ShowTitle { get => GetValue(ShowTitleProperty); set => SetValue(ShowTitleProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, bool> ShowParagraphProperty = BindableProperty<AntDesignSkeletonVisual, bool>.Create(nameof(ShowParagraph), true, options: BindablePropertyOptions.AffectsMeasure);
    public bool ShowParagraph { get => GetValue(ShowParagraphProperty); set => SetValue(ShowParagraphProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, int> RowsProperty = BindableProperty<AntDesignSkeletonVisual, int>.Create(nameof(Rows), 3, validateValue: static (_, v) => v >= 0 && v <= 1000, options: BindablePropertyOptions.AffectsMeasure);
    public int Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, double> TitleWidthProperty = BindableProperty<AntDesignSkeletonVisual, double>.Create(nameof(TitleWidth), .38, validateValue: static (_, v) => FiniteFraction(v), options: BindablePropertyOptions.AffectsMeasure);
    public double TitleWidth { get => GetValue(TitleWidthProperty); set => SetValue(TitleWidthProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, double> LastLineWidthProperty = BindableProperty<AntDesignSkeletonVisual, double>.Create(nameof(LastLineWidth), .61, validateValue: static (_, v) => FiniteFraction(v), options: BindablePropertyOptions.AffectsMeasure);
    public double LastLineWidth { get => GetValue(LastLineWidthProperty); set => SetValue(LastLineWidthProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, IReadOnlyList<double>?> RowWidthsProperty = BindableProperty<AntDesignSkeletonVisual, IReadOnlyList<double>?>.Create(nameof(RowWidths), null, validateValue: static (_, v) => v is null || v.All(FiniteFraction), options: BindablePropertyOptions.AffectsMeasure);
    public IReadOnlyList<double>? RowWidths { get => GetValue(RowWidthsProperty); set => SetValue(RowWidthsProperty, value); }

    public static readonly BindableProperty<AntDesignSkeletonVisual, Brush?> FillBrushProperty = BindableProperty<AntDesignSkeletonVisual, Brush?>.Create(nameof(FillBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    public static readonly BindableProperty<AntDesignSkeletonVisual, Brush?> HighlightBrushProperty = BindableProperty<AntDesignSkeletonVisual, Brush?>.Create(nameof(HighlightBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? HighlightBrush { get => GetValue(HighlightBrushProperty); set => SetValue(HighlightBrushProperty, value); }
    private readonly List<DrawingPath> _shapes = new();
    private readonly LinearGradientBrush?[] _gradients = new LinearGradientBrush?[64];
    private Size? _geometrySize;
    private DrawingPath? _imageGlyph;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignSkeletonVisual);
    private double Unit => Size == SkeletonSize.Small ? 24 : Size == SkeletonSize.Large ? 40 : 32;
    private Size NaturalSize => Kind switch
    {
        SkeletonKind.Avatar => new Size(Unit + (Size == SkeletonSize.Medium ? 8 : 0), Unit + (Size == SkeletonSize.Medium ? 8 : 0)),
        SkeletonKind.Button => new Size(Shape is SkeletonShape.Circle or SkeletonShape.Square ? Unit : Unit * 2, Unit),
        SkeletonKind.Input => new Size(Unit * 5, Unit),
        SkeletonKind.Image or SkeletonKind.Node => new Size(96, 96),
        _ => new Size(240, Math.Max(ShowAvatar ? 40 : 0, (ShowTitle ? 16 : 0) + (ShowParagraph && Rows > 0 ? (ShowTitle ? 28 : 0) + Rows * 32 - 16 : 0)))
    };
    protected override Size MeasureOverride(Size constraint)
    {
        var natural = NaturalSize;
        return new Size(Math.Min(constraint.Width, natural.Width), Math.Min(constraint.Height, natural.Height));
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == FillBrushProperty || property == HighlightBrushProperty) Array.Clear(_gradients, 0, _gradients.Length);
        else if (property != IsActiveProperty && property != AreAnimationsEnabledProperty && property != IsReducedMotionPreferredProperty)
            _geometrySize = null;
    }
    private void EnsureGeometry(Size size)
    {
        if (_geometrySize is { } previous && previous.Equals(size)) return;
        _geometrySize = size; _shapes.Clear(); _imageGlyph = null;
        var w = size.Width; var h = size.Height;
        void Add(double x, double y, double width, double height, double radius)
        {
            width = Math.Max(0, Math.Min(width, w - x)); height = Math.Max(0, Math.Min(height, h - y));
            if (width <= 0 || height <= 0) return;
            if (FlowDirection == DrawingFlowDirection.RightToLeft) x = w - x - width;
            _shapes.Add(DrawingRoundedRectangle.GetPath(new Rect(x, y, width, height), new CornerRadius(radius)));
        }
        if (Kind == SkeletonKind.Article)
        {
            var offset = ShowAvatar ? Math.Min(w, 56) : 0; var body = Math.Max(0, w - offset);
            if (ShowAvatar) Add(0, 0, 40, 40, Shape == SkeletonShape.Square ? 4 : 20);
            if (ShowTitle) Add(offset, ShowAvatar ? 8 : 0, body * TitleWidth, 16, IsRound ? 8 : 4);
            if (ShowParagraph)
                for (var i = 0; i < Rows; i++)
                {
                    var fraction = RowWidths is { } widths && i < widths.Count ? widths[i] : i == Rows - 1 && Rows > 1 ? LastLineWidth : 1;
                    Add(offset, (ShowTitle ? 44 : 0) + i * 32, body * fraction, 16, IsRound ? 8 : 4);
                }
        }
        else
        {
            var radius = Shape == SkeletonShape.Circle || Kind == SkeletonKind.Avatar && Shape == SkeletonShape.Default ? Math.Min(w, h) / 2 :
                Shape == SkeletonShape.Round ? h / 2 : 4;
            Add(0, 0, w, h, radius);
            if (Kind == SkeletonKind.Image)
                _imageGlyph = new DrawingPathBuilder().MoveTo(w * .28, h * .66).LineTo(w * .43, h * .44)
                    .LineTo(w * .54, h * .57).LineTo(w * .65, h * .4).LineTo(w * .78, h * .66).Close().Build();
        }
    }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (LayoutRect.Width <= 0 || LayoutRect.Height <= 0 || FillBrush is not SolidColorBrush fill) return;
        EnsureGeometry(new Size(LayoutRect.Width, LayoutRect.Height));
        Brush brush = fill;
        if (IsAnimating && HighlightBrush is SolidColorBrush highlight && context is IBrushDrawingContext)
        {
            var index = Math.Min(63, (int)(Phase * 64));
            // Reuse a bounded phase palette instead of allocating brushes and stops on every frame.
            brush = _gradients[index] ??= new LinearGradientBrush(new Point(index / 63d * 2 - 1.5, .5), new Point(index / 63d * 2, .5),
                new GradientStop(0, fill.Color), new GradientStop(.5, highlight.Color), new GradientStop(1, fill.Color));
        }
        var box = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        foreach (var shape in _shapes)
            if (context is IBrushDrawingContext brushes) brushes.FillPath(shape, box, brush);
            else context.FillPath(shape, fill.Color);
        if (_imageGlyph is not null && HighlightBrush is SolidColorBrush ink)
        {
            context.FillPath(_imageGlyph, ink.Color);
            context.FillEllipse(new Rect(box.Width * .28, box.Height * .28, box.Width * .12, box.Height * .12), ink.Color);
        }
    }
    private static bool FiniteFraction(double v) => !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0 && v <= 1;
}

