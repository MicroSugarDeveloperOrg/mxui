using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>One independently cascading CSS background component.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBackgroundPart(object? input, bool image, bool shorthand = true) : IBindableValueFactory
{
    internal object? Input => input;
    internal bool IsImage => image;
    internal bool IsShorthand => shorthand;
    internal bool TryResolve(IReadOnlyDictionary<string, object> variables, DrawingElement target, out DrawingCssBackgroundPart? result)
    {
        var value = input;
        for (var depth = 0; depth < 32; depth++)
        {
            if (value is DrawingStyleVariableReference variable)
            { if (!DrawingStyleSheet.TryResolveVariable(variable, variables, target, out value)) { result = null; return false; } continue; }
            if (value is DrawingStyleResourceReference resource)
            { if (!target.TryFindResource(resource.Key, target.ActualThemeVariant, out value)) { result = null; return false; } value=resource.ConvertValue(value);continue; }
            if (value is DrawingCssPaint paint)
            {
                if (!paint.TryResolve(variables, target, out var resolved)) { result = null; return false; }
                if (!shorthand && image == resolved!.IsColorExpression) { result = null; return false; }
                value = shorthand ? resolved!.BackgroundPart(image) : resolved;
                result = new(value, image, false); return true;
            }
            if (value is DrawingStyleLiteral literal) { value = literal.Value; continue; }
            result = ReferenceEquals(value, input) ? this : new(value, image, shorthand); return true;
        }
        result = null; return false;
    }
    public object Evaluate(BindableObject target, BindableProperty property)
    {
        var value = input is IBindableValueFactory factory ? factory.Evaluate(target, property) : input;
        return new Stream(value, image, shorthand, input is DrawingCssPaint paint && !paint.IsColorExpression);
    }
    private sealed class Stream(object? input, bool image, bool shorthand, bool solidImageAllowed) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        {
            void Set(bool hasValue, object? value)
            {
                if (!hasValue) { publish(false, null); return; }
                if (value is Color color) value = new SolidColorBrush(color);
                if (value is not null && value is not Brush) { publish(false, null); return; }
                if (shorthand)
                {
                    if (value is DrawingLayeredBrush layers)
                    {
                        var colorAtEnd = layers.Layers[^1] is SolidColorBrush;
                        if (!image) value = colorAtEnd ? layers.Layers[^1] : null;
                        else if (colorAtEnd)
                        { var images = layers.Layers.Take(layers.Layers.Count - 1).ToArray(); value = images.Length == 0 ? null : images.Length == 1 ? images[0] : new DrawingLayeredBrush(images); }
                    }
                    else if (image == (value is SolidColorBrush)) value = null;
                }
                if (!image && value is not null and not SolidColorBrush) { publish(false, null); return; }
                if (image && !shorthand && !solidImageAllowed && value is SolidColorBrush) { publish(false, null); return; }
                publish(true, value);
            }
            if (input is IBindableValueSource source) return source.Subscribe(Set);
            Set(true, input); return Empty.Instance;
        }
    }
    private sealed class Empty : IDisposable { internal static readonly Empty Instance = new(); public void Dispose() { } }
}

/// <summary>Combines independently resolved longhands; local Background remains stronger than CSS.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed class DrawingCssBackground : IBindableValueDeclaration
{
    private const string ImageName = "CssBackgroundImage", ColorName = "CssBackgroundColor";
    internal static readonly BindableProperty<DrawingElement, Brush?> ImageProperty =
        BindableProperty<DrawingElement, Brush?>.Create(ImageName, null);
    internal static readonly BindableProperty<DrawingElement, Brush?> ColorProperty =
        BindableProperty<DrawingElement, Brush?>.Create(ColorName, null);
    /// <summary>Build-time CSS adapter entry point for independently cascading image declarations.</summary>
    public static DrawingStyleSetter CreateImageSetter(object? value) => new(ImageProperty, value);
    /// <summary>Build-time CSS adapter entry point for independently cascading color declarations.</summary>
    public static DrawingStyleSetter CreateColorSetter(object? value) => new(ColorProperty, value);
    public static DrawingStyleSetter CreatePositionSetter(object value) => new(DrawingElement.BackgroundPositionProperty, value);
    public static DrawingStyleSetter CreateSizeSetter(object value) => new(DrawingElement.BackgroundSizeProperty, value);
    // Static compiler protocol. Background remains the sole client paint property.
    public static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>> PositionProperty = DrawingElement.BackgroundPositionProperty;
    public static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushSize>> SizeProperty = DrawingElement.BackgroundSizeProperty;
    public static readonly BindableProperty<DrawingElement, Brush?> ColorMotionProperty = ColorProperty;
    public static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>> PositionXProperty = BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>>.Create("CssBackgroundPositionX",new(new DrawingBrushPosition(default,default)));
    public static readonly BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>> PositionYProperty = BindableProperty<DrawingElement, DrawingBrushList<DrawingBrushPosition>>.Create("CssBackgroundPositionY",new(new DrawingBrushPosition(default,default)));
    public static DrawingStyleSetter CreateRepeatSetter(object value) => new(DrawingElement.BackgroundRepeatProperty, value);
    public static DrawingStyleSetter CreateOriginSetter(object value) => new(DrawingElement.BackgroundOriginProperty, value);
    public static DrawingStyleSetter CreateClipSetter(object value) => new(DrawingElement.BackgroundClipProperty, value);
    public static DrawingCssBackground Instance { get; } = new();
    private DrawingCssBackground() { }
    public object Evaluate(BindableObject target, BindableProperty property) => target is DrawingElement element
        ? new Stream(element) : throw new ArgumentException("CSS backgrounds require a drawing target.");
    private sealed class Stream(DrawingElement target) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish) => new Lease(target, publish);
    }
    private sealed class Lease : IDisposable
    {
        private readonly DrawingElement _target;
        private readonly Action<bool, object?> _publish;
        private Brush? _previous;
        private DrawingBrushOptions? _options;
        private bool _hasPrevious;
        internal Lease(DrawingElement target, Action<bool, object?> publish)
        {
            _target = target; _publish = publish; target.PropertyChanged += Changed;
            target.BindableContributorsChanged += PaddingContributorsChanged;
            target.BindablePropertySetCompleted += PaddingContributorsChanged;
            try { Refresh(); } catch { Dispose(); throw; }
        }
        private void Changed(object? sender, PropertyChangedEventArgs args)
        { if (args.PropertyName is ImageName or ColorName or
            nameof(DrawingElement.BackgroundPosition) or nameof(DrawingElement.BackgroundSize) or nameof(DrawingElement.BackgroundRepeat) or
            nameof(DrawingElement.BackgroundOrigin) or nameof(DrawingElement.BackgroundClip) or nameof(DrawingElement.BorderThickness) or "Padding" or "PaddingLength") Refresh(); }
        private void PaddingContributorsChanged(BindableProperty property)
        { if (!_target.IsPropertySetting(property) && _target.PaddingLength is not null && (property == DrawingElement.PaddingLengthProperty || property.Name == "Padding" && property.PropertyType == typeof(Thickness))) Refresh(); }
        private void Refresh()
        {
            if(_options is null||!ReferenceEquals(_options.Position,_target.BackgroundPosition)||!ReferenceEquals(_options.Size,_target.BackgroundSize)||
                !ReferenceEquals(_options.Repeat,_target.BackgroundRepeat)||!ReferenceEquals(_options.Origin,_target.BackgroundOrigin)||!ReferenceEquals(_options.Clip,_target.BackgroundClip))
                _options=new(_target.BackgroundPosition,_target.BackgroundSize,_target.BackgroundRepeat,_target.BackgroundOrigin,_target.BackgroundClip);
            var result = DrawingBrushLayout.Compose(_target, _target.GetValue(ImageProperty), _target.GetValue(ColorProperty),_options);
            if (_hasPrevious && Equals(_previous, result)) return;
            _hasPrevious = true; _previous = result; _publish(true, result);
        }
        public void Dispose() { _target.PropertyChanged -= Changed; _target.BindableContributorsChanged -= PaddingContributorsChanged; _target.BindablePropertySetCompleted -= PaddingContributorsChanged; _previous = null; }
    }
}
