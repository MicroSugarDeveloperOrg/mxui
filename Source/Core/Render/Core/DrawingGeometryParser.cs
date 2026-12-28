using System.Globalization;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Bounded, culture-independent path parser. No reflection or platform objects.</summary>
internal sealed class DrawingGeometryParser
{
    internal const int MaximumCommands = 65536;
    private readonly string text;
    private int index, operations;
    private readonly DrawingPathBuilder builder = new();
    private Point current, start, cubicControl, quadraticControl;
    private char previous;
    private bool open;
    private DrawingGeometryParser(string text) => this.text = text;
    internal static DrawingGeometry Parse(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (text.Length > 1024 * 1024) throw new FormatException("Path text budget exceeded.");
        return new DrawingGeometryParser(text).Read();
    }
    private DrawingGeometry Read()
    {
        Skip(); var rule = DrawingFillRule.EvenOdd;
        if (index < text.Length && text[index] == 'F')
        {
            index++; Skip();
            if (index >= text.Length || text[index] is not '0' and not '1') throw Error("Expected F0 or F1.");
            rule = text[index++] == '0' ? DrawingFillRule.EvenOdd : DrawingFillRule.NonZero;
        }
        char command = '\0';
        while (More())
        {
            if (char.IsLetter(text[index])) command = text[index++];
            else if (command == '\0' || command is 'Z' or 'z') throw Error("Expected a path command.");
            var upper = char.ToUpperInvariant(command); var relative = char.IsLower(command);
            if (++operations > MaximumCommands / 5) throw Error("Path command budget exceeded.");
            if (upper == 'Z')
            {
                if (!open) throw Error("Close requires an open figure.");
                builder.Close(); current = start; open = false; previous = upper; continue;
            }
            if (upper != 'M' && !open)
            {
                if (previous != 'Z') throw Error("A figure must start with MoveTo.");
                builder.MoveTo(current.X, current.Y); start = current; open = true;
            }
            switch (upper)
            {
                case 'M':
                    current = Position(relative); builder.MoveTo(current.X, current.Y); start = current; open = true;
                    command = relative ? 'l' : 'L'; break;
                case 'L': Line(Position(relative)); break;
                case 'H': Line(new Point(Number() + (relative ? current.X : 0), current.Y)); break;
                case 'V': Line(new Point(current.X, Number() + (relative ? current.Y : 0))); break;
                case 'C':
                    var c1 = Position(relative); var c2 = Position(relative); var end = Position(relative);
                    Cubic(c1, c2, end); break;
                case 'S':
                    var reflected = previous is 'C' or 'S' ? Reflect(cubicControl) : current;
                    var control = Position(relative); var smoothEnd = Position(relative); Cubic(reflected, control, smoothEnd); break;
                case 'Q':
                    var q = Position(relative); var qe = Position(relative); Quadratic(q, qe); break;
                case 'T':
                    var qc = previous is 'Q' or 'T' ? Reflect(quadraticControl) : current;
                    Quadratic(qc, Position(relative)); break;
                case 'A':
                    var rx = Number(); var ry = Number(); var rotation = Number();
                    var large = Flag(); var sweep = Flag(); Arc(rx, ry, rotation, large, sweep, Position(relative)); break;
                default: throw Error("Unknown path command " + command + ".");
            }
            previous = upper;
        }
        return new DrawingGeometry(builder.Build(), rule);
    }
    private Point Reflect(Point control) => new(2 * current.X - control.X, 2 * current.Y - control.Y);
    private void Line(Point point) { builder.LineTo(point.X, point.Y); current = point; }
    private void Cubic(Point c1, Point c2, Point end)
    { builder.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y); cubicControl = c2; current = end; }
    private void Quadratic(Point control, Point end)
    { builder.QuadraticTo(control.X, control.Y, end.X, end.Y); quadraticControl = control; current = end; }
    private Point Position(bool relative)
    { var x = Number(); var y = Number(); return new Point(x + (relative ? current.X : 0), y + (relative ? current.Y : 0)); }
    private bool Flag()
    {
        Skip(); if (index >= text.Length || text[index] is not '0' and not '1') throw Error("Arc flags must be 0 or 1.");
        return text[index++] == '1';
    }
    private void Arc(double rx, double ry, double degrees, bool large, bool sweep, Point end)
    {
        if (rx < 0 || ry < 0) throw Error("Arc radii must be non-negative.");
        if (current.Equals(end)) return;
        if (rx == 0 || ry == 0) { Line(end); return; }
        var rotation = degrees % 360 * Math.PI / 180;
        var cos = Math.Cos(rotation); var sin = Math.Sin(rotation);
        var dx = (current.X - end.X) / 2; var dy = (current.Y - end.Y) / 2;
        var x = cos * dx + sin * dy; var y = -sin * dx + cos * dy;
        var nx = x / rx; var ny = y / ry; var length = nx * nx + ny * ny;
        if (double.IsNaN(length) || double.IsInfinity(length) || length == 0)
            throw Error("Arc parameters exceed the supported numeric range.");
        if (length > 1) { var scale = Math.Sqrt(length); rx *= scale; ry *= scale; nx /= scale; ny /= scale; length = 1; }
        var factor = (large == sweep ? -1 : 1) * Math.Sqrt(Math.Max(0, (1 - length) / length));
        var cx = factor * rx * ny; var cy = -factor * ry * nx;
        var centerX = cos * cx - sin * cy + (current.X + end.X) / 2;
        var centerY = sin * cx + cos * cy + (current.Y + end.Y) / 2;
        var ux = (x - cx) / rx; var uy = (y - cy) / ry;
        var vx = (-x - cx) / rx; var vy = (-y - cy) / ry;
        var angle = Math.Atan2(uy, ux); var delta = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        if (!sweep && delta > 0) delta -= Math.PI * 2;
        if (sweep && delta < 0) delta += Math.PI * 2;
        builder.EllipticalArcTo(centerX, centerY, rx, ry, rotation, angle, delta);
        current = end;
    }
    private double Number()
    {
        Skip(); var begin = index;
        if (index < text.Length && text[index] is '+' or '-') index++;
        var digits = 0;
        while (index < text.Length && text[index] is >= '0' and <= '9') { index++; digits++; }
        if (index < text.Length && text[index] == '.')
        { index++; while (index < text.Length && text[index] is >= '0' and <= '9') { index++; digits++; } }
        if (digits == 0) throw Error("Expected a finite number.");
        if (index < text.Length && text[index] is 'e' or 'E')
        {
            index++; if (index < text.Length && text[index] is '+' or '-') index++;
            var exponent = index; while (index < text.Length && text[index] is >= '0' and <= '9') index++;
            if (index == exponent) throw Error("Expected exponent digits.");
        }
        if (!double.TryParse(text.Substring(begin, index - begin), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) ||
            double.IsNaN(result) || double.IsInfinity(result) || Math.Abs(result) > 1e8) throw Error("Path number is outside the supported range.");
        return result;
    }
    private void Skip() { while (index < text.Length && (char.IsWhiteSpace(text[index]) || text[index] == ',')) index++; }
    private bool More() { Skip(); return index < text.Length; }
    private FormatException Error(string message) => new(message + " At offset " + index + ".");
}
