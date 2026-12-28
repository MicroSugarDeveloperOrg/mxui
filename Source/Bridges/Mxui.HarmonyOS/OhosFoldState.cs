using System.Globalization;

namespace MicroSugar.Mxui.HarmonyOS;

/// <summary>What the system reports about a foldable screen and where one window is on it. All values are pixels of the
/// display in its current orientation, except creases that are not <see cref="Oriented"/>.</summary>
internal sealed class OhosFoldState
{
    private enum Axis { Folded, Flat, Half }

    private readonly int _status;
    private readonly Rect[] _creases;

    /// <summary>API 20 reports the creases for the current orientation. The older call has one fixed orientation.</summary>
    private bool Oriented { get; }
    private Size Display { get; }
    private Point Origin { get; }

    private OhosFoldState(int status, bool oriented, Size display, Point origin, Rect[] creases)
        => (_status, Oriented, Display, Origin, _creases) = (status, oriented, display, origin, creases);

    /// <summary>Reads "status,oriented,displayWidth,displayHeight,windowLeft,windowTop" and four numbers for each crease.
    /// Null means that the system told nothing, as on a device without a fold.</summary>
    internal static OhosFoldState? Parse(string? report)
    {
        if (string.IsNullOrEmpty(report)) return null;
        var parts = report.Split(',');
        var values = new double[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]) || !double.IsFinite(values[i]))
                return null;
        if (values.Length < 6 || (values.Length - 6) % 4 != 0 || values[2] <= 0 || values[3] <= 0) return null;
        var creases = new List<Rect>();
        for (int i = 6; i < values.Length; i += 4)
            if (values[i + 2] > 0 && values[i + 3] > 0) creases.Add(new Rect(values[i], values[i + 1], values[i + 2], values[i + 3]));
        return new((int)values[0], values[1] != 0, new Size(values[2], values[3]), new Point(values[4], values[5]), creases.ToArray());
    }

    /// <summary>The creases inside a window of this size, in its logical coordinates.</summary>
    internal WindowLayoutFeature[] Features(int widthPx, int heightPx, double density)
    {
        var (first, second) = Axes(_status);
        var screen = new Rect(0, 0, Display.Width, Display.Height);
        var visible = new List<Rect>();
        foreach (var crease in _creases)
            if (Orient(crease) is { } placed && WindowEnvironmentSnapshot.Intersect(placed, screen) is { IsEmpty: false } shown) visible.Add(shown);

        var window = new Rect(0, 0, widthPx, heightPx);
        var features = new List<WindowLayoutFeature>();
        for (int i = 0; i < visible.Count && i < 2; i++)
        {
            // A screen that shows one crease shows the one whose axis is open.
            var axis = visible.Count == 1 ? first != Axis.Folded ? first : second : i == 0 ? first : second;
            if (axis == Axis.Folded) continue;
            var bounds = WindowEnvironmentSnapshot.Intersect(visible[i].Offset(-Origin.X, -Origin.Y), window);
            if (bounds.IsEmpty) continue;
            WindowDivisionAxis? division = axis == Axis.Flat ? null
                : visible[i].Height > visible[i].Width ? WindowDivisionAxis.Vertical : WindowDivisionAxis.Horizontal;
            features.Add(new(new Rect(bounds.X / density, bounds.Y / density, bounds.Width / density, bounds.Height / density), division,
                Posture: axis == Axis.Flat ? WindowFoldPosture.Flat : WindowFoldPosture.HalfOpened)
            {
                // The region is what the system asks applications to keep free of controls, not only the line itself.
                ReserveDivisionBounds = division is not null
            });
        }
        return features.ToArray();
    }

    // A crease crosses the whole screen, so its length tells for which orientation the system described it.
    private Rect? Orient(Rect crease)
    {
        if (Oriented) return crease;
        bool vertical = crease.Height > crease.Width;
        double length = vertical ? crease.Height : crease.Width;
        double here = Math.Abs(length - (vertical ? Display.Height : Display.Width));
        double turned = Math.Abs(length - (vertical ? Display.Width : Display.Height));
        if (Math.Min(here, turned) > length * 0.05) return null; // It belongs to the other screen of the device.
        return here <= turned ? crease : new Rect(crease.Y, crease.X, crease.Height, crease.Width);
    }

    // display.FoldStatus. A device with one axis only uses the first three.
    private static (Axis First, Axis Second) Axes(int status) => status switch
    {
        1 => (Axis.Flat, Axis.Folded),
        3 => (Axis.Half, Axis.Folded),
        11 => (Axis.Flat, Axis.Flat),
        12 => (Axis.Folded, Axis.Flat),
        13 => (Axis.Half, Axis.Flat),
        21 => (Axis.Flat, Axis.Half),
        22 => (Axis.Folded, Axis.Half),
        23 => (Axis.Half, Axis.Half),
        _ => (Axis.Folded, Axis.Folded)
    };
}
