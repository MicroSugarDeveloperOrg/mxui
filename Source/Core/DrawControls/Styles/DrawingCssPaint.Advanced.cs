using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public sealed partial class DrawingCssPaint
{
    private Brush Advanced(Size size, Color[] colors)
    {
        colors = (Color[])colors.Clone();
        var dx = Math.Sin(_angle * Math.PI / 180); var dy = -Math.Cos(_angle * Math.PI / 180);
        if (Math.Abs(dx) < 1e-12) dx = 0; if (Math.Abs(dy) < 1e-12) dy = 0;
        if (_cornerX != 0 && _cornerY != 0)
        { dx = _cornerX * size.Height; dy = _cornerY * size.Width; var norm = Math.Sqrt(dx * dx + dy * dy); dx /= norm; dy /= norm; }
        var length = Math.Max(1e-12, Math.Abs(size.Width * dx) + Math.Abs(size.Height * dy));
        var cx = _x.Resolve(size.Width); var cy = _y.Resolve(size.Height);
        var rx = 1d; var ry = 1d;
        if (_kind == PaintKind.Radial)
        {
            (cx, cy, rx, ry) = RadialGeometry(size);
            if (rx <= 1e-10)
            {
                if (!_positions.Any(position => position is { IsPercentage: false } value && (_repeating ? value.Value != 0 : value.Value > 0)))
                    return new SolidColorBrush(_repeating ? new Ramp(colors, _positions, _hints, 1, _space, _hue).Average : colors[^1]);
                rx = 1e-6; ry = _shape == "circle" ? rx : Math.Max(1, size.Height) * 1e8;
            }
            if (ry <= 1e-10) return new SolidColorBrush(_repeating ? new Ramp(colors, _positions, _hints, rx, _space, _hue).Average : colors[^1]);
        }
        var reference = _kind == PaintKind.Conic ? 1 : _kind == PaintKind.Radial ? rx : length;
        var ramp = new Ramp(colors, _positions, _hints, reference, _space, _hue);
        if (_repeating && ramp.Period <= 1e-12) return new SolidColorBrush(ramp.Average);
        Color Sample(Point point, double footprint)
        {
            double at, resolution;
            if (_kind == PaintKind.Linear)
            { at = .5 + ((point.X - size.Width / 2) * dx + (point.Y - size.Height / 2) * dy) / length; resolution = length; }
            else if (_kind == PaintKind.Radial)
            { var x = (point.X - cx) / rx; var y = (point.Y - cy) / ry; at = Math.Sqrt(x * x + y * y); resolution = Math.Min(rx, ry); }
            else
            {
                var x = point.X - cx; var y = point.Y - cy;
                at = Math.Atan2(x, -y) / (2 * Math.PI) - _angle / 360; at -= Math.Floor(at);
                resolution = 2 * Math.PI * Math.Sqrt(x * x + y * y);
            }
            if (_repeating)
            {
                if (ramp.Period * resolution < footprint) return ramp.Average;
                at = ramp.Start + ((at - ramp.Start) % ramp.Period + ramp.Period) % ramp.Period;
            }
            return ramp.Sample(at);
        }
        return new DrawingSampledGradientBrush(this, size, colors, Sample);
    }

    private (double X, double Y, double Rx, double Ry) RadialGeometry(Size size)
    {
        var cx = _x.Resolve(size.Width); var cy = _y.Resolve(size.Height);
        if (_extent == "explicit")
        { var radius = Math.Max(0, _radiusX!.Value.Resolve(size.Width)); return (cx, cy, radius, _shape == "circle" ? radius : Math.Max(0, _radiusY!.Value.Resolve(size.Height))); }
        var near = _extent.StartsWith("closest", StringComparison.Ordinal);
        var x = near ? Math.Min(Math.Abs(cx), Math.Abs(size.Width - cx)) : Math.Max(Math.Abs(cx), Math.Abs(size.Width - cx));
        var y = near ? Math.Min(Math.Abs(cy), Math.Abs(size.Height - cy)) : Math.Max(Math.Abs(cy), Math.Abs(size.Height - cy));
        if (_shape == "circle")
        { var radius = _extent.EndsWith("corner", StringComparison.Ordinal) ? Math.Sqrt(x * x + y * y) : near ? Math.Min(x, y) : Math.Max(x, y); return (cx, cy, radius, radius); }
        if (_extent.EndsWith("corner", StringComparison.Ordinal)) { x *= Math.Sqrt(2); y *= Math.Sqrt(2); }
        return (cx, cy, x, y);
    }

    private sealed class Ramp
    {
        private readonly Color[] _colors;
        private readonly double[] _positions, _powers;
        private readonly Color[][]? _lookup;
        internal double Start => _positions[0];
        internal double Period => _positions[^1] - Start;
        internal Color Average { get; }
        internal Ramp(Color[] colors, DrawingLength?[] positions, DrawingCssGradientHint[] hints, double reference, ColorInterpolationSpace space, HueInterpolationMethod hue)
        {
            _colors = colors;
            var anchors = new List<double?>(); var colorIndices = new int[colors.Length]; var hintIndices = new Dictionary<int, int>();
            for (var i = 0; i < colors.Length; i++)
            {
                colorIndices[i] = anchors.Count; anchors.Add(positions[i]?.Resolve(reference) / reference);
                var hint = hints.FirstOrDefault(value => value.AfterStop == i);
                if (hint is not null) { hintIndices.Add(i, anchors.Count); anchors.Add(hint.Position.Resolve(reference) / reference); }
            }
            var resolved = anchors.ToArray(); resolved[0] ??= 0; resolved[^1] ??= 1;
            var previous = resolved[0]!.Value;
            // Hints participate in specified-position fix-up, then are clamped to their color interval.
            for (var i = 0; i < resolved.Length; i++)
            {
                if (resolved[i] is { } value) { resolved[i] = Math.Max(previous, value); previous = resolved[i]!.Value; }
            }
            for (var i = 1; i < resolved.Length; i++)
            {
                if (resolved[i].HasValue) continue;
                var start = i - 1; var end = i; while (!resolved[end].HasValue) end++;
                for (; i < end; i++) resolved[i] = resolved[start]!.Value + (resolved[end]!.Value - resolved[start]!.Value) * (i - start) / (end - start);
            }
            _positions = colorIndices.Select(index => resolved[index]!.Value).ToArray(); _powers = Enumerable.Repeat(1d, colors.Length - 1).ToArray();
            foreach (var hint in hints)
            {
                var index = hint.AfterStop; var span = _positions[index + 1] - _positions[index];
                var at = span <= 0 ? .5 : (resolved[hintIndices[index]]!.Value - _positions[index]) / span;
                _powers[index] = at <= 0 ? 0 : at >= 1 ? double.PositiveInfinity : Math.Log(.5) / Math.Log(at);
            }
            if (space != ColorInterpolationSpace.Srgb)
            {
                _lookup = new Color[colors.Length - 1][];
                for (var i = 0; i < _lookup.Length; i++)
                { _lookup[i] = new Color[257]; for (var n = 0; n <= 256; n++) _lookup[i][n] = Color.Mix(colors[i], colors[i + 1], 1 - n / 256d, n / 256d, space, hue); }
            }
            double a = 0, r = 0, g = 0, b = 0;
            for (var i = 0; i + 1 < colors.Length; i++)
            {
                var weight = Period <= 1e-12 ? 1d / (colors.Length - 1) : (_positions[i + 1] - _positions[i]) / Period;
                void Add(Color color, double share) { a += color.A * share; r += color.R * color.A * share; g += color.G * color.A * share; b += color.B * color.A * share; }
                if (_lookup is null)
                {
                    var mean = _powers[i] == 0 ? 1 : double.IsPositiveInfinity(_powers[i]) ? 0 : 1 / (1 + _powers[i]);
                    Add(colors[i], weight * (1 - mean)); Add(colors[i + 1], weight * mean);
                }
                else for (var n = 0; n < 512; n++)
                {
                    var amount = (n + .5) / 512; amount = _powers[i] == 1 ? amount : Math.Pow(amount, _powers[i]);
                    Add(Interpolate(i, amount), weight / 512);
                }
            }
            Average = a <= 0 ? Colors.Transparent : Color.FromArgb(Byte(a), Byte(r / a), Byte(g / a), Byte(b / a));
        }
        internal Color Sample(double position)
        {
            var left = 0; var right = _positions.Length;
            while (left < right) { var middle = (left + right) / 2; if (_positions[middle] <= position) left = middle + 1; else right = middle; }
            if (left == 0) return _colors[0]; if (left == _positions.Length) return _colors[^1];
            var index = left - 1; var amount = (position - _positions[index]) / (_positions[left] - _positions[index]);
            amount = _powers[index] == 1 ? amount : _powers[index] == 0 ? 1 : double.IsPositiveInfinity(_powers[index]) ? 0 : Math.Pow(amount, _powers[index]);
            return Interpolate(index, amount);
        }
        private Color Interpolate(int index, double amount)
        {
            if (_lookup is null) return Mix(_colors[index], _colors[index + 1], amount);
            var scaled = Math.Max(0, Math.Min(256, amount * 256)); var at = Math.Min(255, (int)scaled);
            return Mix(_lookup[index][at], _lookup[index][at + 1], scaled - at);
        }
        private static Color Mix(Color first, Color second, double amount)
        {
            var a = first.A * (1 - amount); var b = second.A * amount; var alpha = a + b;
            return alpha <= 0 ? Colors.Transparent : Color.FromArgb(Byte(alpha), Byte((first.R * a + second.R * b) / alpha), Byte((first.G * a + second.G * b) / alpha), Byte((first.B * a + second.B * b) / alpha));
        }
        private static byte Byte(double value) => (byte)Math.Max(0, Math.Min(255, Math.Round(value, MidpointRounding.AwayFromZero)));
    }
}
