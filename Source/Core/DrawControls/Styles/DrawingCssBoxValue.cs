using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Four compiled lengths in the public constructor's order, with live font units.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBoxValue : IBindableValueDeclaration, IBindableValuePropertyMapper, IDrawingCssContextValue, IDrawingCssInputs
{
    private readonly DrawingLength[] _lengths;
    public bool IsCornerRadius { get; }
    IEnumerable<object> IDrawingCssInputs.CssInputs=>_lengths.SelectMany(length=>length.Expression?.Inputs??[]);
    public DrawingCssBoxValue(bool isCornerRadius, params DrawingLength[] lengths)
    {
        if (lengths is null || lengths.Length != 4 && !(isCornerRadius && lengths.Length == 8) || lengths.Any(length => !DrawingLength.IsFinite(length)))
            throw new ArgumentException("Boxes need four components; elliptical corners need eight.", nameof(lengths));
        _lengths = (DrawingLength[])lengths.Clone(); IsCornerRadius = isCornerRadius;
    }
    public BindableProperty MapProperty(BindableObject target, BindableProperty requestedProperty)
    {
        if (IsCornerRadius) return requestedProperty;
        var hasPercentage = _lengths.Any(length => length.IsPercentage && length.Value != 0);
        if (hasPercentage && requestedProperty != DrawingElement.MarginProperty &&
            !(requestedProperty.Name == "Padding" && requestedProperty.PropertyType == typeof(Thickness)))
            throw new ArgumentException("Percentages are supported for Margin and Padding.");
        return hasPercentage || _lengths.Any(length => length.Expression is not null)
            ? DrawingElement.BoxLengthProperty(requestedProperty) ?? requestedProperty : requestedProperty;
    }
    public object Evaluate(BindableObject target, BindableProperty property)
    {
        if (target is not DrawingElement element || property.PropertyType != (IsCornerRadius ? typeof(CornerRadius) : typeof(Thickness)) && property.PropertyType != typeof(DrawingCssBoxLengths))
            throw new ArgumentException("Box length factory requires its matching drawing property.");
        return new Stream(this, element, property);
    }
    public object Resolve(DrawingElement target, BindableProperty property)
    {
        var root = DrawingFontMetrics.RootFontSize(target, false);
        var x = IsCornerRadius ? target.LayoutRect.Width : target.CssMotionLengthBasis(DrawingElement.WidthProperty);
        if (double.IsInfinity(x) || double.IsNaN(x)) x = 0;
        var numbers = _lengths.Select((length, index) => length.WithContext(target).Resolve(IsCornerRadius && index >= 4 ? target.LayoutRect.Height : x, target.FontSize, root)).ToArray();
        if (IsCornerRadius && numbers.Length == 4 && _lengths.Any(length => length.IsPercentage && length.Value != 0 || length.Expression is not null))
            numbers = numbers.Concat(_lengths.Select(length => length.WithContext(target).Resolve(target.LayoutRect.Height, target.FontSize, root))).ToArray();
        if (numbers.Any(number => double.IsNaN(number) || double.IsInfinity(number))) throw new ArgumentOutOfRangeException(nameof(target));
        if (IsCornerRadius || property.Name is "Padding" or "BorderThickness")
            for (var i = 0; i < numbers.Length; i++) numbers[i] = Math.Max(0, numbers[i]);
        if (!IsCornerRadius) return new Thickness(numbers[0], numbers[1], numbers[2], numbers[3]);
        return numbers.Length == 8 ? new CornerRadius(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6], numbers[7]) : new CornerRadius(numbers[0], numbers[1], numbers[2], numbers[3]);
    }
    private sealed class Stream(DrawingCssBoxValue value, DrawingElement target, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            void Refresh()
            {
                if (target.IsDisposed) return;
                var root = DrawingFontMetrics.RootFontSize(target, false);
                if (property.PropertyType == typeof(DrawingCssBoxLengths))
                { try{publish(true, new DrawingCssBoxLengths(value._lengths.Select(length=>length.WithContext(target)).ToArray()));}catch(ArgumentOutOfRangeException){publish(false,null);}return; }
                double[] components;try{components = value._lengths.Select((length, i) => length.WithContext(target).Resolve(value.IsCornerRadius ? i < 4 ? target.LayoutRect.Width : target.LayoutRect.Height : 0, target.FontSize, root)).ToArray();}catch(ArgumentOutOfRangeException){publish(false,null);return;}
                // A radius without slash uses the same percentages independently on each axis.
                if (value.IsCornerRadius && components.Length == 4 && value._lengths.Any(length => length.IsPercentage && length.Value != 0 || length.Expression is not null))
                    components = components.Concat(value._lengths.Select(length => Math.Max(0, length.WithContext(target).Resolve(target.LayoutRect.Height, target.FontSize, root)))).ToArray();
                if (components.Any(number => double.IsNaN(number) || double.IsInfinity(number))) { publish(false, null); return; }
                if (value.IsCornerRadius || property.Name is "Padding" or "BorderThickness")
                    for (var index = 0; index < components.Length; index++) components[index] = Math.Max(0, components[index]);
                object result = value.IsCornerRadius
                    ? components.Length == 8 ? new CornerRadius(components[0], components[1], components[2], components[3], components[4], components[5], components[6], components[7]) : new CornerRadius(components[0], components[1], components[2], components[3])
                    : new Thickness(components[0], components[1], components[2], components[3]);
                var valid = property.GetEffectiveMetadata(target.GetType()).ValidateValue?.Invoke(target, result) != false;
                publish(valid, valid ? result : null);
            }
            var fonts = new DrawingFontMetrics(target, false, Refresh,value._lengths.Any(length=>length.Expression is not null));
            if (!value.IsCornerRadius || !value._lengths.Any(length => length.IsPercentage && length.Value != 0 || length.Expression is not null)) return fonts;
            EventHandler changed = (_, _) => Refresh();
            target.SizeChanged += changed;
            return new Lease(() => { target.SizeChanged -= changed; fonts.Dispose(); });
        }
    }
    private sealed class Lease(Action release) : IDisposable { private Action? _release = release; public void Dispose() { var action = _release; _release = null; action?.Invoke(); } }
}
