using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Called once per map pixel on the UI thread. Implementations must be pure and thread-safe.</summary>
public interface IGlassEvaluator
{
    DisplacementSample Evaluate(in GlassSample sample);
}

/// <summary>Local optical geometry in DIP, with the built-in result available for selective overrides.</summary>
public readonly record struct GlassSample(Point Position, Rect Bounds, double Distance,
    Point InwardNormal, DisplacementSample DefaultSample);

public sealed partial class GlassSurface
{
    public static readonly BindableProperty<GlassSurface, double> BevelWidthProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(BevelWidth), 16,
            validateValue: static (_, value) => value >= 0 && Finite(value),
            options: BindablePropertyOptions.AffectsRender);

    public double BevelWidth
    {
        get => GetValue(BevelWidthProperty);
        set => SetValue(BevelWidthProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, double> ThicknessProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(Thickness), 8,
            validateValue: static (_, value) => value >= 0 && Finite(value),
            options: BindablePropertyOptions.AffectsRender);

    public double Thickness
    {
        get => GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, double> RefractiveIndexProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(RefractiveIndex), 1.5,
            validateValue: static (_, value) => value >= 1 && Finite(value),
            options: BindablePropertyOptions.AffectsRender);

    public double RefractiveIndex
    {
        get => GetValue(RefractiveIndexProperty);
        set => SetValue(RefractiveIndexProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, double> MagnificationProperty =
        BindableProperty<GlassSurface, double>.Create(nameof(Magnification), 1,
            validateValue: static (_, value) => value >= 1 && Finite(value),
            options: BindablePropertyOptions.AffectsRender);

    public double Magnification
    {
        get => GetValue(MagnificationProperty);
        set => SetValue(MagnificationProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, Point> LightDirectionProperty =
        BindableProperty<GlassSurface, Point>.Create(nameof(LightDirection), new Point(-1, -1),
            validateValue: static (_, value) => Finite(value.X) && Finite(value.Y),
            options: BindablePropertyOptions.AffectsRender);

    public Point LightDirection
    {
        get => GetValue(LightDirectionProperty);
        set => SetValue(LightDirectionProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, Color> HighlightColorProperty =
        BindableProperty<GlassSurface, Color>.Create(nameof(HighlightColor), Color.FromArgb(245, 255, 255, 255),
            options: BindablePropertyOptions.AffectsRender);

    public Color HighlightColor
    {
        get => GetValue(HighlightColorProperty);
        set => SetValue(HighlightColorProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, Color> OppositeHighlightColorProperty =
        BindableProperty<GlassSurface, Color>.Create(nameof(OppositeHighlightColor), Color.FromArgb(194, 233, 248, 255),
            options: BindablePropertyOptions.AffectsRender);

    public Color OppositeHighlightColor
    {
        get => GetValue(OppositeHighlightColorProperty);
        set => SetValue(OppositeHighlightColorProperty, value);
    }

    public static readonly BindableProperty<GlassSurface, IGlassEvaluator?> EvaluatorProperty =
        BindableProperty<GlassSurface, IGlassEvaluator?>.Create(nameof(Evaluator), null,
            options: BindablePropertyOptions.AffectsRender);

    public IGlassEvaluator? Evaluator
    {
        get => GetValue(EvaluatorProperty);
        set => SetValue(EvaluatorProperty, value);
    }

    private static bool Finite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);
    private static double Length(double x, double y) => Math.Sqrt(x * x + y * y);
    private Map? _map;
    private readonly record struct Optics(Rect Bounds, CornerRadius Corners, double Scale,
        double Strength, double Bevel, double Depth, double Index, double Zoom, Point Light,
        Color Primary, Color Secondary);

    internal IDisplacementMap GetMap(Rect bounds, double scale)
    {
        var key = new Optics(bounds, AreRoundedCornersEnabled ? CornerRadius : default, scale,
            RefractionStrength, BevelWidth, Thickness, RefractiveIndex, Magnification,
            LightDirection, HighlightColor, OppositeHighlightColor);
        var evaluator = Evaluator;
        if (_map is null || !_map.Key.Equals(key) || !ReferenceEquals(evaluator, _map.Evaluator))
        {
            _map = null;
            CachedBackdrop = null;
            _map = new Map(key, evaluator);
        }
        return _map;
    }

    internal IDisplacementMap GetPaddedMap(int pad, Rect sample, double scale)
    {
        var current = _map ?? throw new InvalidOperationException();
        if (current.Padded is not { } old || old.Padding != pad ||
            old.Width != Math.Ceiling(sample.Width * scale) || old.Height != Math.Ceiling(sample.Height * scale))
            current.Padded = new Map.PaddedMap(current, pad, sample, scale);
        return current.Padded;
    }

    private sealed class Map : IDisplacementMap
    {
        public sealed class PaddedMap(IDisplacementMap inner, int pad, Rect sample, double scale) : IDisplacementMap
        {
            internal int Padding => pad;
            public int Width { get; } = checked((int)Math.Ceiling(sample.Width * scale));
            public int Height { get; } = checked((int)Math.Ceiling(sample.Height * scale));

            public void CopyRow(int y, Span<DisplacementSample> destination)
            {
                if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
                destination.Slice(0, Width).Clear();
                if ((uint)(y - pad) < (uint)inner.Height)
                    inner.CopyRow(y - pad, destination.Slice(pad, inner.Width));
            }
        }

        public PaddedMap? Padded;
        public Optics Key { get; }
        public IGlassEvaluator? Evaluator { get; }
        public int Width { get; }
        public int Height { get; }
        private readonly DisplacementSample[] _samples;

        public void CopyRow(int y, Span<DisplacementSample> destination)
        {
            if ((uint)y >= (uint)Height) throw new ArgumentOutOfRangeException(nameof(y));
            _samples.AsSpan(y * Width, Width).CopyTo(destination);
        }

        public Map(Optics key, IGlassEvaluator? evaluator)
        {
            Key = key;
            Evaluator = evaluator;
            var w = key.Bounds.Width;
            var h = key.Bounds.Height;
            Width = checked((int)Math.Ceiling(w * key.Scale));
            Height = checked((int)Math.Ceiling(h * key.Scale));
            _samples = new DisplacementSample[checked(Width * Height)];
            var corners = key.Corners;
            var outline = new Outline(w, h, corners);
            var zoom = 1 + key.Strength * (key.Zoom - 1);
            var lightLength = Length(key.Light.X, key.Light.Y);
            var direction = lightLength > 0 ? new Point(key.Light.X / lightLength, key.Light.Y / lightLength) : default;
            var slope = key.Bevel > 0 ? key.Depth / key.Bevel : 0;
            var gain = Math.Min(key.Strength, .45 / (slope * slope));

            for (var row = 0; row < Height; row++)
            for (var col = 0; col < Width; col++)
            {
                var x = (col + .5) / key.Scale;
                var y = (row + .5) / key.Scale;
                var (d, nx, ny) = outline.Nearest(x, y);
                double shift = 0;
                Color light = default;
                if (d >= 0 && d < key.Bevel && slope > 0)
                {
                    var edge = 1 - d / key.Bevel;
                    var angle = Math.Atan(2 * slope * edge);
                    var (sin, cos) = (Math.Sin(angle), Math.Cos(angle));
                    var bend = angle - Math.Asin(sin / key.Index);
                    shift = gain * key.Depth * Math.Tan(bend);
                    if (shift > 0)
                        shift = .9 * outline.Available(x, y, nx, ny, d, shift / .9);
                    if (lightLength > 0)
                    {
                        var dot = -(direction.X * nx + direction.Y * ny);
                        var color = dot >= 0 ? key.Primary : key.Secondary;
                        var intensity = Math.Min(1, (Math.Abs(dot) * sin + cos) / Math.Sqrt(2));
                        var square = intensity * intensity;
                        var fourth = square * square;
                        var alpha = key.Strength * edge * edge * fourth * fourth;
                        light = Color.FromArgb((byte)Math.Round(color.A * alpha), color.R, color.G, color.B);
                    }
                }
                var result = new DisplacementSample(
                    (float)((w / 2 - x) * (1 - 1 / zoom) + nx * shift / zoom),
                    (float)((h / 2 - y) * (1 - 1 / zoom) + ny * shift / zoom), light);
                if (evaluator is not null)
                {
                    result = evaluator.Evaluate(new GlassSample(new Point(x, y), key.Bounds, d, new Point(nx, ny), result));
                    if (!Finite(result.OffsetX) || !Finite(result.OffsetY))
                        throw new InvalidOperationException("Glass offsets must be finite.");
                }
                _samples[row * Width + col] = result;
            }
        }
    }
}
