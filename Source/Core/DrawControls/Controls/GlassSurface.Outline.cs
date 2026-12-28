namespace MicroSugar.Mxui.DrawControls;

public sealed partial class GlassSurface
{
    // The signed interior distance of a convex rounded rectangle is the least
    // clearance to any supporting line. Axis normals cover the four straight
    // segments. Each intervening quadrant belongs to one quarter ellipse.
    private sealed class Outline
    {
        private readonly double _width, _height;
        private readonly CornerRadius _r;

        internal Outline(double width, double height, CornerRadius r)
        {
            _width = width;
            _height = height;
            // Match DrawingPath: a zero semi-axis makes the corner square.
            double Axis(double a, double b) => a > 0 && b > 0 ? a : 0;
            r = new CornerRadius(Axis(r.TopLeft, r.TopLeftY), Axis(r.TopRight, r.TopRightY),
                Axis(r.BottomRight, r.BottomRightY), Axis(r.BottomLeft, r.BottomLeftY),
                Axis(r.TopLeftY, r.TopLeft), Axis(r.TopRightY, r.TopRight),
                Axis(r.BottomRightY, r.BottomRight), Axis(r.BottomLeftY, r.BottomLeft));
            double horizontal = Math.Max(r.TopLeft + r.TopRight, r.BottomLeft + r.BottomRight);
            double vertical = Math.Max(r.TopLeftY + r.BottomLeftY, r.TopRightY + r.BottomRightY);
            _r = r.Scale(Math.Min(1, Math.Min(width / horizontal, height / vertical)));
        }

        internal (double Distance, double X, double Y) Nearest(double x, double y)
        {
            var dx = Math.Min(x, _width - x);
            var dy = Math.Min(y, _height - y);
            double d = Math.Min(dx, dy);
            double nx = dx < dy ? Math.Sign(_width / 2 - x) : 0;
            double ny = dx < dy ? 0 : Math.Sign(_height / 2 - y);
            Corner(x, y, _r.TopLeft, _r.TopLeftY, 1, 1);
            Corner(_width - x, y, _r.TopRight, _r.TopRightY, -1, 1);
            Corner(x, _height - y, _r.BottomLeft, _r.BottomLeftY, 1, -1);
            Corner(_width - x, _height - y, _r.BottomRight, _r.BottomRightY, -1, -1);
            return (d, nx, ny);

            void Corner(double u, double v, double a, double b, int sx, int sy)
            {
                if (a == 0 || (u >= a && v >= b)) return;
                var swapped = b > a;
                if (swapped) { (a, b) = (b, a); (u, v) = (v, u); }
                double ex = a - u, ey = b - v;
                if (ex <= 0) return;

                double cosine, sine;
                if (a == b)
                {
                    if (ey <= 0) return;
                    var length = Math.Sqrt(ex * ex + ey * ey);
                    cosine = ex / length;
                    sine = ey / length;
                }
                else
                {
                    // For t = tan(angle), the clearance derivative has the sign
                    // of ex*t - ey - (a²-b²)*t/sqrt(a²+b²*t²). It is convex for
                    // t >= 0. Only a zero on its increasing branch is a minimum.
                    double delta = a * a - b * b;
                    double low = 0;
                    if (delta > ex * a)
                    {
                        var q = Math.Pow(delta * a * a / ex, 2d / 3);
                        low = Math.Sqrt(Math.Max(0, q - a * a)) / b;
                    }
                    double Slope(double t) => ex * t - ey - delta * t / Math.Sqrt(a * a + b * b * t * t);
                    if (Slope(low) >= 0) return;
                    var high = (ey + delta / b) / ex;
                    for (int i = 0; i < 40; i++)
                    {
                        var mid = (low + high) / 2;
                        if (Slope(mid) < 0) low = mid; else high = mid;
                    }
                    cosine = 1 / Math.Sqrt(1 + high * high);
                    sine = high * cosine;
                }
                var distance = Math.Sqrt(a * a * cosine * cosine + b * b * sine * sine)
                    - ex * cosine - ey * sine;
                if (distance >= d) return;
                d = distance;
                nx = sx * (swapped ? sine : cosine);
                ny = sy * (swapped ? cosine : sine);
            }
        }

        // Up to the medial axis the original tangent remains the nearest one,
        // so the clearance grows by exactly the travel along its normal.
        internal double Available(double x, double y, double nx, double ny, double d, double requested)
        {
            bool BeforeAxis(double t) => Nearest(x + t * nx, y + t * ny).Distance >= d + t - 1e-10;
            if (BeforeAxis(requested)) return requested;
            double lo = 0, hi = requested;
            for (int i = 0; i < 26; ++i)
            {
                double mid = (lo + hi) / 2;
                if (BeforeAxis(mid)) lo = mid; else hi = mid;
            }
            return lo;
        }
    }
}
