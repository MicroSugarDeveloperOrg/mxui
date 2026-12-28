// Animation formulas adapted from ThinkingOrbs and Jakub Antalik's thinking-orbs (MIT).
// See ThinkingOrbs.LICENSE.txt.
using static System.Math;

namespace MicroSugar.Mxui.DrawControls;

internal readonly record struct ThinkingOrbDot(double X, double Y, double Z, double Radius, double White, double Alpha, int Order);
internal readonly record struct ThinkingOrbLine(double X1, double Y1, double X2, double Y2, double White, double Alpha, double Width);

/// <summary>Builds a reusable draw list in the selected preset's point space.</summary>
internal sealed class ThinkingOrbGeometry
{
    private const double Turn = 2 * PI;
    private readonly List<ThinkingOrbDot> _dots = new();
    private readonly List<ThinkingOrbLine> _lines = new();
    private static readonly Comparison<ThinkingOrbDot> DepthOrder = static (a, b) =>
        a.Z == b.Z ? a.Order.CompareTo(b.Order) : a.Z.CompareTo(b.Z);
    private (OrbPoint3[] Nodes, OrbPoint3[] Projected)? _network;
    private double _minimumRadius;
    private (ThinkingOrbDesign Design, ThinkingOrbSize Size, double Time)? _key;

    internal IReadOnlyList<ThinkingOrbDot> Dots => _dots;
    internal IReadOnlyList<ThinkingOrbLine> Lines => _lines;

    internal void Build(ThinkingOrbDesign design, ThinkingOrbSize size, double time)
    {
        if (_key == (design, size, time)) return;
        _key = (design, size, time);
        _dots.Clear();
        _lines.Clear();
        var preset = ThinkingOrbPreset.For(design, size);
        _minimumRadius = design == ThinkingOrbDesign.Shaping ? .25 : .3;
        if (double.IsNaN(time) || double.IsInfinity(time)) time = 0;
        switch (design)
        {
            case ThinkingOrbDesign.Working: Orbits(preset, time); break;
            case ThinkingOrbDesign.Searching: Search(preset, time); break;
            case ThinkingOrbDesign.Solving: Solve(preset, time); break;
            case ThinkingOrbDesign.Listening: Listen(preset, time); break;
            case ThinkingOrbDesign.Connecting: Connect(preset, time); break;
            case ThinkingOrbDesign.Weaving: Weave(preset, time); break;
            case ThinkingOrbDesign.Composing: Ribbon(preset, time, faceOn: false); break;
            case ThinkingOrbDesign.Breathing: Ribbon(preset, time, faceOn: true); break;
            case ThinkingOrbDesign.Shaping: Morph(preset, time); break;
        }
        _dots.Sort(DepthOrder);
    }

    private static double Fraction(double x) => x - Floor(x);
    private static double Hash(double a, double b) => Fraction(Sin(a * 12.9898 + b * 78.233) * 43758.5453);
    private static double Mix(double a, double b, double amount) => a + (b - a) * amount;
    private static double Smooth(double value) => value * value * (3 - 2 * value);
    private static double RadiusScale(ThinkingOrbPreset preset) => Pow(preset.Side / 300, .6);

    private static double Noise(double x, double y)
    {
        double ix = Floor(x), iy = Floor(y);
        double fx = Smooth(x - ix), fy = Smooth(y - iy);
        double a = Hash(ix, iy), b = Hash(ix + 1, iy), c = Hash(ix, iy + 1), d = Hash(ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    private void AddDot(OrbPoint3 point, double radius, double white, double alpha = 1)
    {
        if (alpha >= .02)
            _dots.Add(new(point.X, point.Y, point.Z, Max(_minimumRadius, radius), white, alpha, _dots.Count));
    }

    private readonly struct Projector(double side, double yaw, double tilt, double scale = 1)
    {
        private readonly double _center = side / 2;
        private readonly double _sy = Sin(yaw), _cy = Cos(yaw), _st = Sin(tilt), _ct = Cos(tilt);

        internal OrbPoint3 Project(OrbPoint3 point)
        {
            double x = point.X * _cy + point.Z * _sy;
            double z = -point.X * _sy + point.Z * _cy;
            double y = point.Y * _ct - z * _st;
            return new(_center + x * scale, _center - y * scale, point.Y * _st + z * _ct);
        }
    }

    private void Orbits(ThinkingOrbPreset preset, double time)
    {
        double radius = preset.Side / 2 * .82;
        double scale = RadiusScale(preset) * preset.RadiusScale;
        var camera = new Projector(preset.Side, time * .12, .3);
        for (int i = 0; i < preset.OrbitCount; i++)
        {
            double h1 = Hash(i, 1.7), h2 = Hash(i, 5.2), h3 = Hash(i, 8.9);
            double orbitRadius = radius * (.45 + .52 * h1);
            double azimuth = h1 * Turn;
            double inclination = Acos(2 * h2 - 1);
            double nx = Sin(inclination) * Cos(azimuth), ny = Cos(inclination), nz = Sin(inclination) * Sin(azimuth);
            double length = Max(1e-6, Sqrt(ny * ny + nx * nx));
            double ux = -ny / length, uy = nx / length;
            double vx = -nz * uy, vy = nz * ux, vz = nx * uy - ny * ux;
            double speed = (.25 + .55 * h3) * (h3 > .5 ? 1 : -1);
            for (int k = 0; k < preset.Segments; k++)
            {
                var ghost = At((double)k / preset.Segments * Turn);
                double depth = (ghost.Z / orbitRadius + 1) / 2;
                AddDot(ghost, .9 * scale, .72, .5 * (.4 + .6 * depth));
            }
            for (int k = 0; k < 3; k++)
            {
                var particle = At(time * speed + (double)k / 3 * Turn + h2 * 6);
                double depth = (particle.Z / orbitRadius + 1) / 2;
                AddDot(particle, (1.2 + 1.6 * depth) * scale, .3 - .22 * depth);
            }

            OrbPoint3 At(double angle)
            {
                double c = Cos(angle), s = Sin(angle);
                return camera.Project(new OrbPoint3(ux * c + vx * s, uy * c + vy * s, vz * s) * orbitRadius);
            }
        }
    }

    private void Search(ThinkingOrbPreset preset, double time)
    {
        double scale = RadiusScale(preset);
        var camera = new Projector(preset.Side, time * .5, .4 + .06 * Sin(time * .35), preset.Side / 2 * .82);
        double scan = time * (.5 + 1.2 * preset.ScanMultiplier);
        foreach (var (_, point, longitude) in preset.LatitudeDots)
        {
            var projected = camera.Project(point);
            double depth = (projected.Z + 1) / 2;
            double phase = longitude + time * .5 - scan;
            double angle = Atan2(Sin(phase), Cos(phase));
            double boost = Exp(-angle * angle / .18) * Max(0, projected.Z);
            double radius = ((.6 + 1.7 * depth) * preset.RadiusScale + boost) * scale;
            AddDot(projected, radius, .62 - .54 * depth, .45 + .55 * Min(1, boost));
        }
    }

    private readonly record struct SolveMove(int Axis, double LowerBound, double Angle);
    private static readonly SolveMove[] SolveMoves = CreateSolveMoves();

    private static SolveMove[] CreateSolveMoves()
    {
        var moves = new SolveMove[14];
        for (int i = 0; i < moves.Length; i++)
        {
            int axis = Min(2, (int)Floor(Hash(i, 2.3) * 3));
            double lo = -1 + .5 * Min(3, Floor(Hash(i, 5.9) * 4));
            moves[i] = new(axis, lo, (Hash(i, 7.7) < .5 ? 1 : -1) * PI / 2);
        }
        return moves;
    }

    private void Solve(ThinkingOrbPreset preset, double time)
    {
        const double slotLength = .42;
        int count = SolveMoves.Length;
        double duration = 2 * count * slotLength + 1.2;
        double cycle = time % duration;
        if (cycle < 0) cycle += duration;
        int slot = (int)Floor(cycle / slotLength);
        int active = slot < count ? slot : 2 * count - 1 - slot;
        double progress = 1 - Pow(1 - Min(1, (cycle - slot * slotLength) / slotLength / .7), 3);
        double activeAmount = slot < count ? progress : 1 - progress;
        // All points use the same rotation angles. Calculate each one once per frame.
        if (slot >= 2 * count) active = -1;
        var camera = new Projector(preset.Side, time * .55, .35 + .1 * Sin(time * .9), preset.Side / 2 * .82);
        double scale = RadiusScale(preset) * preset.RadiusScale;
        double activeCos = active < 0 ? 1 : Cos(SolveMoves[active].Angle * activeAmount);
        double activeSin = active < 0 ? 0 : Sin(SolveMoves[active].Angle * activeAmount);
        foreach (var (_, point, _) in preset.LatitudeDots)
        {
            double x = point.X, y = point.Y, z = point.Z;
            bool highlight = false;
            for (int i = 0; i <= active; i++)
            {
                if (i == active && activeAmount <= 0) continue;
                var move = SolveMoves[i];
                double coordinate = move.Axis == 0 ? x : move.Axis == 1 ? y : z;
                if (coordinate < move.LowerBound || coordinate >= move.LowerBound + .5) continue;
                // Use the same cos(π/2) as the upstream solver to preserve its band boundaries.
                double c = i == active ? activeCos : 6.123233995736766e-17;
                double s = i == active ? activeSin : Sign(move.Angle);
                highlight |= i == active;
                switch (move.Axis)
                {
                    case 0: (y, z) = (y * c - z * s, y * s + z * c); break;
                    case 1: (x, z) = (x * c + z * s, -x * s + z * c); break;
                    default: (x, y) = (x * c - y * s, x * s + y * c); break;
                }
            }
            var projected = camera.Project(new(x, y, z));
            double depth = (projected.Z + 1) / 2;
            AddDot(projected, (.6 + 1.7 * depth + (highlight ? .3 : 0)) * scale, .62 - .54 * depth - (highlight ? .14 : 0));
        }
    }

    private void Listen(ThinkingOrbPreset preset, double time)
    {
        double radius = preset.Side / 2 * .874;
        double scale = RadiusScale(preset) * preset.RadiusScale;
        var camera = new Projector(preset.Side, time * .18, .38);
        int lastRing = -1;
        double wave = 0, crest = 0;
        foreach (var (ring, point, _) in preset.LatitudeDots)
        {
            if (ring != lastRing)
            {
                lastRing = ring;
                wave = .62 * Sin(time * 2.1 - ring * .52) + .38 * Sin(time * 1.27 + ring * .83);
                crest = Max(0, wave);
            }
            var projected = camera.Project(point * (radius * (.88 + .105 * wave)));
            double depth = (projected.Z / radius + 1) / 2;
            AddDot(projected, (.6 + 1.7 * depth) * (1 + .4 * crest) * scale, .66 - .56 * depth - .1 * crest);
        }
    }

    private void Connect(ThinkingOrbPreset preset, double time)
    {
        var camera = new Projector(preset.Side, time * .12, .32, preset.Side / 2 * .8);
        double scale = RadiusScale(preset);
        double nodeScale = scale * preset.RadiusScale;
        int count = preset.Nodes.Length;
        if (_network is not { } network || network.Nodes.Length < count)
            _network = network = (new OrbPoint3[count], new OrbPoint3[count]);
        var (nodes, projectedNodes) = network;
        for (int i = 0; i < count; i++)
        {
            var original = preset.Nodes[i];
            var point = new OrbPoint3(
                original.X + .3 * (Noise(i * .31 + 9, time * .24) - .5) * 2,
                original.Y + .3 * (Noise(i * .53 + 27, time * .21) - .5) * 2,
                original.Z + .3 * (Noise(i * .77 + 55, time * .27) - .5) * 2);
            nodes[i] = point * (1 / point.Length());
            projectedNodes[i] = camera.Project(nodes[i]);
        }
        const double threshold = .72;
        for (int i = 0; i < count; i++)
        {
            var a = projectedNodes[i];
            for (int j = i + 1; j < count; j++)
            {
                var first = nodes[i];
                var second = nodes[j];
                double distance = new OrbPoint3(first.X - second.X, first.Y - second.Y, first.Z - second.Z).Length();
                if (distance >= threshold) continue;
                var b = projectedNodes[j];
                double depth = ((a.Z + b.Z) / 2 + 1) / 2;
                double alpha = (1 - distance / threshold) * (.3 + .55 * depth);
                if (alpha >= .02) _lines.Add(new(a.X, a.Y, b.X, b.Y, .42, alpha, Max(.6, .8 * scale)));
            }
            double nodeDepth = (a.Z + 1) / 2;
            double pulse = 1 + .25 * Sin(time * 1.4 + i * 2.7);
            AddDot(a, (1.4 + 1.8 * nodeDepth) * pulse * nodeScale, .55 - .45 * nodeDepth);
        }
        for (int signal = 0; signal < preset.SignalCount; signal++)
        {
            double position = time * .55 + signal * 7.31;
            double segment = Floor(position);
            int a = (int)Floor(Hash(segment, signal * 3.1 + 1.7) * count);
            int b = (int)Floor(Hash(segment, signal * 5.7 + 4.2) * count);
            if (a == b) continue;
            double f = Fraction(position);
            var first = nodes[a];
            var second = nodes[b];
            var point = new OrbPoint3(Mix(first.X, second.X, f), Mix(first.Y, second.Y, f), Mix(first.Z, second.Z, f));
            var projected = camera.Project(point * (1 / Max(1e-6, point.Length())));
            double depth = (projected.Z + 1) / 2;
            AddDot(projected, (1.4 * 1.5 + 1.8 * depth) * nodeScale, .05, .5 + .5 * depth);
        }
    }

    private void AddGhostSphere(ThinkingOrbPreset preset, Projector camera, double radius)
    {
        double dotRadius = .8 * RadiusScale(preset);
        foreach (var point in preset.GhostDirections)
        {
            var projected = camera.Project(point * radius);
            double depth = (projected.Z / radius + 1) / 2;
            AddDot(projected, dotRadius, .78, .1 + .22 * depth);
        }
    }

    private void Weave(ThinkingOrbPreset preset, double time)
    {
        double radius = preset.Side / 2 * .76;
        double scale = RadiusScale(preset) * preset.RadiusScale;
        var camera = new Projector(preset.Side, time * .4, .3);
        AddGhostSphere(preset, camera, radius);
        for (int strand = 0; strand < 3; strand++)
        {
            double phase = (double)strand / 3 * Turn;
            for (int i = 0; i < preset.StrandCount; i++)
            {
                double u = (Fraction((double)i / preset.StrandCount + time * .045) * 2 - 1) * .96;
                double angle = u * PI * 3 + phase;
                double weave = 1 + .075 * Sin(u * PI * 3 * 2 + phase * 2 + time * .8);
                double r = Sqrt(Max(0, 1 - u * u)) * radius * weave;
                var projected = camera.Project(new(Cos(angle) * r, u * radius * weave, Sin(angle) * r));
                double depth = (projected.Z / radius + 1) / 2;
                double fade = Min(1, (1 - Abs(u)) / .1);
                AddDot(projected, (1.2 + 1.8 * depth) * scale, .55 - .45 * depth, fade * (.45 + .55 * depth));
            }
        }
    }

    private void Ribbon(ThinkingOrbPreset preset, double time, bool faceOn)
    {
        double radius = preset.Side / 2 * .78;
        double scale = RadiusScale(preset) * preset.RadiusScale;
        const double cameraTilt = .3;
        var camera = new Projector(preset.Side, 0, cameraTilt);
        AddGhostSphere(preset, camera, radius);
        double planeTilt = faceOn ? -cameraTilt : .55;
        double vY = Cos(planeTilt), vZ = Sin(planeTilt);
        double baseRadius = faceOn ? radius / (1 + .85 * .23 * preset.WobbleMultiplier) : radius;
        double middle = (preset.Lanes - 1) / 2d;
        for (int lane = 0; lane < preset.Lanes; lane++)
        {
            double laneOffset = (lane - middle) * .075;
            double edge = Abs(lane - middle) / Max(1, middle);
            for (int i = 0; i < preset.Segments; i++)
            {
                double angle = (double)i / preset.Segments * Turn;
                double wobble = (.16 * Sin(angle * 3 - time * 1.7 + lane * .22) + .07 * Sin(angle * 5 + time * 1.1)) * preset.WobbleMultiplier;
                double r = baseRadius * (faceOn ? 1 + wobble : 1);
                double offset = faceOn ? laneOffset : laneOffset + wobble;
                double sin = Sin(angle);
                var point = new OrbPoint3(Cos(angle), vY * sin - vZ * offset, vZ * sin + vY * offset);
                var projected = camera.Project(point * (r / point.Length()));
                double depth = (projected.Z / radius + 1) / 2;
                AddDot(projected, (1.1 + 1.7 * depth) * (1 - .25 * edge) * scale,
                    .52 - .44 * depth + .18 * edge, .4 + .6 * depth);
            }
        }
    }

    private const int OutlineSamples = 160;
    private static readonly Point[][] Outlines = CreateOutlines();
    private Point[]? _outline;
    private double[]? _outlineLengths;

    private static Point[][] CreateOutlines()
    {
        var triangle = new Point[] { new(0, -.26), new(.24, .16), new(-.24, .16) };
        var square = new Point[] { new(0, -.2), new(.2, -.2), new(.2, .2), new(-.2, .2), new(-.2, -.2) };
        var outlines = new[] { new Point[OutlineSamples], SamplePolygon(triangle), SamplePolygon(square) };
        for (int i = 0; i < OutlineSamples; i++)
        {
            double angle = -PI / 2 + (double)i / OutlineSamples * Turn;
            outlines[0][i] = new(Cos(angle) * .24, Sin(angle) * .24);
        }
        return outlines;
    }

    private static double Distance(Point a, Point b)
    {
        double x = a.X - b.X, y = a.Y - b.Y;
        return Sqrt(x * x + y * y);
    }

    private static Point[] SamplePolygon(Point[] vertices)
    {
        double total = 0;
        var lengths = new double[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
            total += lengths[i] = Distance(vertices[i], vertices[(i + 1) % vertices.Length]);
        var points = new Point[OutlineSamples];
        int segment = 0;
        double traversed = 0;
        for (int i = 0; i < points.Length; i++)
        {
            double target = (double)i / points.Length * total;
            while (segment < vertices.Length - 1 && target > traversed + lengths[segment])
                traversed += lengths[segment++];
            var a = vertices[segment];
            var b = vertices[(segment + 1) % vertices.Length];
            double f = Min(1, (target - traversed) / lengths[segment]);
            points[i] = new(Mix(a.X, b.X, f), Mix(a.Y, b.Y, f));
        }
        return points;
    }

    private void Morph(ThinkingOrbPreset preset, double time)
    {
        const double hold = 1.4, transition = .9, spread = 1.45;
        const double segmentLength = hold + transition;
        double cycle = time % (segmentLength * Outlines.Length);
        if (cycle < 0) cycle += segmentLength * Outlines.Length;
        int shape = (int)Floor(cycle / segmentLength);
        double local = cycle - shape * segmentLength;
        double amount = local <= hold ? 0 : Smooth((local - hold) / transition);
        var from = Outlines[shape];
        var to = Outlines[(shape + 1) % Outlines.Length];
        var outline = _outline ??= new Point[OutlineSamples];
        var lengths = _outlineLengths ??= new double[OutlineSamples];
        for (int i = 0; i < OutlineSamples; i++)
            outline[i] = new(Mix(from[i].X, to[i].X, amount) * spread, Mix(from[i].Y, to[i].Y, amount) * spread);
        double total = 0;
        for (int i = 0; i < OutlineSamples; i++)
            total += lengths[i] = Distance(outline[i], outline[(i + 1) % OutlineSamples]);

        int count = Max(6, ThinkingOrbPreset.Round(34 * preset.CountScale));
        double radius = Max(.35, .021 * preset.RadiusScale * 1.35 * spread * preset.Side);
        double pulse = 1 + .02 * Sin(local * 3.1);
        double center = preset.Side / 2;
        int segment = 0;
        double traversed = 0;
        for (int i = 0; i < count; i++)
        {
            double target = (double)i / count * total;
            while (segment < OutlineSamples - 1 && traversed + lengths[segment] < target)
                traversed += lengths[segment++];
            var a = outline[segment];
            var b = outline[(segment + 1) % OutlineSamples];
            double f = lengths[segment] == 0 ? 0 : Min(1, (target - traversed) / lengths[segment]);
            AddDot(new(center + Mix(a.X, b.X, f) * pulse * preset.Side,
                center + Mix(a.Y, b.Y, f) * pulse * preset.Side, 0), radius, .1);
        }
    }
}
