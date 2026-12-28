using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    internal static readonly BindableProperty<DrawingElement, DrawingCssBoxLengths?> MarginLengthProperty = BindableProperty<DrawingElement, DrawingCssBoxLengths?>.Create(nameof(MarginLength), null, propertyChanged: static (element, _, _) => element.RefreshBoxFonts(), options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, DrawingCssBoxLengths?> PaddingLengthProperty = BindableProperty<DrawingElement, DrawingCssBoxLengths?>.Create(nameof(PaddingLength), null, propertyChanged: static (element, _, _) => { element.RefreshBoxFonts(); element.RaisePropertyChanged("Padding"); }, options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, DrawingCssBoxLengths?> BorderThicknessLengthProperty = BindableProperty<DrawingElement, DrawingCssBoxLengths?>.Create(nameof(BorderThicknessLength), null, propertyChanged: static (element, _, _) => { element.RefreshBoxFonts(); element.RaisePropertyChanged(nameof(BorderThickness)); }, options: BindablePropertyOptions.AffectsRender);
    internal DrawingCssBoxLengths? MarginLength { get => GetValue(MarginLengthProperty); set => SetValue(MarginLengthProperty, value); }
    internal DrawingCssBoxLengths? PaddingLength { get => GetValue(PaddingLengthProperty); set => SetValue(PaddingLengthProperty, value); }
    internal DrawingCssBoxLengths? BorderThicknessLength { get => GetValue(BorderThicknessLengthProperty); set => SetValue(BorderThicknessLengthProperty, value); }
    private Size _cssBoxBasis;
    internal event Action? CssMotionBasisChanged;
    internal double CssMotionLengthBasis(BindableProperty property) =>
        property == HeightProperty || property == MinHeightProperty || property == MaxHeightProperty ? _cssBoxBasis.Height : _cssBoxBasis.Width;
    private BindableProperty? CssMotionRelativeProperty(BindableProperty property)
    {
        var relative = BoxLengthProperty(property) ?? ConstraintProperty(property);
        return relative is not null && GetValueWithoutAnimation(relative) is not null &&
            GetValuePrecedence(relative, false).CompareTo(GetValuePrecedence(property, false)) > 0 ? relative : null;
    }
    internal ValueSource CssMotionValueSource(BindableProperty property)
        => GetValueSourceWithoutAnimation(CssMotionRelativeProperty(property) ?? property);
    internal object? CssMotionBaseValue(BindableProperty property)
    {
        var relative = CssMotionRelativeProperty(property);
        if (property.GetEffectiveMetadata(GetType()).CoerceValue is null && GetValueFactoryWithoutAnimation(relative ?? property) is IDrawingCssContextValue expression)
            return expression;
        if (relative is not null)
        {
            var value = GetValueWithoutAnimation(relative);
            var root = DrawingFontMetrics.RootFontSize(this, false);
            if (value is DrawingCssBoxLengths box) return box.Resolve(_cssBoxBasis.Width, FontSize, root, property != MarginProperty);
            if (value is DrawingLength length) return length.Resolve(CssMotionLengthBasis(property), FontSize, root);
        }
        return GetValueWithoutAnimation(property);
    }
    private bool _hasMarginLength, _hasPaddingLength, _hasBorderThicknessLength;
    private DrawingFontMetrics? _boxFonts;
    private void RefreshBoxFonts()
    {
        _hasMarginLength = MarginLength is not null;
        _hasPaddingLength = PaddingLength is not null;
        _hasBorderThicknessLength = BorderThicknessLength is not null;
        var needsFonts = MarginLength?.HasFontUnits == true || PaddingLength?.HasFontUnits == true || BorderThicknessLength?.HasFontUnits == true;
        if (needsFonts && _boxFonts is null) _boxFonts = new(this, false, BoxFontsChanged);
        else if (!needsFonts) { _boxFonts?.Dispose(); _boxFonts = null; }
    }
    private void BoxFontsChanged()
    {
        InvalidateMeasure();
        if (PaddingLength?.HasFontUnits == true) RaisePropertyChanged("Padding");
        if (BorderThicknessLength?.HasFontUnits == true) { RaisePropertyChanged(nameof(BorderThickness)); InvalidateVisual(); }
    }
    private void AcceptCssBoxBasis(Size constraint)
    {
        if (_cssBoxBasis == constraint) return;
        _cssBoxBasis = constraint;
        CssMotionBasisChanged?.Invoke();
        if (PaddingLength is not null) RaisePropertyChanged("Padding");
        if (BorderThicknessLength is not null) RaisePropertyChanged(nameof(BorderThickness));
    }
    internal object? ReadPresentationValue(BindableProperty property) => typeof(MicroSugar.Mxui.Media.Brush).IsAssignableFrom(property.PropertyType) ? ResolveBrushPresentation((MicroSugar.Mxui.Media.Brush?)GetValue(property)) :
        property == MarginProperty || property == BorderThicknessProperty || property.Name == "Padding" && property.PropertyType == typeof(Thickness) ? UsedBox(property) : GetValue(property);
    internal static BindableProperty? BoxLengthProperty(BindableProperty property) =>
        property == MarginProperty ? MarginLengthProperty :
        property == BorderThicknessProperty ? BorderThicknessLengthProperty :
        property.Name == "Padding" && property.PropertyType == typeof(Thickness) ? PaddingLengthProperty : null;
    protected Thickness UsedBox(BindableProperty<DrawingElement, Thickness> absolute) => UsedBox((BindableProperty)absolute);
    protected Thickness UsedBox(BindableProperty absolute)
    {
        if (absolute == MarginProperty && !_hasMarginLength) return _margin;
        if (absolute == BorderThicknessProperty && !_hasBorderThicknessLength) return _borderThickness;
        var relative = BoxLengthProperty(absolute);
        if (relative is not null &&
            (relative != PaddingLengthProperty || _hasPaddingLength) &&
            GetValue(relative) is DrawingCssBoxLengths lengths && GetValuePrecedence(relative).CompareTo(GetValuePrecedence(absolute)) > 0)
            return lengths.Resolve(_cssBoxBasis.Width, FontSize, DrawingFontMetrics.RootFontSize(this, false), absolute != MarginProperty);
        return (Thickness)GetValue(absolute)!;
    }
}
