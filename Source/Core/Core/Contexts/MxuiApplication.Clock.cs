using System.Diagnostics;

namespace MicroSugar.Mxui;

public abstract partial class MxuiApplication
{
    // Stopwatch ticks, including for virtual time. Explicit input timestamps keep their own origin.
    internal Func<long>? TimestampProvider { get; set; }

    [ThreadStatic] private static Func<long>? _sceneClock;

    internal static long Timestamp() => (_sceneClock ?? (SharedApplication as MxuiApplication)?.TimestampProvider)
        ?.Invoke() ?? Stopwatch.GetTimestamp();

    // A standalone headless scene can be pumped without an application. Never carry
    // its clock into another thread or into the caller after a synchronous frame.
    internal readonly struct ClockScope : IDisposable
    {
        private readonly Func<long>? _previous;
        internal ClockScope(Func<long> clock)
        {
            _previous = _sceneClock;
            _sceneClock = clock;
        }
        public void Dispose() => _sceneClock = _previous;
    }
}
