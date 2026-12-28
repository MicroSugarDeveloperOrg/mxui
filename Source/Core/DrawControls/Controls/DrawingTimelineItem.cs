using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Generated lookless timeline occurrence. Source models and content are borrowed.</summary>
public class DrawingTimelineItem : DrawingContentControl, IDrawingSemanticElement
{
    private static readonly BindablePropertyKey<DrawingTimelineItem, object?> ItemKey = BindableProperty<DrawingTimelineItem, object?>.CreateReadOnly(nameof(Item), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, object?> ItemProperty = ItemKey.BindableProperty;
    public object? Item => GetValue(ItemProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, int> SourceIndexKey = BindableProperty<DrawingTimelineItem, int>.CreateReadOnly(nameof(SourceIndex), -1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, int> SourceIndexProperty = SourceIndexKey.BindableProperty;
    public int SourceIndex => GetValue(SourceIndexProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, int> DisplayIndexKey = BindableProperty<DrawingTimelineItem, int>.CreateReadOnly(nameof(DisplayIndex), -1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, int> DisplayIndexProperty = DisplayIndexKey.BindableProperty;
    public int DisplayIndex => GetValue(DisplayIndexProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, object?> EntryContentKey = BindableProperty<DrawingTimelineItem, object?>.CreateReadOnly(nameof(EntryContent), null, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.MeasureInTemplate);
    public static readonly BindableProperty<DrawingTimelineItem, object?> EntryContentProperty = EntryContentKey.BindableProperty;
    public object? EntryContent => GetValue(EntryContentProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, string?> TitleKey = BindableProperty<DrawingTimelineItem, string?>.CreateReadOnly(nameof(Title), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, string?> TitleProperty = TitleKey.BindableProperty;
    public string? Title => GetValue(TitleProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> HasTitleTemplateKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(HasTitleTemplate), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> HasTitleTemplateProperty = HasTitleTemplateKey.BindableProperty;
    public bool HasTitleTemplate => GetValue(HasTitleTemplateProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, IDrawingDataTemplate?> TitleTemplateKey = BindableProperty<DrawingTimelineItem, IDrawingDataTemplate?>.CreateReadOnly(nameof(TitleTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, IDrawingDataTemplate?> TitleTemplateProperty = TitleTemplateKey.BindableProperty;
    public IDrawingDataTemplate? TitleTemplate => GetValue(TitleTemplateProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, object?> IconKey = BindableProperty<DrawingTimelineItem, object?>.CreateReadOnly(nameof(Icon), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, object?> IconProperty = IconKey.BindableProperty;
    public object? Icon => GetValue(IconProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, IDrawingDataTemplate?> IconTemplateKey = BindableProperty<DrawingTimelineItem, IDrawingDataTemplate?>.CreateReadOnly(nameof(IconTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, IDrawingDataTemplate?> IconTemplateProperty = IconTemplateKey.BindableProperty;
    public IDrawingDataTemplate? IconTemplate => GetValue(IconTemplateProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, TimelineColor> ColorKey = BindableProperty<DrawingTimelineItem, TimelineColor>.CreateReadOnly(nameof(Color), TimelineColor.Primary, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, TimelineColor> ColorProperty = ColorKey.BindableProperty;
    public TimelineColor Color => GetValue(ColorProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, Brush?> IndicatorBrushKey = BindableProperty<DrawingTimelineItem, Brush?>.CreateReadOnly(nameof(IndicatorBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, Brush?> IndicatorBrushProperty = IndicatorBrushKey.BindableProperty;
    public Brush? IndicatorBrush => GetValue(IndicatorBrushProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> IsLoadingKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(IsLoading), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, bool> IsLoadingProperty = IsLoadingKey.BindableProperty;
    public bool IsLoading => GetValue(IsLoadingProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, TimelinePlacement> PlacementKey = BindableProperty<DrawingTimelineItem, TimelinePlacement>.CreateReadOnly(nameof(Placement), TimelinePlacement.Start, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, TimelinePlacement> PlacementProperty = PlacementKey.BindableProperty;
    public TimelinePlacement Placement => GetValue(PlacementProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, TimelineVariant> VariantKey = BindableProperty<DrawingTimelineItem, TimelineVariant>.CreateReadOnly(nameof(Variant), TimelineVariant.Outlined, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, TimelineVariant> VariantProperty = VariantKey.BindableProperty;
    public TimelineVariant Variant => GetValue(VariantProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, Orientation> OrientationKey = BindableProperty<DrawingTimelineItem, Orientation>.CreateReadOnly(nameof(Orientation), Orientation.Vertical, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, Orientation> OrientationProperty = OrientationKey.BindableProperty;
    public Orientation Orientation => GetValue(OrientationProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> HasTitleKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(HasTitle), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> HasTitleProperty = HasTitleKey.BindableProperty;
    public bool HasTitle => GetValue(HasTitleProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> HasOppositeLaneKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(HasOppositeLane), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> HasOppositeLaneProperty = HasOppositeLaneKey.BindableProperty;
    public bool HasOppositeLane => GetValue(HasOppositeLaneProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, double> TitleWidthKey = BindableProperty<DrawingTimelineItem, double>.CreateReadOnly(nameof(TitleWidth), 0d, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, double> TitleWidthProperty = TitleWidthKey.BindableProperty;
    public double TitleWidth => GetValue(TitleWidthProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> IsLastKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(IsLast), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> IsLastProperty = IsLastKey.BindableProperty;
    public bool IsLast => GetValue(IsLastProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> HasCustomContentKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(HasCustomContent), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> HasCustomContentProperty = HasCustomContentKey.BindableProperty;
    public bool HasCustomContent => GetValue(HasCustomContentProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, string?> TextKey = BindableProperty<DrawingTimelineItem, string?>.CreateReadOnly(nameof(Text), null, options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.MeasureInTemplate);
    public static readonly BindableProperty<DrawingTimelineItem, string?> TextProperty = TextKey.BindableProperty;
    public string? Text => GetValue(TextProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> IsTextKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(IsText), true, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingTimelineItem, bool> IsTextProperty = IsTextKey.BindableProperty;
    public bool IsText => GetValue(IsTextProperty);
    private static readonly BindablePropertyKey<DrawingTimelineItem, bool> HasIndicatorBrushKey = BindableProperty<DrawingTimelineItem, bool>.CreateReadOnly(nameof(HasIndicatorBrush), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingTimelineItem, bool> HasIndicatorBrushProperty = HasIndicatorBrushKey.BindableProperty;
    public bool HasIndicatorBrush => GetValue(HasIndicatorBrushProperty);
    private IDrawingDataTemplate? _itemTemplate;
    internal override object? PresentationContent => _itemTemplate is null ? EntryContent : Item;
    internal override IDrawingDataTemplate? PresentationTemplate => _itemTemplate;
    internal override bool IsPresentationBorrowedData => _itemTemplate is not null;
    // These properties describe the same entry payload. The active template decides
    // whether its content presenter is responsible for their geometry.
    internal override bool IsProjectedContentMeasureSource(BindableProperty property)
        => property == EntryContentProperty || property == TextProperty || base.IsProjectedContentMeasureSource(property);
    internal void Update(IDrawingTimelinePresentationContext context, DrawingTimelineState state)
    {
        var owner = context.Owner; var info = state.Info;
        var refresh = !ReferenceEquals(_itemTemplate, owner.ItemTemplate) || !ReferenceEquals(Item, state.Item) || !Equals(EntryContent, info.Content);
        _itemTemplate = owner.ItemTemplate;
        SetIfChanged(ItemKey, state.Item); SetIfChanged(SourceIndexKey, state.SourceIndex); SetIfChanged(DisplayIndexKey, state.DisplayIndex);
        if (!ReferenceEquals(DataContext, state.Item)) DataContext = state.Item;
        SetIfChanged(EntryContentKey, info.Content); SetIfChanged(TitleKey, info.Title);
        SetIfChanged(TitleTemplateKey, owner.TitleTemplate); SetIfChanged(HasTitleTemplateKey, owner.TitleTemplate is not null);
        SetIfChanged(IconKey, info.Icon); SetIfChanged(IconTemplateKey, owner.IconTemplate);
        SetIfChanged(ColorKey, info.Color); SetIfChanged(IndicatorBrushKey, info.IndicatorBrush); SetIfChanged(HasIndicatorBrushKey, info.IndicatorBrush is not null); SetIfChanged(IsLoadingKey, info.IsLoading);
        SetIfChanged(PlacementKey, state.Placement); SetIfChanged(VariantKey, owner.Variant); SetIfChanged(OrientationKey, owner.Orientation);
        SetIfChanged(HasTitleKey, owner.TitleTemplate is not null || !string.IsNullOrEmpty(info.Title));
        SetIfChanged(HasOppositeLaneKey, state.HasOppositeLane); SetIfChanged(TitleWidthKey, owner.TitleWidth); SetIfChanged(IsLastKey, state.IsLast);
        SetIfChanged(HasCustomContentKey, owner.ItemTemplate is not null);
        SetIfChanged(IsTextKey, owner.ItemTemplate is null && info.Content is not IDrawingElement);
        SetIfChanged(TextKey, info.Content?.ToString());
        if (refresh) RefreshPresentation();
    }

    private void SetIfChanged<T>(BindablePropertyKey<DrawingTimelineItem, T> key, T value)
    { if (!EqualityComparer<T>.Default.Equals(GetValue(key.BindableProperty), value)) SetValue(key, value); }
    public DrawingSemanticRole SemanticRole => DrawingSemanticRole.ListItem;
    public string? SemanticName => $"{Title} {Text}";
    public bool IsSemanticEnabled => IsInputEnabled;
    public bool InvokeSemantic() => false;
    protected override void OnDispose()
    { _itemTemplate = null; base.OnDispose(); }
}
