using System.Diagnostics;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Optional UI-thread performance sink. Disabled by default; no per-control subscriptions.</summary>
public static class RenderPerformanceDiagnostics
{
    private static readonly object Gate = new();
    private static volatile Action<RenderPerformanceSample>[] _observers = Array.Empty<Action<RenderPerformanceSample>>();
    /// <summary>Optional runtime counter, e.g. GC.GetAllocatedBytesForCurrentThread on .NET.
    /// Unavailable counters remain explicitly unavailable, rather than reporting zero allocations.</summary>
    public static Func<long>? AllocationCounter { get; set; }
    public static IDisposable Subscribe(Action<RenderPerformanceSample> observer)
    {
        if (observer is null) throw new ArgumentNullException(nameof(observer));
        lock (Gate) _observers = _observers.Concat(new[] { observer }).ToArray();
        return new Subscription(observer);
    }
    private sealed class Subscription(Action<RenderPerformanceSample> observer) : IDisposable
    {
        private Action<RenderPerformanceSample>? _observer = observer;
        public void Dispose() { lock (Gate) { if (_observer is null) return; var index=Array.IndexOf(_observers,_observer); if(index>=0) _observers=_observers.Where((_,i)=>i!=index).ToArray(); _observer=null; } }
    }
    public static Action<string, string, TimeSpan>? Sink { get; set; }
    /// <summary>Whether a sink or observer is active. Guard diagnostic-only subject formatting with this check.</summary>
    public static bool IsEnabled => Sink is not null || _observers.Length != 0;
    /// <summary>One occurrence, without a duration or allocation measurement. Legacy sinks receive zero elapsed time;
    /// typed observers distinguish occurrences through RenderPerformanceSample.IsCounter.</summary>
    public static void Count(string stage, string subject)
    {
        var sink = Sink; var observers = _observers;
        if (sink is null && observers.Length == 0) return;
        try { sink?.Invoke(stage, subject, TimeSpan.Zero); } catch { }
        if (observers.Length == 0) return;
        var sample = new RenderPerformanceSample(stage, subject, TimeSpan.Zero, null, Environment.CurrentManagedThreadId) { IsCounter = true };
        foreach (var observer in observers) try { observer(sample); } catch { }
    }
    public static Scope Begin(string stage, string subject)
    {
        var sink = Sink; var observers = _observers;
        return sink is null && observers.Length == 0 ? default : new(stage, subject, sink, observers);
    }
    /// <summary>Opt-in generated-factory phase recorder. Statements retain their original order.
    /// Samples are inclusive operation costs, including synchronous callbacks; they are not additive
    /// with enclosing template, layout, or style samples.</summary>
    public sealed class FactoryPhases : IDisposable
    {
        private readonly string _subject;
        private Scope _scope;
        private string? _phase;
        private bool _disposed;
        public FactoryPhases(string subject) => _subject = subject;
        public void Switch(string phase)
        {
            if (_disposed || phase == _phase) return;
            _scope.Dispose();
            _phase = phase;
            _scope = Begin(phase, _subject);
        }
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scope.Dispose();
        }
    }

    public readonly struct Scope : IDisposable
    {
        // The ordinary disabled path copies only one null reference. Full timing
        // state is allocated only for explicitly enabled diagnostic measurements.
        private readonly Measurement? _measurement;
        internal Scope(string stage, string subject, Action<string, string, TimeSpan>? sink, Action<RenderPerformanceSample>[] listeners)
            => _measurement = new Measurement(stage, subject, sink, listeners);
        public void Dispose() => _measurement?.Dispose();
    }

    private sealed class Measurement
    {
        private readonly string _stage, _subject;
        private readonly Action<string, string, TimeSpan>? _sink;
        private readonly long _start;
        private readonly Action<RenderPerformanceSample>[] _listeners;
        private readonly Func<long>? _allocations;
        private readonly long _allocated;
        private readonly int _thread;
        internal Measurement(string stage, string subject, Action<string, string, TimeSpan>? sink, Action<RenderPerformanceSample>[] listeners)
        {
            _stage = stage; _subject = subject; _sink = sink; _listeners=listeners;
            _start = sink is null && listeners.Length==0 ? 0 : Stopwatch.GetTimestamp();
            _allocations = listeners.Length==0 ? null : AllocationCounter;
            _thread=_allocations is null ? 0 : Environment.CurrentManagedThreadId;
            try { _allocated = _allocations?.Invoke() ?? 0; } catch { _allocated=0; _allocations=null; }
        }
        public void Dispose()
        {
            if (_start == 0) return;
            var end = Stopwatch.GetTimestamp();
            var elapsed = TimeSpan.FromSeconds((end - _start) / (double)Stopwatch.Frequency);
            try { _sink?.Invoke(_stage, _subject, elapsed); }
            catch { /* Diagnostics must never interrupt rendering or cleanup. */ }
            if (_listeners.Length == 0) return;
            long? allocated=null;
            if (_allocations is not null && _thread==Environment.CurrentManagedThreadId) try { allocated=Math.Max(0,_allocations()-_allocated); } catch { }
            var sample=new RenderPerformanceSample(_stage,_subject,elapsed,allocated,Environment.CurrentManagedThreadId)
                { StartTimestamp = _start, EndTimestamp = end };
            foreach(var observer in _listeners) try { observer(sample); } catch { }
        }
    }
}

public readonly record struct RenderPerformanceSample(string Stage, string Subject, TimeSpan Elapsed, long? AllocatedBytes, int ThreadId)
{
    /// <summary>An occurrence count, not a timing. Duration/timestamps are zero and allocation is unavailable.</summary>
    public bool IsCounter { get; init; }
    /// <summary>Monotonic Stopwatch ticks within this process; divide differences by Stopwatch.Frequency.
    /// Zero for manually constructed samples without a recorded interval. Observers receive samples at scope completion.</summary>
    public long StartTimestamp { get; init; }
    /// <summary>End of the measured work, before diagnostic callbacks; not a display/GPU completion acknowledgement.</summary>
    public long EndTimestamp { get; init; }
}
