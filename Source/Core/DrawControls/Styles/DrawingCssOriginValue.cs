using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Compiled two-dimensional transform-origin lengths.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssOriginValue(DrawingLength x, DrawingLength y) : IBindableValueDeclaration, IDrawingCssContextValue, IDrawingCssInputs
{
    IEnumerable<object> IDrawingCssInputs.CssInputs => new[]{x,y}.SelectMany(length=>length.Expression?.Inputs??[]);
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var root = x.Rem != 0 || y.Rem != 0 ? DrawingFontMetrics.RootFontSize(target, false) : 0;
        return new RelativePoint(x.WithContext(target).Resolve(target.LayoutRect.Width, target.FontSize, root), y.WithContext(target).Resolve(target.LayoutRect.Height, target.FontSize, root));
    }
    public object Evaluate(BindableObject target, BindableProperty property)
        => target is DrawingElement element && property.PropertyType == typeof(RelativePoint) && DrawingLength.IsFinite(x) && DrawingLength.IsFinite(y)
            ? new DrawingCssContextValueSource(this, element, property, x.Em != 0 || x.Rem != 0 || y.Em != 0 || y.Rem != 0,
                x.IsPercentage && x.Value != 0 || y.IsPercentage && y.Value != 0)
            : throw new ArgumentException("A transform origin requires finite lengths and a drawing RelativePoint property.");
}
