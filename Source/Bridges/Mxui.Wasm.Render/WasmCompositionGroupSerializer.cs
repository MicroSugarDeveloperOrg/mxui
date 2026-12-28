using System.Globalization;
using System.Text;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Wasm.Rendering;

// Fixed-schema primitive wire format; no runtime type discovery or reflection serializer.
internal static class WasmCompositionGroupSerializer
{
    internal static string Easing(CompositionEasing easing) => easing switch {
        CompositionEasing.EaseIn => "cubic-bezier(.55,.085,.68,.53)",
        CompositionEasing.EaseOut => "cubic-bezier(.25,.46,.45,.94)",
        CompositionEasing.EaseInOut => "cubic-bezier(.455,.03,.515,.955)", _ => "linear" };
    internal static string? Frames(IndependentDoubleAnimation animation)
    {
        if (animation.KeyFrames.Count == 0) return null;
        var buffer = new StringBuilder("[");
        foreach (var frame in animation.KeyFrames)
        {
            if (buffer.Length > 1) buffer.Append(',');
            buffer.Append('[').Append(Number(frame.Progress)).Append(',').Append(Number(frame.Value)).Append(']');
        }
        return buffer.Append(']').ToString();
    }

    internal static string Serialize(IndependentCompositionAnimationGroup group)
    {
        var buffer = new StringBuilder("[");
        foreach (var curve in group.Animations)
        {
            if (buffer.Length > 1) buffer.Append(',');
            var baseline = group.Baselines.First(value => value.Property == curve.Property).Value;
            buffer.Append("{\"name\":\"").Append(curve.Property.Name).Append("\",\"from\":").Append(Number(curve.From))
                .Append(",\"to\":").Append(Number(curve.To)).Append(",\"duration\":").Append(Number(curve.Duration.TotalMilliseconds))
                .Append(",\"delay\":").Append(Number(curve.Delay.TotalMilliseconds)).Append(",\"count\":").Append(curve.IterationCount.ToString(CultureInfo.InvariantCulture))
                .Append(",\"reverse\":").Append(curve.AutoReverse ? "true" : "false").Append(",\"hold\":").Append(curve.HoldFinalValue ? "true" : "false")
                .Append(",\"easing\":\"").Append(Easing(curve.Easing)).Append("\",\"baseline\":").Append(Number(baseline));
            if (Frames(curve) is { } frames) buffer.Append(",\"frames\":").Append(frames);
            buffer.Append('}');
        }
        return buffer.Append(']').ToString();
    }
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
