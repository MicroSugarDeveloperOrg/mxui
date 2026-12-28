using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Lookless ribbon annotation of borrowed content. Start/end follow inherited flow direction.</summary>
public class DrawingBadgeRibbon : DrawingContentControl, IDrawingBadgeRibbon
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingBadgeRibbon);
    public override Type? ChildClipStateOwner => typeof(DrawingBadgeRibbon);
    public static readonly BindableProperty<DrawingBadgeRibbon, string?> TextProperty =
        BindableProperty<DrawingBadgeRibbon, string?>.Create(nameof(Text), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingBadgeRibbon, BadgeRibbonPlacement> PlacementProperty =
        BindableProperty<DrawingBadgeRibbon, BadgeRibbonPlacement>.Create(nameof(Placement), BadgeRibbonPlacement.End,
            validateValue: static (_, value) => value is BadgeRibbonPlacement.Start or BadgeRibbonPlacement.End,
            options: BindablePropertyOptions.AffectsArrange);
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public BadgeRibbonPlacement Placement { get => GetValue(PlacementProperty); set => SetValue(PlacementProperty, value); }
}
