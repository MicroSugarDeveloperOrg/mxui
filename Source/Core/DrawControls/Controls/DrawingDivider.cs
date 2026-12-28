using MicroSugar.Mxui.Data;
namespace MicroSugar.Mxui.DrawControls;
/// <summary>Lookless divider. Templates own all line ink, typography and spacing presets.</summary>
public class DrawingDivider : DrawingContentControl, IDrawingDivider
{
    public static readonly BindableProperty<DrawingDivider, Orientation> OrientationProperty = BindableProperty<DrawingDivider, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, validateValue: static (_, value) => value is Orientation.Horizontal or Orientation.Vertical, propertyChanged: static (control, _, _) => control.UpdateTitle(), options: BindablePropertyOptions.AffectsMeasure);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<DrawingDivider, DividerVariant> VariantProperty = BindableProperty<DrawingDivider, DividerVariant>.Create(nameof(Variant), DividerVariant.Solid, validateValue: static (_, value) => value >= DividerVariant.Solid && value <= DividerVariant.Dotted, options: BindablePropertyOptions.AffectsRender);
    public DividerVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public static readonly BindableProperty<DrawingDivider, DividerTitlePlacement> TitlePlacementProperty = BindableProperty<DrawingDivider, DividerTitlePlacement>.Create(nameof(TitlePlacement), DividerTitlePlacement.Center, validateValue: static (_, value) => value >= DividerTitlePlacement.Start && value <= DividerTitlePlacement.End, options: BindablePropertyOptions.AffectsArrange);
    public DividerTitlePlacement TitlePlacement { get => GetValue(TitlePlacementProperty); set => SetValue(TitlePlacementProperty, value); }
    public static readonly BindableProperty<DrawingDivider, double?> TitleMarginProperty = BindableProperty<DrawingDivider, double?>.Create(nameof(TitleMargin), null, validateValue: static (_, value) => value is null || value >= 0 && !double.IsInfinity(value.Value), options: BindablePropertyOptions.AffectsArrange);
    public double? TitleMargin { get => GetValue(TitleMarginProperty); set => SetValue(TitleMarginProperty, value); }
    public static readonly BindableProperty<DrawingDivider, bool> IsPlainProperty = BindableProperty<DrawingDivider, bool>.Create(nameof(IsPlain), false, options: BindablePropertyOptions.AffectsMeasure);
    public bool IsPlain { get => GetValue(IsPlainProperty); set => SetValue(IsPlainProperty, value); }
    public static readonly BindableProperty<DrawingDivider, DrawingSpacingSize> SizeProperty = BindableProperty<DrawingDivider, DrawingSpacingSize>.Create(nameof(Size), DrawingSpacingSize.Large, validateValue: static (_, value) => value >= DrawingSpacingSize.Small && value <= DrawingSpacingSize.Large, options: BindablePropertyOptions.AffectsMeasure);
    public DrawingSpacingSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    private static readonly BindablePropertyKey<DrawingDivider, bool> HasTitleKey = BindableProperty<DrawingDivider, bool>.CreateReadOnly(nameof(HasTitle), false, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingDivider, bool> HasTitleProperty = HasTitleKey.BindableProperty;
    public bool HasTitle => GetValue(HasTitleProperty);
    private void UpdateTitle()
    {
        var value = Orientation == Orientation.Horizontal && (ContentTemplate is not null || Content is not null && Content is not "");
        if (HasTitle != value) SetValue(HasTitleKey, value);
    }
    protected override void OnContentChanged(object? oldContent, object? newContent) { base.OnContentChanged(oldContent, newContent); UpdateTitle(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == ContentTemplateProperty) UpdateTitle(); }
}
