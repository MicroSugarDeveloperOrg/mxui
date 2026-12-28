using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Shared, backend-independent sampling rule for immutable linear-gradient stops.</summary>
public static class LinearGradientSampler
{
    /// <summary>Samples <paramref name="gradient"/> at a normalized axis position.</summary>
    public static Color Sample(LinearGradientBrush gradient, double position)
    {
        if (gradient is null) throw new ArgumentNullException(nameof(gradient));
        return Sample(gradient.GradientStops, position);
    }

    /// <summary>Samples a sorted, non-empty stop sequence.</summary>
    public static Color Sample(IReadOnlyList<GradientStop> stops, double position)
    {
        if (stops is null) throw new ArgumentNullException(nameof(stops));
        if (stops.Count == 0) throw new ArgumentException("At least one gradient stop is required.", nameof(stops));
        if (double.IsNaN(position)) position = 0;
        position = position < 0 ? 0 : position > 1 ? 1 : position;
        var upper = 0;
        // Advancing through equal stops selects the right-hand color at an exact hard edge.
        while (upper < stops.Count && stops[upper].Offset <= position) upper++;
        var from = upper == 0 ? stops[0].Color : stops[upper - 1].Color;
        if (upper == stops.Count) return from;
        var to = stops[upper].Color;
        var start = upper == 0 ? 0d : stops[upper - 1].Offset;
        var end = stops[upper].Offset;
        if (end <= start) return from;
        var amount = (position - start) / (end - start);
        return Color.FromArgb(
            Interpolate(from.A, to.A, amount), Interpolate(from.R, to.R, amount),
            Interpolate(from.G, to.G, amount), Interpolate(from.B, to.B, amount));
    }

    private static byte Interpolate(byte from, byte to, double amount)
        => (byte)Math.Round(from + (to - from) * amount, MidpointRounding.AwayFromZero);
}
