// Preset values adapted from ThinkingOrbs (MIT). See ThinkingOrbs.LICENSE.txt.
using static System.Math;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>The status or activity represented by a thinking orb.</summary>
public enum ThinkingOrbDesign
{
    Working, Searching, Solving, Listening, Connecting, Weaving, Composing, Breathing, Shaping
}

/// <summary>Two independently tuned dot densities, speeds and default diameters.</summary>
public enum ThinkingOrbSize { Regular, Small }

internal sealed class ThinkingOrbPreset
{
    private ThinkingOrbPreset(double side, double speed, double countScale, double radiusScale)
    {
        Side = side;
        Speed = speed;
        CountScale = countScale;
        RadiusScale = radiusScale;
    }

    internal double Side { get; }
    internal double Speed { get; }
    internal double CountScale { get; }
    internal double RadiusScale { get; }
    internal double ScanMultiplier { get; private set; }
    internal double BandMultiplier { get; private set; }
    internal double WobbleMultiplier { get; private set; }
    internal (int Ring, OrbPoint3 Point, double Longitude)[] LatitudeDots { get; private set; } = [];
    internal OrbPoint3[] GhostDirections { get; private set; } = [];
    internal OrbPoint3[] Nodes { get; private set; } = [];
    internal int Lanes { get; private set; }
    internal int Segments { get; private set; }
    internal int OrbitCount { get; private set; }
    internal int SignalCount { get; private set; }
    internal int StrandCount { get; private set; }

    private static readonly ThinkingOrbPreset[,] Presets = CreatePresets();

    internal static ThinkingOrbPreset For(ThinkingOrbDesign design, ThinkingOrbSize size) => Presets[(int)design, (int)size];
    internal static int Round(double value) => (int)Floor(value + .5);

    private static ThinkingOrbPreset[,] CreatePresets()
    {
        var presets = new ThinkingOrbPreset[9, 2];
        Add(ThinkingOrbDesign.Working, new(64, 1.885, 1, 1), new(20, 3.9, .238, 2.4));
        Add(ThinkingOrbDesign.Searching, new(64, 2.015, .42, 1.15) { ScanMultiplier = 4.08 },
            new(20, 2.665, .105, 1.75) { ScanMultiplier = 4.335 });
        Add(ThinkingOrbDesign.Solving, new(64, 1.82, .35, 1.05), new(20, 1.95, .088, 1.9));
        Add(ThinkingOrbDesign.Listening, new(64, 4.388, .341, 1), new(20, 3.998, .105, 1.6));
        Add(ThinkingOrbDesign.Connecting, new(64, 3.315, 1.35, .95), new(20, 6.63, .25, 1.52));
        Add(ThinkingOrbDesign.Weaving, new(64, 1.625, .5, 1), new(20, 2.75, .1125, 1.36));
        Add(ThinkingOrbDesign.Composing, new(64, 2.34, .25, .85) { BandMultiplier = 3.9, WobbleMultiplier = 1 },
            new(20, 3.12, .051, 1.073) { BandMultiplier = 4.94, WobbleMultiplier = 1 });
        Add(ThinkingOrbDesign.Breathing, new(64, 3.24, .25, .956) { BandMultiplier = 3.627, WobbleMultiplier = .368 },
            new(20, 3.78, .028, 1.622) { BandMultiplier = 3.968, WobbleMultiplier = .565 });
        Add(ThinkingOrbDesign.Shaping, new(64, 2.405, .702, .395), new(20, 2.08, .53, 1.011));
        return presets;

        void Add(ThinkingOrbDesign design, ThinkingOrbPreset regular, ThinkingOrbPreset small)
        {
            regular.Prepare(design);
            small.Prepare(design);
            presets[(int)design, 0] = regular;
            presets[(int)design, 1] = small;
        }
    }

    private void Prepare(ThinkingOrbDesign design)
    {
        switch (design)
        {
            case ThinkingOrbDesign.Working:
                OrbitCount = Count(12);
                Segments = Count(40);
                break;
            case ThinkingOrbDesign.Searching:
                LatitudeDots = CreateLatitudeDots(17, 44);
                break;
            case ThinkingOrbDesign.Solving:
            case ThinkingOrbDesign.Listening:
                LatitudeDots = CreateLatitudeDots(15, 40);
                break;
            case ThinkingOrbDesign.Connecting:
                Nodes = FibonacciDirections(Count(30));
                SignalCount = Count(5);
                break;
            case ThinkingOrbDesign.Weaving:
                GhostDirections = FibonacciDirections(Count(150));
                StrandCount = Count(52);
                break;
            case ThinkingOrbDesign.Composing:
                GhostDirections = FibonacciDirections(Count(150));
                goto case ThinkingOrbDesign.Breathing;
            case ThinkingOrbDesign.Breathing:
                Lanes = Max(1, Round(LatticeCount(5) * BandMultiplier));
                Segments = LatticeCount(88);
                break;
        }
    }

    private int Count(int count) => Max(1, Round(count * CountScale));
    private int LatticeCount(int count) => Max(2, Round(count * Sqrt(CountScale)));

    private (int, OrbPoint3, double)[] CreateLatitudeDots(int ringCount, int longitudeDensity)
    {
        int rings = LatticeCount(ringCount);
        int density = LatticeCount(longitudeDensity);
        var dots = new List<(int, OrbPoint3, double)>();
        for (int ring = 0; ring <= rings; ring++)
        {
            double lat = -PI / 2 + (double)ring / rings * PI;
            double ringRadius = Cos(lat);
            double y = Sin(lat);
            int count = Max(1, Round(Abs(ringRadius) * density));
            for (int i = 0; i < count; i++)
            {
                double lon = (double)i / count * 2 * PI;
                dots.Add((ring, new(ringRadius * Cos(lon), y, ringRadius * Sin(lon)), lon));
            }
        }
        return dots.ToArray();
    }

    private static OrbPoint3[] FibonacciDirections(int count)
    {
        var points = new OrbPoint3[count];
        double goldenAngle = PI * (3 - Sqrt(5));
        for (int i = 0; i < count; i++)
        {
            double y = 1 - (2 * (i + .5)) / count;
            double radius = Sqrt(1 - y * y);
            double angle = i * goldenAngle;
            points[i] = new(radius * Cos(angle), y, radius * Sin(angle));
        }
        return points;
    }
}

internal readonly record struct OrbPoint3(double X, double Y, double Z)
{
    internal double Length() => Sqrt(X * X + Y * Y + Z * Z);
    public static OrbPoint3 operator *(OrbPoint3 point, double scale) => new(point.X * scale, point.Y * scale, point.Z * scale);
}
