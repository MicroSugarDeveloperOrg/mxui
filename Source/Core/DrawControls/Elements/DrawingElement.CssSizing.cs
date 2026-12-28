using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    private static BindableProperty<DrawingElement, DrawingLength?> LengthProperty(string name) =>
        BindableProperty<DrawingElement, DrawingLength?>.Create(name, null,
            propertyChanged: static (element, _, _) => element.RefreshConstraintLengths(), options: BindablePropertyOptions.AffectsMeasure);
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> WidthLengthProperty = LengthProperty(nameof(WidthLength));
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> HeightLengthProperty = LengthProperty(nameof(HeightLength));
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> MinWidthLengthProperty = LengthProperty(nameof(MinWidthLength));
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> MinHeightLengthProperty = LengthProperty(nameof(MinHeightLength));
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> MaxWidthLengthProperty = LengthProperty(nameof(MaxWidthLength));
    internal static readonly BindableProperty<DrawingElement, DrawingLength?> MaxHeightLengthProperty = LengthProperty(nameof(MaxHeightLength));
    internal DrawingLength? WidthLength { get => GetValue(WidthLengthProperty); set => SetValue(WidthLengthProperty, value); }
    internal DrawingLength? HeightLength { get => GetValue(HeightLengthProperty); set => SetValue(HeightLengthProperty, value); }
    internal DrawingLength? MinWidthLength { get => GetValue(MinWidthLengthProperty); set => SetValue(MinWidthLengthProperty, value); }
    internal DrawingLength? MinHeightLength { get => GetValue(MinHeightLengthProperty); set => SetValue(MinHeightLengthProperty, value); }
    internal DrawingLength? MaxWidthLength { get => GetValue(MaxWidthLengthProperty); set => SetValue(MaxWidthLengthProperty, value); }
    internal DrawingLength? MaxHeightLength { get => GetValue(MaxHeightLengthProperty); set => SetValue(MaxHeightLengthProperty, value); }
    private bool _hasConstraintLengths;
    private Size _cssContainingBasis;
    private bool _hasCssContainingBasis;
    private bool _cssBasisFromMeasure;
    private DrawingFontMetrics? _constraintFonts;
    private void RefreshConstraintLengths()
    {
        _hasConstraintLengths = WidthLength is not null || HeightLength is not null || MinWidthLength is not null || MinHeightLength is not null || MaxWidthLength is not null || MaxHeightLength is not null;
        // CSS factories already fold/observe fonts. Direct typed declarations
        // may also contain em/rem and must observe root changes while retained.
        var needsFonts = NeedsFonts(WidthLength) || NeedsFonts(HeightLength) || NeedsFonts(MinWidthLength) ||
            NeedsFonts(MinHeightLength) || NeedsFonts(MaxWidthLength) || NeedsFonts(MaxHeightLength);
        if (needsFonts && _constraintFonts is null) _constraintFonts = new(this, false, InvalidateMeasure);
        else if (!needsFonts) { _constraintFonts?.Dispose(); _constraintFonts = null; }
        if (!_hasConstraintLengths) { _hasCssContainingBasis = false; _cssBasisFromMeasure = false; }
    }
    private static bool NeedsFonts(DrawingLength? length) => length is { } value && (value.Em != 0 || value.Rem != 0);
    private bool AcceptCssConstraint(Size constraint)
    {
        if (!_hasConstraintLengths || _arranging && _hasCssContainingBasis && _cssBasisFromMeasure) return false;
        if (!_arranging) _cssBasisFromMeasure = true;
        var changed = !_hasCssContainingBasis || _cssContainingBasis != constraint;
        _cssContainingBasis = constraint; _hasCssContainingBasis = true; return changed;
    }
    internal static BindableProperty? ConstraintProperty(BindableProperty property) =>
        property == WidthProperty ? WidthLengthProperty : property == HeightProperty ? HeightLengthProperty :
        property == MinWidthProperty ? MinWidthLengthProperty : property == MinHeightProperty ? MinHeightLengthProperty :
        property == MaxWidthProperty ? MaxWidthLengthProperty : property == MaxHeightProperty ? MaxHeightLengthProperty : null;
    private double LayoutRequest(BindableProperty absolute, BindableProperty<DrawingElement, DrawingLength?> relative, bool horizontal)
        => _hasConstraintLengths && (_measuring || _arranging) && _hasCssContainingBasis
            ? UsedLength(absolute, relative, horizontal ? _cssContainingBasis.Width : _cssContainingBasis.Height) ?? UnspecifiedLayoutLength(absolute)
            : (double)GetValue(absolute)!;
    private static double UnspecifiedLayoutLength(BindableProperty property) =>
        property == WidthProperty || property == HeightProperty ? double.NaN :
        property == MaxWidthProperty || property == MaxHeightProperty ? double.PositiveInfinity : 0;
    private double? UsedLength(BindableProperty absolute, BindableProperty<DrawingElement, DrawingLength?> relative, double basis)
    {
        if (_hasConstraintLengths && GetValue(relative) is { } length && GetValuePrecedence(relative).CompareTo(GetValuePrecedence(absolute)) > 0)
        {
            if (length.IsPercentage && length.Value != 0 && double.IsInfinity(basis)) return null;
            var result = length.Resolve(basis, FontSize, length.Rem != 0 ? DrawingFontMetrics.RootFontSize(this, false) : 0);
            return double.IsNaN(result) || double.IsInfinity(result) ? null : Math.Max(0, result);
        }
        var value = (double)GetValue(absolute)!;
        return IsExplicitLayoutLength(value) ? value : null;
    }
    private (double? Width, double? Height, double MinW, double MinH, double? MaxW, double? MaxH) UsedLengths(Size basis) => (
        UsedLength(WidthProperty, WidthLengthProperty, basis.Width), UsedLength(HeightProperty, HeightLengthProperty, basis.Height),
        UsedLength(MinWidthProperty, MinWidthLengthProperty, basis.Width) ?? 0, UsedLength(MinHeightProperty, MinHeightLengthProperty, basis.Height) ?? 0,
        UsedLength(MaxWidthProperty, MaxWidthLengthProperty, basis.Width), UsedLength(MaxHeightProperty, MaxHeightLengthProperty, basis.Height));
    private static double LimitLength(double value, double minimum, double? maximum) => Math.Max(minimum, maximum is { } max ? Math.Min(value, max) : value);
    private Size MeasureConstraintLengths(Size constraint, Size inner)
    {
        var used = UsedLengths(_cssContainingBasis);
        return new(Math.Min(inner.Width, LimitLength(used.Width ?? inner.Width, used.MinW, used.MaxW)),
            Math.Min(inner.Height, LimitLength(used.Height ?? inner.Height, used.MinH, used.MaxH)));
    }
    private Size DesiredConstraintLengths(Size constraint, Size inner, Size content)
    {
        var used = UsedLengths(_cssContainingBasis);
        return new(Math.Max(0, LimitLength(Math.Min(inner.Width, used.Width ?? content.Width), used.MinW, used.MaxW) + Margin.Horizontal),
            Math.Max(0, LimitLength(Math.Min(inner.Height, used.Height ?? content.Height), used.MinH, used.MaxH) + Margin.Vertical));
    }
    private (double Width, double Height) ArrangeConstraintLengths(Rect slot)
    {
        // An unbounded measure is intrinsic: do not feed the resulting auto size
        // back into its own percentage. Finite parent constraints resolve afresh.
        var used = UsedLengths(_cssContainingBasis);
        var width = used.Width is { } w ? Math.Min(slot.Width, w) : HorizontalAlignment == HorizontalAlignment.Stretch ? slot.Width : Math.Min(slot.Width, DesiredSize.Width - Margin.Horizontal);
        var height = used.Height is { } h ? Math.Min(slot.Height, h) : VerticalAlignment == VerticalAlignment.Stretch ? slot.Height : Math.Min(slot.Height, DesiredSize.Height - Margin.Vertical);
        return (LimitLength(Math.Max(0, width), used.MinW, used.MaxW), LimitLength(Math.Max(0, height), used.MinH, used.MaxH));
    }
}
