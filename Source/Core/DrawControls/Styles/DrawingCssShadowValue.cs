using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A compiled box-shadow; percentages are not CSS shadow lengths.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssShadow
{
    internal readonly DrawingLength[] Lengths;
    internal readonly Color? Color;
    internal readonly bool Inset;
    public DrawingCssShadow(DrawingLength x, DrawingLength y, DrawingLength blur, DrawingLength spread,
        Color? color = null, bool inset = false)
    {
        Lengths = new[] { x, y, blur, spread }; Color = color; Inset = inset;
        if (Lengths.Any(length => !DrawingLength.IsFinite(length) || length.IsPercentage && length.Value != 0))
            throw new ArgumentException("Shadow lengths must be finite and cannot contain percentages.");
    }
}

[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssShadowValue : IBindableValueDeclaration, IDrawingCssContextValue, IDrawingCssInputs
{
    IEnumerable<object> IDrawingCssInputs.CssInputs => _shadows.SelectMany(shadow=>shadow.Lengths).SelectMany(length=>length.Expression?.Inputs??[]);
    private readonly DrawingCssShadow[] _shadows;
    public DrawingCssShadowValue(params DrawingCssShadow[] shadows)
    {
        if (shadows is null || shadows.Any(shadow => shadow is null)) throw new ArgumentException("Invalid shadows.", nameof(shadows));
        _shadows = (DrawingCssShadow[])shadows.Clone();
    }
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var font = target.FontSize; var root = _shadows.Any(shadow => shadow.Lengths.Any(length => length.Rem != 0)) ? DrawingFontMetrics.RootFontSize(target, false) : 0;
        return new DrawingBoxShadowCollection(_shadows.Select(shadow =>
        {
            double At(int index) { var length=shadow.Lengths[index].WithContext(target);if(length.IsPercentage&&length.Value!=0)throw new ArgumentOutOfRangeException(nameof(target));return length.Resolve(0,font,root); }
            return new DrawingBoxShadow(At(0), At(1), Math.Max(0, At(2)), At(3), shadow.Color, shadow.Inset);
        }).ToArray());
    }
    public object Evaluate(BindableObject target, BindableProperty property)
        => target is DrawingElement element && property.PropertyType == typeof(DrawingBoxShadowCollection)
            ? new DrawingCssContextValueSource(this, element, property,
                _shadows.Any(shadow => shadow.Lengths.Any(length => length.Em != 0 || length.Rem != 0)), false)
            : throw new ArgumentException("A shadow needs a drawing box-shadow property.");
}
