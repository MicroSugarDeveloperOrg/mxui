using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Optional observable data; an ordinary ViewModel with ItemSelector is equally supported.</summary>
public class DrawingTimelineEntry : BindableObject
{
    public static readonly BindableProperty<DrawingTimelineEntry, object?> ContentProperty = BindableProperty<DrawingTimelineEntry, object?>.Create(nameof(Content), null, options: BindablePropertyOptions.None);
    public object? Content { get => GetValue(ContentProperty); set => SetValue(ContentProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, string?> TitleProperty = BindableProperty<DrawingTimelineEntry, string?>.Create(nameof(Title), null, options: BindablePropertyOptions.None);
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, object?> IconProperty = BindableProperty<DrawingTimelineEntry, object?>.Create(nameof(Icon), null, options: BindablePropertyOptions.None);
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, TimelineColor> ColorProperty = BindableProperty<DrawingTimelineEntry, TimelineColor>.Create(nameof(Color), TimelineColor.Primary, options: BindablePropertyOptions.None);
    public TimelineColor Color { get => GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, Brush?> IndicatorBrushProperty = BindableProperty<DrawingTimelineEntry, Brush?>.Create(nameof(IndicatorBrush), null, options: BindablePropertyOptions.None);
    public Brush? IndicatorBrush { get => GetValue(IndicatorBrushProperty); set => SetValue(IndicatorBrushProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, bool> IsLoadingProperty = BindableProperty<DrawingTimelineEntry, bool>.Create(nameof(IsLoading), false, options: BindablePropertyOptions.None);
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public static readonly BindableProperty<DrawingTimelineEntry, TimelinePlacement?> PlacementProperty = BindableProperty<DrawingTimelineEntry, TimelinePlacement?>.Create(nameof(Placement), null, options: BindablePropertyOptions.None);
    public TimelinePlacement? Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
    internal DrawingTimelineInfo Describe() => new(Content, Title, Color, Icon, IsLoading, Placement, IndicatorBrush);
    public override string ToString() => Content?.ToString() ?? string.Empty;
}
