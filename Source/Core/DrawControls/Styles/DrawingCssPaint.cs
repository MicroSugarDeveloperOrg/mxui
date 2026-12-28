using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A statically compiled color stop; null position participates in CSS stop fix-up.</summary>
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed record DrawingCssGradientStop(object Color, DrawingLength? Position = null);
[System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
public sealed record DrawingCssGradientHint(int AfterStop, DrawingLength Position);

/// <summary>Typed CSS paint expression. Geometry resolves automatically on resize; no runtime CSS parsing.</summary>
public sealed partial class DrawingCssPaint : IBindableValueFactory
{
    private enum PaintKind { Color, Linear, Radial, Conic, Layers }
    private readonly DrawingCssPaint[]? _layers;
    private readonly bool _repeating;
    private readonly DrawingCssGradientHint[] _hints;
    private readonly PaintKind _kind;
    private readonly object[] _colors;
    private readonly DrawingLength?[] _positions;
    private readonly double _angle;
    private readonly int _cornerX, _cornerY;
    private readonly string _shape, _extent;
    private readonly DrawingLength _x, _y;
    private readonly DrawingLength? _radiusX, _radiusY;
    private readonly ColorInterpolationSpace _space;
    private readonly HueInterpolationMethod _hue;
    private readonly double? _firstWeight, _secondWeight;
    private readonly bool _brush;
    internal IEnumerable<object> Inputs => _colors.Concat(_layers is null ? _positions.Select(value=>value??default).Concat(_hints.Select(hint=>hint.Position)).Concat(new[]{_x,_y,_radiusX??default,_radiusY??default}).SelectMany(length=>length.Expression?.Inputs??[]) : _layers.SelectMany(layer=>layer.Inputs));

    private DrawingCssPaint(PaintKind kind, object[] colors, DrawingLength?[] positions,
        double angle = 180, int cornerX = 0, int cornerY = 0, string shape = "ellipse", string extent = "farthest-corner",
        DrawingLength? x = null, DrawingLength? y = null, DrawingLength? radiusX = null, DrawingLength? radiusY = null,
        ColorInterpolationSpace space = ColorInterpolationSpace.Srgb, double? firstWeight = null, double? secondWeight = null, bool brush = true,
        bool repeating = false, DrawingCssGradientHint[]? hints = null, HueInterpolationMethod hue = HueInterpolationMethod.Shorter)
    {
        if (colors.Length < 2 || colors.Length > (kind == PaintKind.Layers ? 4096 : 256) || colors.Any(value => value is null)) throw new ArgumentException("CSS paints need 2–256 color inputs per layer.");
        _kind = kind; _colors = colors; _positions = positions; _angle = angle; _cornerX = cornerX; _cornerY = cornerY;
        _shape = shape; _extent = extent; _x = x ?? new(.5, true); _y = y ?? new(.5, true); _radiusX = radiusX; _radiusY = radiusY;
        _space = space; _hue = hue; _firstWeight = firstWeight; _secondWeight = secondWeight; _brush = brush;
        if ((uint)space > (uint)ColorInterpolationSpace.XyzD65 || (uint)hue > (uint)HueInterpolationMethod.Decreasing) throw new ArgumentOutOfRangeException(nameof(space));
        if (hue != HueInterpolationMethod.Shorter && space is not (ColorInterpolationSpace.Hsl or ColorInterpolationSpace.Hwb or ColorInterpolationSpace.Lch or ColorInterpolationSpace.Oklch))
            throw new ArgumentException("Hue interpolation needs a polar space.", nameof(hue));
        _repeating = repeating; _hints = hints ?? [];
        if (_hints.Any(hint => hint.AfterStop < 0 || hint.AfterStop >= colors.Length - 1 || !ValidLength(hint.Position)) ||
            _hints.Select(hint => hint.AfterStop).Distinct().Count() != _hints.Length) throw new ArgumentException("One transition hint may separate each pair of stops.");
        if (!Finite(angle) || positions.Any(position => position is { } p && !ValidLength(p)) ||
            !ValidLength(_x) || !ValidLength(_y) || radiusX is { } rx && !ValidLength(rx) ||
            radiusY is { } ry && !ValidLength(ry)) throw new ArgumentOutOfRangeException(nameof(positions));
    }
    private static bool ValidLength(DrawingLength value) => Finite(value.Value) && Finite(value.Offset) && Finite(value.Em) && Finite(value.Rem);

    public static DrawingCssPaint Linear(double angle, int cornerX, int cornerY, params DrawingCssGradientStop[] stops)
        => new(PaintKind.Linear, stops.Select(stop => stop.Color).ToArray(), stops.Select(stop => stop.Position).ToArray(), angle, cornerX, cornerY);

    public static DrawingCssPaint Radial(string shape, string extent, DrawingLength x, DrawingLength y,
        DrawingLength? radiusX, DrawingLength? radiusY, params DrawingCssGradientStop[] stops)
    {
        if (shape is not ("circle" or "ellipse") || extent is not ("closest-side" or "farthest-side" or "closest-corner" or "farthest-corner" or "explicit"))
            throw new ArgumentException("Invalid CSS radial geometry.");
        return new(PaintKind.Radial, stops.Select(stop => stop.Color).ToArray(), stops.Select(stop => stop.Position).ToArray(),
            shape: shape, extent: extent, x: x, y: y, radiusX: radiusX, radiusY: radiusY);
    }

    public static DrawingCssPaint Mix(object first, object second, double? firstWeight, double? secondWeight,
        ColorInterpolationSpace space, bool brush)
        => new(PaintKind.Color, [first, second], [], space: space, firstWeight: firstWeight, secondWeight: secondWeight, brush: brush);
    public static DrawingCssPaint Mix(object first, object second, double? firstWeight, double? secondWeight,
        ColorInterpolationSpace space, bool brush, HueInterpolationMethod hue)
        => new(PaintKind.Color, [first, second], [], space: space, firstWeight: firstWeight, secondWeight: secondWeight, brush: brush, hue: hue);
    public static DrawingCssPaint Solid(object color) => Mix(color, color, null, null, ColorInterpolationSpace.Srgb, true);
    internal bool IsColorExpression => _kind == PaintKind.Color;
    internal DrawingCssPaint? BackgroundPart(bool image)
    {
        if (_layers is null) return image == (_kind != PaintKind.Color) ? this : null;
        var lastIsColor = _layers[^1]._kind == PaintKind.Color;
        if (!image) return lastIsColor ? _layers[^1] : null;
        if (!lastIsColor) return this;
        var images = _layers.Take(_layers.Length - 1).ToArray();
        return images.Length == 0 ? null : images.Length == 1 ? images[0] : Layers(images);
    }
    /// <summary>CSS order: the first image is closest to the viewer. Inputs are immutable.</summary>
    public static DrawingCssPaint Layers(params DrawingCssPaint[] layers) => new(layers);
    private DrawingCssPaint(DrawingCssPaint[] layers)
        : this(PaintKind.Layers, Flatten(layers), []) => _layers = (DrawingCssPaint[])layers.Clone();
    private static object[] Flatten(DrawingCssPaint[] layers)
    {
        if (layers is null || layers.Length is < 1 or > 16 || layers.Any(layer => layer is null || !layer._brush || layer._layers is not null))
            throw new ArgumentException("A background supports 1–16 nonnested brush layers.", nameof(layers));
        return layers.SelectMany(layer => layer._colors).ToArray();
    }
    public static DrawingCssPaint Conic(double angle, DrawingLength x, DrawingLength y, params DrawingCssGradientStop[] stops)
        => new(PaintKind.Conic, stops.Select(stop => stop.Color).ToArray(), stops.Select(stop => stop.Position).ToArray(), angle, x: x, y: y);
    public DrawingCssPaint WithOptions(bool repeating, ColorInterpolationSpace space, params DrawingCssGradientHint[] hints)
        => _layers is not null ? throw new InvalidOperationException("Set interpolation on individual background layers.") : new(_kind, _colors, _positions, _angle, _cornerX, _cornerY, _shape, _extent, _x, _y, _radiusX, _radiusY,
            space, _firstWeight, _secondWeight, _brush, repeating, (DrawingCssGradientHint[])hints.Clone());
    public DrawingCssPaint WithInterpolation(bool repeating, ColorInterpolationSpace space, HueInterpolationMethod hue, params DrawingCssGradientHint[] hints)
        => _layers is not null ? throw new InvalidOperationException("Set interpolation on individual background layers.") : new(_kind, _colors, _positions, _angle, _cornerX, _cornerY, _shape, _extent, _x, _y, _radiusX, _radiusY,
            space, _firstWeight, _secondWeight, _brush, repeating, (DrawingCssGradientHint[])hints.Clone(), hue);

    internal bool TryResolve(IReadOnlyDictionary<string, object> variables, DrawingElement target, out DrawingCssPaint? paint)
    {
        var active = new HashSet<DrawingCssPaint>();
        object? Resolve(object? value, int depth)
        {
            if (depth > 32) throw new MissingValue();
            if (value is DrawingStyleVariableReference variable)
            {
                if (!DrawingStyleSheet.TryResolveVariable(variable, variables, target, out value)) throw new MissingValue();
                return Resolve(value, depth + 1);
            }
            if (value is DrawingStyleResourceReference resource)
            {
                if (!target.TryFindResource(resource.Key, target.ActualThemeVariant, out value)) throw new MissingValue();
                value=resource.ConvertValue(value);
                return Resolve(value, depth + 1);
            }
            if (value is DrawingCssPaint expression)
            {
                if (!active.Add(expression)) throw new MissingValue();
                try
                {
                    var next = expression._colors.Select(color => Resolve(color, depth + 1) ?? throw new MissingValue()).ToArray();
                    return next.SequenceEqual(expression._colors) ? expression : expression.WithColors(next);
                }
                finally { active.Remove(expression); }
            }
            return value;
        }
        try { paint = (DrawingCssPaint)Resolve(this, 0)!; return true; }
        catch (MissingValue) { paint = null; return false; }
    }
    private sealed class MissingValue : Exception { }
    private DrawingCssPaint WithColors(object[] colors)
    {
        if (_layers is null) return new(_kind, colors, _positions, _angle, _cornerX, _cornerY,
            _shape, _extent, _x, _y, _radiusX, _radiusY, _space, _firstWeight, _secondWeight, _brush, _repeating, _hints, _hue);
        var offset = 0;
        return Layers(_layers.Select(layer =>
        {
            var values = colors.Skip(offset).Take(layer._colors.Length).ToArray(); offset += values.Length;
            return layer.WithColors(values);
        }).ToArray());
    }
    public override bool Equals(object? other) => other is DrawingCssPaint value && _kind == value._kind &&
        _angle == value._angle && _cornerX == value._cornerX && _cornerY == value._cornerY && _shape == value._shape && _extent == value._extent &&
        _x == value._x && _y == value._y && _radiusX == value._radiusX && _radiusY == value._radiusY && _space == value._space && _hue == value._hue &&
        _firstWeight == value._firstWeight && _secondWeight == value._secondWeight && _brush == value._brush &&
        _positions.SequenceEqual(value._positions) && _colors.SequenceEqual(value._colors) && _repeating == value._repeating && _hints.SequenceEqual(value._hints) &&
        (_layers is null ? value._layers is null : value._layers is not null && _layers.SequenceEqual(value._layers));
    public override int GetHashCode() => (int)_kind ^ _angle.GetHashCode();

    public object Evaluate(BindableObject target, BindableProperty property) => target is DrawingElement element
        ? new Stream(this, element, property) : throw new ArgumentException("CSS paint expressions require a drawing target.");
    private sealed class Stream(DrawingCssPaint paint, DrawingElement target, BindableProperty property) : IBindableValueSource
    {
        public IDisposable Subscribe(Action<bool, object?> publish)
        { var lease = new Lease(paint, target, property, publish); try { lease.Start(); return lease; } catch { lease.Dispose(); throw; } }
    }
    private sealed class Lease(DrawingCssPaint paint, DrawingElement target, BindableProperty property, Action<bool, object?> publish) : IDisposable
    {
        private readonly List<IDisposable> _subscriptions = new();
        private readonly Color[] _colors = new Color[paint._colors.Length];
        private readonly bool[] _resolved = new bool[paint._colors.Length];
        private bool _starting, _disposed;
        private object? _last;
        internal void Start()
        {
            _starting = true;
            if (paint._kind != PaintKind.Color) target.SizeChanged += SizeChanged;
            if (property == DrawingCssBackground.ImageProperty || property == DrawingElement.BackgroundProperty)
            { target.PropertyChanged += BackgroundLayoutChanged; target.BindableContributorsChanged += PaddingContributorsChanged; target.BindablePropertySetCompleted += PaddingContributorsChanged; }
            if (paint.UsesFontLengths) _subscriptions.Add(new DrawingFontMetrics(target, false, Refresh,true));
            for (var index = 0; index < paint._colors.Length; index++)
            {
                var slot = index; var value = paint._colors[index];
                if (value is IBindableValueFactory factory) value = factory.Evaluate(target, property)!;
                if (value is IBindableValueSource source)
                {
                    var lease = source.Subscribe((hasValue, result) => { if (_disposed) return; Set(slot, hasValue, result); });
                    if (_disposed) lease.Dispose(); else _subscriptions.Add(lease);
                }
                else Set(slot, true, value);
            }
            _starting = false; Refresh();
        }
        private void Set(int index, bool hasValue, object? value)
        {
            _resolved[index] = hasValue;
            if (hasValue) _colors[index] = value switch { Color color => color, SolidColorBrush brush => brush.Color, _ => throw new InvalidOperationException("CSS color inputs require a Color or solid brush.") };
            if (!_starting) Refresh();
        }
        private void SizeChanged(object? sender, EventArgs e) => Refresh();
        private void BackgroundLayoutChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        { if (e.PropertyName is nameof(DrawingElement.BackgroundSize) or nameof(DrawingElement.BackgroundRepeat) or nameof(DrawingElement.BackgroundOrigin) or
            nameof(DrawingElement.BorderThickness) or "Padding" or "PaddingLength") Refresh(); }
        private void PaddingContributorsChanged(BindableProperty changed)
        { if (!target.IsPropertySetting(changed) && target.PaddingLength is not null && (changed == DrawingElement.PaddingLengthProperty || changed.Name == "Padding" && changed.PropertyType == typeof(Thickness))) Refresh(); }
        private void Refresh()
        {
            if (_starting || _disposed || target.IsDisposed) return;
            if (_resolved.Any(value => !value)) { _last = null; publish(false, null); return; }
            DrawingCssPaint expression;try{expression = paint.UsesFontLengths ? paint.WithContext(target) : paint;}catch(ArgumentOutOfRangeException){_last=null;publish(false,null);return;}
            var size = new Size(Math.Max(1, target.LayoutRect.Width), Math.Max(1, target.LayoutRect.Height));
            var value = property == DrawingCssBackground.ImageProperty && expression._kind != PaintKind.Color ? expression.BuildBackground(size, _colors, target) : expression.Build(size, _colors);
            if (Equals(value, _last)) return;
            _last = value; publish(true, value);
        }
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            target.SizeChanged -= SizeChanged;
            target.PropertyChanged -= BackgroundLayoutChanged;
            target.BindableContributorsChanged -= PaddingContributorsChanged; target.BindablePropertySetCompleted -= PaddingContributorsChanged;
            var cleanup = new DrawingNotificationBatch(); foreach (var subscription in _subscriptions) cleanup.Dispose(subscription);
            _subscriptions.Clear(); _last = null; cleanup.ThrowIfAny();
        }
    }

    private bool UsesFontLengths => _layers is not null ? _layers.Any(layer => layer.UsesFontLengths) :
        _positions.Any(FontLength) || _hints.Any(hint => FontLength(hint.Position)) || FontLength(_x) || FontLength(_y) || FontLength(_radiusX) || FontLength(_radiusY);
    private static bool FontLength(DrawingLength? value) => value is { } length && length.HasContext;
    private DrawingCssPaint WithContext(DrawingElement target) => _layers is not null ? Layers(_layers.Select(layer => layer.WithContext(target)).ToArray()) :
        new(_kind, _colors, _positions.Select(value => value?.WithContext(target)).ToArray(), _angle, _cornerX, _cornerY,
            _shape, _extent, _x.WithContext(target), _y.WithContext(target), _radiusX?.WithContext(target), _radiusY?.WithContext(target),
            _space, _firstWeight, _secondWeight, _brush, _repeating, _hints.Select(hint => new DrawingCssGradientHint(hint.AfterStop, hint.Position.WithContext(target))).ToArray(), _hue);

    private object BuildBackground(Size area, Color[] colors, DrawingElement target)
    {
        if (_layers is null)
        {
            var box = DrawingBrushGeometry.Box(new Rect(area), target.BrushBoxInsets(target.BackgroundOrigin[0]));
            var tile = DrawingBrushGeometry.TileSize(new(box.Width, box.Height), target.BackgroundSize[0], target.BackgroundRepeat[0]);
            return Build(new Size(Math.Max(1e-6, tile.Width), Math.Max(1e-6, tile.Height)), colors);
        }
        var index = 0; var offset = 0;
        Brush Layer(DrawingCssPaint layer)
        {
            var values = colors.Skip(offset).Take(layer._colors.Length).ToArray(); offset += values.Length;
            var box = DrawingBrushGeometry.Box(new Rect(area), target.BrushBoxInsets(target.BackgroundOrigin.Cycle(index)));
            var tile = DrawingBrushGeometry.TileSize(new(box.Width, box.Height), target.BackgroundSize.Cycle(index), target.BackgroundRepeat.Cycle(index)); index++;
            return (Brush)layer.Build(new Size(Math.Max(1e-6, tile.Width), Math.Max(1e-6, tile.Height)), values);
        }
        return new DrawingLayeredBrush(_layers.Select(Layer).ToArray());
    }
    private object Build(Size size, Color[] colors)
    {
        if (_layers is not null)
        {
            var offset = 0;
            return new DrawingLayeredBrush(_layers.Select(layer =>
            {
                var values = colors.Skip(offset).Take(layer._colors.Length).ToArray(); offset += values.Length;
                return (Brush)layer.Build(size, values);
            }).ToArray());
        }
        if (_kind == PaintKind.Color)
        { var color = Color.Mix(colors[0], colors[1], _firstWeight, _secondWeight, _space, _hue); return _brush ? new SolidColorBrush(color) : color; }
        if (_kind == PaintKind.Conic || _repeating || _space != ColorInterpolationSpace.Srgb || _hints.Length > 0) return Advanced(size, colors);
        if (_kind == PaintKind.Linear)
        {
            var dx = Math.Sin(_angle * Math.PI / 180); var dy = -Math.Cos(_angle * Math.PI / 180);
            if (_cornerX != 0 && _cornerY != 0) { dx = _cornerX * size.Height; dy = _cornerY * size.Width; var norm = Math.Sqrt(dx * dx + dy * dy); dx /= norm; dy /= norm; }
            var length = Math.Abs(size.Width * dx) + Math.Abs(size.Height * dy);
            return new LinearGradientBrush(new Point(.5 - dx * length / size.Width / 2, .5 - dy * length / size.Height / 2),
                new Point(.5 + dx * length / size.Width / 2, .5 + dy * length / size.Height / 2), Stops(colors, length, false, out _));
        }
        var cx = _x.Resolve(size.Width); var cy = _y.Resolve(size.Height);
        double rx, ry;
        if (_extent == "explicit") { rx = Math.Max(0, _radiusX!.Value.Resolve(size.Width)); ry = _shape == "circle" ? rx : Math.Max(0, _radiusY!.Value.Resolve(size.Height)); }
        else
        {
            var near = _extent.StartsWith("closest", StringComparison.Ordinal);
            var left = Math.Abs(cx); var right = Math.Abs(size.Width - cx); var top = Math.Abs(cy); var bottom = Math.Abs(size.Height - cy);
            rx = near ? Math.Min(left, right) : Math.Max(left, right); ry = near ? Math.Min(top, bottom) : Math.Max(top, bottom);
            if (_shape == "circle")
            {
                if (_extent.EndsWith("corner", StringComparison.Ordinal))
                {
                    var radii = new[] { Math.Sqrt(left * left + top * top), Math.Sqrt(left * left + bottom * bottom), Math.Sqrt(right * right + top * top), Math.Sqrt(right * right + bottom * bottom) };
                    rx = near ? radii.Min() : radii.Max();
                }
                else rx = near ? Math.Min(rx, ry) : Math.Max(rx, ry);
                ry = rx;
            }
            else if (_extent.EndsWith("corner", StringComparison.Ordinal))
            { rx *= Math.Sqrt(2); ry *= Math.Sqrt(2); }
        }
        // CSS Images 3 degenerate shapes: percentage-only zero-width transitions
        // disappear; pixel stops can still describe a circle or mirrored horizontal
        // gradient. Preserve those lengths using the spec's small/large-radius limit.
        if (rx <= 1e-10)
        {
            if (!_positions.Any(position => position is { IsPercentage: false, Value: > 0 })) return new SolidColorBrush(colors[^1]);
            rx = 1e-6; ry = _shape == "circle" ? rx : Math.Max(1, size.Height) * 1e8;
        }
        else if (ry <= 1e-10) return new SolidColorBrush(colors[^1]);
        var stops = Stops(colors, rx, true, out var scale);
        return new RadialGradientBrush(new Point(cx / size.Width, cy / size.Height), rx * scale / size.Width, ry * scale / size.Height, stops);
    }

    private GradientStop[] Stops(Color[] colors, double reference, bool radial, out double scale)
    {
        var positions = new double?[_positions.Length];
        for (var index = 0; index < positions.Length; index++) positions[index] = _positions[index]?.Resolve(reference) / reference;
        positions[0] ??= 0; positions[^1] ??= 1;
        var previous = positions[0]!.Value;
        for (var index = 1; index < positions.Length; index++)
            if (positions[index] is { } specified) { positions[index] = Math.Max(previous, specified); previous = positions[index]!.Value; }
        for (var index = 1; index < positions.Length; index++)
        {
            if (positions[index].HasValue) continue;
            var start = index - 1; var end = index;
            while (!positions[end].HasValue) end++;
            for (; index < end; index++) positions[index] = positions[start]!.Value + (positions[end]!.Value - positions[start]!.Value) * (index - start) / (end - start);
        }
        scale = radial ? Math.Max(1, positions[^1]!.Value) : 1;
        Color At(double position)
        {
            var upper = 0; while (upper < positions.Length && positions[upper] <= position) upper++;
            if (upper == 0) return colors[0]; if (upper == positions.Length) return colors[^1];
            var amount = (position - positions[upper - 1]!.Value) / (positions[upper]!.Value - positions[upper - 1]!.Value);
            return Color.Mix(colors[upper - 1], colors[upper], 1 - amount, amount);
        }
        var result = new List<GradientStop> { new(0, At(0)) };
        for (var index = 0; index < positions.Length; index++)
            if (positions[index] > 0 && positions[index] < scale) result.Add(new(positions[index]!.Value / scale, colors[index]));
        result.Add(new(1, At(scale)));
        return PremultipliedStops(result);
    }

    // Existing backends interpolate ARGB stops. Adapt only the CSS expression:
    // carry the chromatic limit at zero alpha, then refine unequal-alpha spans
    // until straight interpolation's premultiplied output error is <= .25/255.
    // Opaque/equal-alpha gradients need no additional stops or renderer changes.
    private static GradientStop[] PremultipliedStops(List<GradientStop> stops)
    {
        if (stops.All(stop => stop.Color.A == stops[0].Color.A)) return stops.ToArray();
        var output = new List<GradientStop>();
        static Color Carry(Color value, Color other) => value.A == 0 ? Color.FromArgb(0, other.R, other.G, other.B) : value;
        void Append(double position, Color color)
        { if (output.Count == 0 || output[^1].Offset != position || output[^1].Color != color) output.Add(new(position, color)); }
        void Refine(double from, Color first, double to, Color second, int depth, double rootFrom, Color rootFirst, double rootTo, Color rootSecond)
        {
            var contrast = Math.Max(Math.Abs(first.R - second.R), Math.Max(Math.Abs(first.G - second.G), Math.Abs(first.B - second.B)));
            var bound = Math.Abs(first.A - second.A) * contrast / (4d * 255);
            if (to <= from || bound <= .25 || depth >= 10) { Append(to, second); return; }
            var middle = (from + to) / 2; var amount = (middle - rootFrom) / (rootTo - rootFrom);
            var color = Color.Mix(rootFirst, rootSecond, 1 - amount, amount);
            Refine(from, first, middle, color, depth + 1, rootFrom, rootFirst, rootTo, rootSecond);
            Refine(middle, color, to, second, depth + 1, rootFrom, rootFirst, rootTo, rootSecond);
        }
        for (var index = 0; index + 1 < stops.Count; index++)
        {
            var first = Carry(stops[index].Color, stops[index + 1].Color);
            var second = Carry(stops[index + 1].Color, first);
            Append(stops[index].Offset, first); Refine(stops[index].Offset, first, stops[index + 1].Offset, second, 0,
                stops[index].Offset, first, stops[index + 1].Offset, second);
        }
        return output.ToArray();
    }
    private static bool Finite(double number) => !double.IsNaN(number) && !double.IsInfinity(number);
}
