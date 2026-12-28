using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.Apple;

internal static class AppleGradientStops
{
    internal static IReadOnlyList<GradientStop> Sample(IReadOnlyList<GradientStop> stops)
    {
        // Core Animation interpolates in a different color space from Software. For every axial or
        // radial span, linearly sample sRGB bytes (and alpha) at most 16 channel levels apart.
        // An 8-bit channel therefore needs at most 16 subdivisions, or 15 extra stops per span.
        // Preserve coincident stops in order so sharp transitions stay sharp.
        const int maxChannelStep = 16;
        List<GradientStop>? sampled = null;
        for (var i = 1; i < stops.Count; i++)
        {
            var from = stops[i - 1];
            var to = stops[i];
            var delta = Math.Max(Math.Max(Math.Abs(from.Color.R - to.Color.R), Math.Abs(from.Color.G - to.Color.G)),
                Math.Max(Math.Abs(from.Color.B - to.Color.B), Math.Abs(from.Color.A - to.Color.A)));
            var divisions = (delta + maxChannelStep - 1) / maxChannelStep;
            if (divisions > 1 && to.Offset > from.Offset)
            {
                if (sampled is null)
                {
                    sampled = new List<GradientStop>(stops.Count + divisions - 1);
                    for (var preceding = 0; preceding < i; preceding++) sampled.Add(stops[preceding]);
                }
                for (var j = 1; j < divisions; j++)
                {
                    var fraction = (double)j / divisions;
                    var position = from.Offset + (to.Offset - from.Offset) * fraction;
                    if (position > from.Offset && position < to.Offset)
                    {
                        var color = Color.FromArgb(
                            Interpolate(from.Color.A, to.Color.A, fraction),
                            Interpolate(from.Color.R, to.Color.R, fraction),
                            Interpolate(from.Color.G, to.Color.G, fraction),
                            Interpolate(from.Color.B, to.Color.B, fraction));
                        sampled.Add(new GradientStop(position, color));
                    }
                }
            }
            sampled?.Add(to);
        }
        return sampled ?? stops;
    }

    private static byte Interpolate(byte from, byte to, double fraction)
        => (byte)Math.Round(from + (to - from) * fraction, MidpointRounding.AwayFromZero);
}
