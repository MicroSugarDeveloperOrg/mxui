using System.Text;
using System.Text.Json;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Bounded sample-only scalar aggregation. Nested scopes overlap; never sum their durations.</summary>
internal sealed class RenderSampleStageTimings
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private const int MaxSteps = 512, MaxCallSamples = 4096, MaxStages = 64;
    private int _dropped, _step = -1, _stepCount, _droppedSteps;
    private sealed class Entry
    {
        internal int Calls;
        internal double Total, Maximum;
        internal readonly List<double> CallSamples = new();
        internal readonly double[] StepTotals = new double[MaxSteps];
        internal readonly int[] StepCalls = new int[MaxSteps];
    }

    // Benchmark step includes routed input and all completed host frames before the next step.
    internal void BeginStep(int index)
    {
        if (index < 0 || index < MaxSteps && index != _stepCount)
            throw new ArgumentOutOfRangeException(nameof(index), "Measured steps must be recorded consecutively from zero.");
        if (index >= MaxSteps) { _step = -1; _droppedSteps++; return; }
        _step = index; _stepCount = Math.Max(_stepCount, index + 1);
    }

    internal void Record(string stage, TimeSpan elapsed)
    {
        var milliseconds = elapsed.TotalMilliseconds;
        if (string.IsNullOrEmpty(stage) || stage.Length > 80 || !double.IsFinite(milliseconds) || milliseconds < 0) return;
        if (!_entries.TryGetValue(stage, out var entry))
        {
            if (_entries.Count >= MaxStages) { _dropped++; return; }
            _entries.Add(stage, entry = new Entry());
        }
        entry.Calls++;
        entry.Total += milliseconds;
        entry.Maximum = Math.Max(entry.Maximum, milliseconds);
        if (entry.CallSamples.Count < MaxCallSamples) entry.CallSamples.Add(milliseconds);
        if (_step >= 0) { entry.StepTotals[_step] += milliseconds; entry.StepCalls[_step]++; }
    }

    private static double Percentile95(double[] sorted)
        => sorted.Length == 0 ? 0 : sorted[(int)Math.Ceiling(sorted.Length * .95) - 1];

    internal string ToJson(int measuredSteps)
    {
        if (measuredSteps <= 0) throw new ArgumentOutOfRangeException(nameof(measuredSteps));
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteNumber("measuredSteps", measuredSteps);
            writer.WriteBoolean("overlappingScopes", true);
            writer.WriteNumber("droppedSamples", _dropped);
            writer.WriteNumber("stageLimit", MaxStages);
            writer.WriteBoolean("stageSetComplete", _dropped == 0);
            writer.WriteNumber("recordedSteps", Math.Min(_stepCount, measuredSteps));
            writer.WriteNumber("droppedSteps", _droppedSteps);
            writer.WriteNumber("callSampleLimit", MaxCallSamples);
            var completeSteps = measuredSteps <= MaxSteps && _stepCount == measuredSteps && _droppedSteps == 0;
            writer.WriteBoolean("stepQuantilesComplete", completeSteps);
            writer.WriteString("stepIndexing", "zero-based measured benchmark steps; includes routed input and completed frames");
            writer.WriteStartArray("stages");
            foreach (var pair in _entries.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("stage", pair.Key);
                writer.WriteNumber("calls", pair.Value.Calls);
                writer.WriteNumber("totalMs", pair.Value.Total);
                writer.WriteNumber("meanPerStepMs", pair.Value.Total / measuredSteps);
                writer.WriteNumber("maxCallMs", pair.Value.Maximum);
                var calls = pair.Value.CallSamples.Order().ToArray();
                writer.WriteNumber("callQuantileSamples", calls.Length);
                writer.WriteNumber("omittedCallQuantileSamples", pair.Value.Calls - calls.Length);
                writer.WriteNumber("p95CallMs", Percentile95(calls));
                if (completeSteps)
                {
                    var totals = pair.Value.StepTotals.Take(Math.Min(measuredSteps, MaxSteps)).Order().ToArray();
                    writer.WriteNumber("p95StepTotalMs", Percentile95(totals));
                    writer.WriteNumber("maxStepTotalMs", totals[^1]);
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("slowestSteps");
            if (_stepCount > 0 && _entries.TryGetValue("Surface.Frame", out var frames))
                foreach (var step in Enumerable.Range(0, Math.Min(_stepCount, measuredSteps))
                    .Where(step => frames.StepCalls[step] > 0)
                    .OrderByDescending(step => frames.StepTotals[step]).ThenBy(step => step).Take(5))
                {
                    writer.WriteStartObject(); writer.WriteNumber("step", step);
                    writer.WriteNumber("cpuFrameTotalMs", frames.StepTotals[step]);
                    writer.WriteStartArray("stages");
                    foreach (var pair in _entries.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                        if (pair.Value.StepCalls[step] > 0)
                        {
                            writer.WriteStartObject(); writer.WriteString("stage", pair.Key);
                            writer.WriteNumber("calls", pair.Value.StepCalls[step]);
                            writer.WriteNumber("totalMs", pair.Value.StepTotals[step]); writer.WriteEndObject();
                        }
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
