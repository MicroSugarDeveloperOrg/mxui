using System.Globalization;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

/// <summary>Typed, bounded CSS slots. Unsupported values decline the layout rather than changing renderer.</summary>
internal static class DomTemplateLayoutBindings
{
    private static bool PaintOnlyCss(string key) => key is "color" or "backgroundColor" or "borderColor" or "borderRadius" or "opacity";
    internal static bool CanUpdatePaintOnly(string oldText, string text,
        IReadOnlyDictionary<string, string> previous, IReadOnlyDictionary<string, string> next)
    {
        if (oldText != text) return false;
        var previousGeometry = 0;
        foreach (var pair in previous)
            if (!PaintOnlyCss(pair.Key))
            {
                previousGeometry++;
                if (!next.TryGetValue(pair.Key, out var value) || value != pair.Value) return false;
            }
        var nextGeometry = 0;
        foreach (var key in next.Keys) if (!PaintOnlyCss(key)) nextGeometry++;
        return previousGeometry == nextGeometry;
    }
    private static readonly Dictionary<BindableProperty, string> Dimensions = new()
    {
        [DrawingElement.WidthProperty] = "width", [DrawingElement.HeightProperty] = "height",
        [DrawingElement.MinWidthProperty] = "minWidth", [DrawingElement.MinHeightProperty] = "minHeight",
        [DrawingElement.MaxWidthProperty] = "maxWidth", [DrawingElement.MaxHeightProperty] = "maxHeight"
    };
    private static readonly Dictionary<BindableProperty, string> Numbers = new()
    {
        [DrawingElement.FontSizeProperty] = "fontSize", [DrawingElement.OpacityProperty] = "opacity",
        [DrawingStack.SpacingProperty] = "gap", [DrawingGrid.RowSpacingProperty] = "rowGap",
        [DrawingGrid.ColumnSpacingProperty] = "columnGap"
    };
    internal static bool Supports(BindableProperty property) => Dimensions.ContainsKey(property) || Numbers.ContainsKey(property) ||
        property == DrawingTextBlock.TextProperty || property == DrawingElement.IsVisibleProperty ||
        property == DrawingElement.BackgroundProperty || property == DrawingElement.BorderBrushProperty ||
        property == DrawingTextBlock.ForegroundProperty || property == DrawingElement.CornerRadiusProperty || property == DrawingElement.MarginProperty ||
        property == DrawingContentPresenter.PaddingProperty || property == DrawingGrid.RowProperty ||
        property == DrawingGrid.ColumnProperty || property == DrawingGrid.RowSpanProperty || property == DrawingGrid.ColumnSpanProperty;

    internal static bool Apply(BindableProperty property, object? value, IDictionary<string, string> style,
        ref string text, string visibleDisplay, bool gridChild)
    {
        if (property == DrawingTextBlock.TextProperty)
        { if (value is not (null or string)) return false; text = (string?)value ?? ""; return true; }
        if (property == DrawingElement.IsVisibleProperty)
        { if (value is not bool visible) return false; style["display"] = visible ? visibleDisplay : "none"; return true; }
        if (Dimensions.TryGetValue(property, out var dimension))
        {
            if (value is not double size || size < 0) return false;
            var maximum = property == DrawingElement.MaxWidthProperty || property == DrawingElement.MaxHeightProperty;
            var exact = property == DrawingElement.WidthProperty || property == DrawingElement.HeightProperty;
            var unspecified = maximum ? double.IsPositiveInfinity(size) : exact ? double.IsNaN(size) : size == 0;
            if (unspecified) style.Remove(dimension);
            else if (double.IsFinite(size)) style[dimension] = Px(size);
            else return false;
            return true;
        }
        if (Numbers.TryGetValue(property, out var number))
        {
            if (value is not double scalar || !double.IsFinite(scalar) || scalar < 0 ||
                property == DrawingElement.OpacityProperty && scalar > 1 || property == DrawingElement.FontSizeProperty && scalar <= 0) return false;
            style[number] = property == DrawingElement.OpacityProperty ? Number(scalar) : Px(scalar); return true;
        }
        if (property == DrawingElement.CornerRadiusProperty)
        {
            if (value is not CornerRadius radius) return false;
            var values = new[] { radius.TopLeft, radius.TopRight, radius.BottomRight, radius.BottomLeft,
                radius.TopLeftY, radius.TopRightY, radius.BottomRightY, radius.BottomLeftY };
            if (values.Any(part => !Finite(part) || part < 0)) return false;
            style["borderRadius"] = $"{Px(values[0])} {Px(values[1])} {Px(values[2])} {Px(values[3])} / {Px(values[4])} {Px(values[5])} {Px(values[6])} {Px(values[7])}";
            return true;
        }
        if (property == DrawingElement.MarginProperty || property == DrawingContentPresenter.PaddingProperty || property == DrawingElement.BorderThicknessProperty)
        {
            if (value is not Thickness sides || !Finite(sides.Top) || !Finite(sides.Right) || !Finite(sides.Bottom) || !Finite(sides.Left)) return false;
            var nonNegative = property == DrawingContentPresenter.PaddingProperty || property == DrawingElement.BorderThicknessProperty;
            if (nonNegative && (sides.Top < 0 || sides.Right < 0 || sides.Bottom < 0 || sides.Left < 0)) return false;
            var styleKey = property == DrawingContentPresenter.PaddingProperty ? "padding" : property == DrawingElement.BorderThicknessProperty ? "borderWidth" : "margin";
            style[styleKey] = $"{Px(sides.Top)} {Px(sides.Right)} {Px(sides.Bottom)} {Px(sides.Left)}"; return true;
        }
        if (property == DrawingElement.BackgroundProperty || property == DrawingElement.BorderBrushProperty || property == DrawingTextBlock.ForegroundProperty)
        {
            if (value is not (null or SolidColorBrush)) return false;
            style[property == DrawingElement.BackgroundProperty ? "backgroundColor" : property == DrawingElement.BorderBrushProperty ? "borderColor" : "color"] =
                value is SolidColorBrush { Color: var c } ? $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}" : "transparent";
            return true;
        }
        var row = property == DrawingGrid.RowProperty || property == DrawingGrid.RowSpanProperty;
        var span = property == DrawingGrid.RowSpanProperty || property == DrawingGrid.ColumnSpanProperty;
        if (row || property == DrawingGrid.ColumnProperty || property == DrawingGrid.ColumnSpanProperty)
        {
            if (value is not int index || index < (span ? 1 : 0) || index > 4095) return false;
            if (gridChild) style[(row ? "gridRow" : "gridColumn") + (span ? "End" : "Start")] = span ? "span " + Number(index) : Number(index + 1);
            return true;
        }
        return false;
    }
    private static bool Finite(double value) => double.IsFinite(value);
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string Px(double value) => Number(value) + "px";
}
