using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

// Detached curve construction. Linear legs are exact cubics; non-linear curves retain the
// legacy approximation and therefore MUST NOT acquire nonlinear ExactEasings capability.
internal static class WindowsCompositionCurve
{
    internal static double Total(IndependentDoubleAnimation request)
        => request.Delay.TotalSeconds + request.Duration.TotalSeconds * request.IterationCount * (request.AutoReverse ? 2 : 1);
    internal static double Value(IndependentDoubleAnimation request, double time)
    {
        if (time <= request.Delay.TotalSeconds) return request.From;
        if (time >= Total(request)) return request.AutoReverse ? request.From : request.To;
        var segment = (time - request.Delay.TotalSeconds) / request.Duration.TotalSeconds;
        return LegValue(request, segment - Math.Floor(segment), (int)Math.Floor(segment));
    }
    private static double LegValue(IndependentDoubleAnimation request, double t, int leg)
    {
        if (request.AutoReverse && leg % 2 != 0) t = 1 - t;
        return request.ValueAt(t);
    }
    /// <summary>The ends of the straight pieces of one leg.</summary>
    private static IEnumerable<double> Stops(IndependentDoubleAnimation request, double start, double end, int leg)
    {
        if (request.KeyFrames.Count > 0)
        {
            var reversed = request.AutoReverse && leg % 2 != 0;
            var count = request.KeyFrames.Count;
            for (var index = 0; index < count; index++)
            {
                var stop = reversed ? 1 - request.KeyFrames[count - 1 - index].Progress : request.KeyFrames[index].Progress;
                if (stop > start && stop < end) yield return stop;
            }
        }
        else if (request.Easing != CompositionEasing.Linear)
            for (var index = 1; index < 64; index++) yield return start + (end - start) * index / 64;
        yield return end;
    }
    internal static void EmitSegments(IndependentDoubleAnimation request, double offset, double duration,
        double phase, double factor, Action<double, float, float> cubic)
    {
        // Never span direction/reset boundaries, including a partial resumed leg. Bound work
        // by at most two periods in the caller, not by the potentially huge iteration count.
        var emitted = 0d;
        var leg = (int)Math.Floor(phase / request.Duration.TotalSeconds);
        var start = phase / request.Duration.TotalSeconds - leg;
        while (emitted < duration)
        {
            var length = Math.Min(duration - emitted, request.Duration.TotalSeconds * (1 - start));
            if (length <= 0) break;
            var end = Math.Min(1, start + length / request.Duration.TotalSeconds);
            var a = start;
            foreach (var b in Stops(request, start, end, leg))
            {
                var step = (b - a) * request.Duration.TotalSeconds;
                if (step <= 0) continue;
                var from = LegValue(request, a, leg); var to = LegValue(request, b, leg);
                cubic(offset + emitted + (a - start) * request.Duration.TotalSeconds, (float)(from * factor), (float)((to - from) * factor / step));
                a = b;
            }
            emitted += length; leg++; start = 0;
        }
    }
}
