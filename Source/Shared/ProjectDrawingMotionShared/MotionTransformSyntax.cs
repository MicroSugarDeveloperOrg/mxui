using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
namespace MicroSugar.Mxui.Drawing.Syntax;
internal static class MotionTransformSyntax
{
    private static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
    private static double[] Multiply(double[] a, double[] b) => new[] { a[0]*b[0]+a[2]*b[1], a[1]*b[0]+a[3]*b[1], a[0]*b[2]+a[2]*b[3], a[1]*b[2]+a[3]*b[3], a[0]*b[4]+a[2]*b[5]+a[4], a[1]*b[4]+a[3]*b[5]+a[5] };
    internal static double[] Parse(string value)
    {
        value = value.Trim();
        var result = new[] { 1d, 0, 0, 1, 0, 0 };
        if (value == "none") return result;
        var offset = 0; var count = 0;
        while (offset < value.Length)
        {
            while (offset < value.Length && char.IsWhiteSpace(value[offset])) offset++;
            if (offset == value.Length) break;
            var open = value.IndexOf('(', offset); var close = value.IndexOf(')', open + 1);
            if (open <= offset || close < 0 || ++count > 256) throw new FormatException("Invalid transform function list.");
            var name = value.Substring(offset, open - offset).Trim().ToLowerInvariant();
            if (name == "motion-path") {
                var pathArgs = CssMotionSyntax.Split(value.Substring(open + 1, close - open - 1), ',');
                if (pathArgs.Count is < 2 or > 3) throw new FormatException("motion-path needs a quoted SVG path, fraction, and optional auto.");
                var path = pathArgs[0]; if (path.Length < 2 || path[0] != '\'' && path[0] != '"' || path[path.Length - 1] != path[0]) throw new FormatException("Quote the motion path.");
                var fraction = double.Parse(pathArgs[1], CultureInfo.InvariantCulture); if (pathArgs.Count == 3 && pathArgs[2] != "auto" && pathArgs[2] != "none") throw new FormatException("Motion path rotation is auto or none.");
                var m = PathMatrix(path.Substring(1, path.Length - 2), fraction, pathArgs.Count == 3 && pathArgs[2] == "auto");
                result = Multiply(result, m); offset = close + 1; continue;
            }
            var parts = value.Substring(open + 1, close - open - 1).Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            double Number(string raw)
            { var number = double.Parse(raw.EndsWith("px", StringComparison.Ordinal) ? raw.Substring(0, raw.Length - 2) : raw, NumberStyles.Float, CultureInfo.InvariantCulture); return Finite(number) ? number : throw new FormatException("Non-finite transform."); }
            double Angle(string raw)
            {
                var factor = raw.EndsWith("deg", StringComparison.Ordinal) ? Math.PI / 180 : raw.EndsWith("turn", StringComparison.Ordinal) ? 2 * Math.PI : 1;
                var token = raw.EndsWith("deg", StringComparison.Ordinal) || raw.EndsWith("rad", StringComparison.Ordinal) ? raw.Substring(0, raw.Length - 3) : raw.EndsWith("turn", StringComparison.Ordinal) ? raw.Substring(0, raw.Length - 4) : raw;
                return Number(token) * factor;
            }
            var angleFunction = name is "rotate" or "skew" or "skewx" or "skewy";
            var n = parts.Select(p => angleFunction ? Angle(p) : Number(p)).ToArray();
            double[] matrix;
            switch (name)
            {
                case "matrix" when n.Length == 6: matrix = n; break;
                case "translate" when n.Length is 1 or 2: matrix = new[] { 1d, 0, 0, 1, n[0], n.Length == 1 ? 0 : n[1] }; break;
                case "translatex" when n.Length == 1: matrix = new[] { 1d, 0, 0, 1, n[0], 0 }; break;
                case "translatey" when n.Length == 1: matrix = new[] { 1d, 0, 0, 1, 0, n[0] }; break;
                case "scale" when n.Length is 1 or 2: matrix = new[] { n[0], 0, 0, n.Length == 1 ? n[0] : n[1], 0, 0 }; break;
                case "scalex" when n.Length == 1: matrix = new[] { n[0], 0, 0, 1d, 0, 0 }; break;
                case "scaley" when n.Length == 1: matrix = new[] { 1d, 0, 0, n[0], 0, 0 }; break;
                case "rotate" when n.Length == 1: matrix = new[] { Math.Cos(n[0]), Math.Sin(n[0]), -Math.Sin(n[0]), Math.Cos(n[0]), 0, 0 }; break;
                case "skew" when n.Length is 1 or 2: matrix = new[] { 1d, n.Length == 2 ? Math.Tan(n[1]) : 0, Math.Tan(n[0]), 1, 0, 0 }; break;
                case "skewx" when n.Length == 1: matrix = new[] { 1d, 0, Math.Tan(n[0]), 1, 0, 0 }; break;
                case "skewy" when n.Length == 1: matrix = new[] { 1d, Math.Tan(n[0]), 0, 1, 0, 0 }; break;
                default: throw new FormatException("Transform function has the wrong name or argument count.");
            }
            var a = result; var b = matrix;
            result = new[] { a[0]*b[0]+a[2]*b[1], a[1]*b[0]+a[3]*b[1], a[0]*b[2]+a[2]*b[3], a[1]*b[2]+a[3]*b[3],
                a[0]*b[4]+a[2]*b[5]+a[4], a[1]*b[4]+a[3]*b[5]+a[5] };
            var determinant = result[0]*result[3]-result[1]*result[2];
            var inverse11 = result[3] / determinant; var inverse12 = -result[1] / determinant;
            var inverse21 = -result[2] / determinant; var inverse22 = result[0] / determinant;
            if (result.Any(n => !Finite(n)) || !Finite(determinant) || determinant == 0 ||
                !Finite(inverse11) || !Finite(inverse12) || !Finite(inverse21) || !Finite(inverse22) ||
                !Finite(inverse11 * result[4] + inverse21 * result[5]) || !Finite(inverse12 * result[4] + inverse22 * result[5]))
                throw new FormatException("Transform must have a representable inverse.");
            offset = close + 1;
        }
        if (count == 0) throw new FormatException("A transform function is required.");
        return result;
    }

    internal static double[] PathMatrix(string path, double fraction, bool rotate)
    {
        if (!Finite(fraction) || fraction < 0 || fraction > 1 || path.Length > 16384) throw new FormatException("Motion path fraction/budget is invalid.");
        var tokens = Regex.Matches(path, @"[A-Za-z]|[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?");
        var residue = Regex.Replace(path, @"[A-Za-z]|[-+]?(?:\d*\.\d+|\d+\.?\d*)(?:[eE][-+]?\d+)?|[\s,]", "");
        if (residue.Length > 0 || tokens.Count > 4096) throw new FormatException("Invalid SVG motion path.");
        int i = 0; double x = 0, y = 0, startX = 0, startY = 0, lastX = 0, lastY = 0; char command = '\0', previous = '\0';
        var points = new List<double[]>();
        bool Letter() => i < tokens.Count && char.IsLetter(tokens[i].Value[0]);
        double Number() { if (i >= tokens.Count || Letter()) throw new FormatException("Missing SVG path coordinate."); var n = double.Parse(tokens[i++].Value, CultureInfo.InvariantCulture); if (!Finite(n) || Math.Abs(n) > 1e9) throw new FormatException("Motion path coordinate is outside budget."); return n; }
        void Add(double a, double b) { if (points.Count >= 8192 || !Finite(a) || !Finite(b)) throw new FormatException("Motion path segment budget exceeded."); points.Add(new[] { a, b }); }
        void Curve(double ax, double ay, double bx, double by, double ex, double ey) {
            double sx = x, sy = y; for (int n = 1; n <= 32; n++) { var t = n / 32d; var u = 1 - t; Add(u*u*u*sx+3*u*u*t*ax+3*u*t*t*bx+t*t*t*ex, u*u*u*sy+3*u*u*t*ay+3*u*t*t*by+t*t*t*ey); }
            lastX = bx; lastY = by; x = ex; y = ey;
        }
        while (i < tokens.Count) {
            if (Letter()) command = tokens[i++].Value[0]; else if (command == '\0' || char.ToUpperInvariant(command) == 'Z') throw new FormatException("Expected SVG path command.");
            var kind = char.ToUpperInvariant(command); if (points.Count == 0 && kind != 'M') throw new FormatException("Motion path must start with M."); bool relative = char.IsLower(command); double px = x, py = y;
            double X() => Number() + (relative ? px : 0); double Y() => Number() + (relative ? py : 0);
            switch (kind) {
                case 'M': if (points.Count > 0) throw new FormatException("Motion paths must be one continuous subpath."); x = X(); y = Y(); startX = x; startY = y; Add(x, y); command = relative ? 'l' : 'L'; break;
                case 'L': x = X(); y = Y(); Add(x, y); break;
                case 'H': x = X(); Add(x, y); break;
                case 'V': y = Y(); Add(x, y); break;
                case 'C': { var ax = X(); var ay = Y(); var bx = X(); var by = Y(); var ex = X(); var ey = Y(); Curve(ax, ay, bx, by, ex, ey); break; }
                case 'S': { var ax = previous is 'C' or 'S' ? 2*x-lastX : x; var ay = previous is 'C' or 'S' ? 2*y-lastY : y; var bx = X(); var by = Y(); var ex = X(); var ey = Y(); Curve(ax, ay, bx, by, ex, ey); break; }
                case 'Q': case 'T': { var ax = kind == 'Q' ? X() : previous is 'Q' or 'T' ? 2*x-lastX : x; var ay = kind == 'Q' ? Y() : previous is 'Q' or 'T' ? 2*y-lastY : y; var ex = X(); var ey = Y(); Curve(x+2*(ax-x)/3, y+2*(ay-y)/3, ex+2*(ax-ex)/3, ey+2*(ay-ey)/3, ex, ey); lastX = ax; lastY = ay; break; }
                case 'A': {
                    var rx = Math.Abs(Number()); var ry = Math.Abs(Number()); var angle = Number()*Math.PI/180; var large = Number(); var sweep = Number(); var ex = X(); var ey = Y();
                    if ((large != 0 && large != 1) || (sweep != 0 && sweep != 1)) throw new FormatException("Arc flags must be 0 or 1.");
                    if (rx == 0 || ry == 0 || ex == x && ey == y) { x = ex; y = ey; Add(x,y); break; }
                    var cos = Math.Cos(angle); var sin = Math.Sin(angle); var dx = (x-ex)/2; var dy = (y-ey)/2;
                    var tx = cos*dx+sin*dy; var ty = -sin*dx+cos*dy; var scale = tx*tx/(rx*rx)+ty*ty/(ry*ry);
                    if (scale > 1) { rx *= Math.Sqrt(scale); ry *= Math.Sqrt(scale); }
                    var factor = Math.Sqrt(Math.Max(0, (rx*rx*ry*ry-rx*rx*ty*ty-ry*ry*tx*tx)/(rx*rx*ty*ty+ry*ry*tx*tx))) * (large == sweep ? -1 : 1);
                    var cx = factor*rx*ty/ry; var cy = -factor*ry*tx/rx; var ox = cos*cx-sin*cy+(x+ex)/2; var oy = sin*cx+cos*cy+(y+ey)/2;
                    var begin = Math.Atan2((ty-cy)/ry,(tx-cx)/rx); var finish = Math.Atan2((-ty-cy)/ry,(-tx-cx)/rx); var delta = finish-begin;
                    if (sweep == 0 && delta > 0) delta -= 2*Math.PI; if (sweep == 1 && delta < 0) delta += 2*Math.PI;
                    for (int n = 1; n <= 64; n++) { var a = begin+delta*n/64; Add(ox+cos*rx*Math.Cos(a)-sin*ry*Math.Sin(a), oy+sin*rx*Math.Cos(a)+cos*ry*Math.Sin(a)); }
                    x = ex; y = ey; break;
                }
                case 'Z': x = startX; y = startY; Add(x,y); break;
                default: throw new FormatException("Unsupported SVG path command.");
            }
            if (points.Count == 0 || kind != 'M' && points.Count == 1) throw new FormatException("Motion path must start with M."); previous = kind;
        }
        if (points.Count < 2) throw new FormatException("Motion path needs a nonzero segment.");
        var lengths = new double[points.Count]; for (int n = 1; n < points.Count; n++) { var dx = points[n][0]-points[n-1][0]; var dy = points[n][1]-points[n-1][1]; lengths[n] = lengths[n-1]+Math.Sqrt(dx*dx+dy*dy); }
        var total = lengths[lengths.Length-1]; if (total <= 0 || !Finite(total)) throw new FormatException("Motion path length is invalid.");
        var distance = fraction*total; int at = 1; while (at < lengths.Length-1 && lengths[at] <= distance) at++; while (at > 1 && lengths[at] == lengths[at-1]) at--;
        var mix = (distance-lengths[at-1])/Math.Max(1e-12,lengths[at]-lengths[at-1]); var p = points[at-1]; var q = points[at];
        var theta = rotate ? Math.Atan2(q[1]-p[1],q[0]-p[0]) : 0;
        return new[] { Math.Cos(theta), Math.Sin(theta), -Math.Sin(theta), Math.Cos(theta), p[0]+(q[0]-p[0])*mix, p[1]+(q[1]-p[1])*mix };
    }
}
