using System.Diagnostics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

/// <summary>Opt-in startup timings and throttled slow-frame reporting, not an acceptance runner.</summary>
internal sealed class RenderSamplePerformanceLog : IDisposable
{
    private readonly Action<string, string, TimeSpan>? _previous;
    private readonly Action<string, string, TimeSpan> _sink;
    private readonly Action<string> _write;
    private readonly bool _verbose;
    private readonly bool _frameState;
    private readonly StreamWriter? _file;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan? _lastSlowFrame;
    private int _suppressed;
    internal RenderSamplePerformanceLog() : this(Console.WriteLine,
        string.Equals(Environment.GetEnvironmentVariable("MXUI_RENDER_TRACE"), "verbose", StringComparison.OrdinalIgnoreCase), DefaultEnabled(),
        Environment.GetEnvironmentVariable("MXUI_RENDER_TRACE_FILE"),
        string.Equals(Environment.GetEnvironmentVariable("MXUI_RENDER_TRACE"), "frames", StringComparison.OrdinalIgnoreCase)) { }

    internal RenderSamplePerformanceLog(Action<string> write, bool verbose = false, bool enabled = true, string? traceFile = null,
        bool frameState = false)
    {
        _write = write ?? throw new ArgumentNullException(nameof(write));
        if (enabled && !string.IsNullOrWhiteSpace(traceFile))
        {
            var path = traceFile == "1" ? Path.Combine(AppContext.BaseDirectory, "mxui-render-timing.log") : traceFile;
            _file = new StreamWriter(path, append: true) { AutoFlush = true };
            _write = _file.WriteLine; // File diagnostics must not block on the VS console pipe.
        }
        _verbose = verbose;
        _frameState = frameState;
        _previous = RenderPerformanceDiagnostics.Sink;
        _sink = Record;
        if (enabled) RenderPerformanceDiagnostics.Sink = _sink;
    }
    private static bool DefaultEnabled()
    {
        // F5 should have the same diagnostics policy as direct execution. Even
        // discarded WinExe output still pays per-callback timing/formatting costs.
        var trace = Environment.GetEnvironmentVariable("MXUI_RENDER_TRACE");
        return trace == "1" || string.Equals(trace, "verbose", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trace, "frames", StringComparison.OrdinalIgnoreCase);
    }
    private void Record(string stage, string subject, TimeSpan elapsed)
    {
        _previous?.Invoke(stage, subject, elapsed);
        // Only known, coarse lifecycle stages bypass throttling. New hot-path stages
        // must not flood VS's output pipe and stall the native UI thread.
        var lifecycle = stage is "Sample.Initialize" or "Sample.Create" or "Sample.Gallery" or "Sample.Page" or
            "Sample.Page.Create" or "Sample.Page.Attach" or "Sample.Page.Layout" or "Sample.Page.Detach" or
            "Sample.Page.Dispose" or "Surface.Mount" or "Surface.Unmount" or "Surface.Failed";
        var frame = stage is "Surface.FrameRequested" or "Surface.NativeExpose" or "Surface.FirstFrame" or "Surface.Frame" or
            "Gtk.Software.FrameQueued" or "Gtk.Software.WaitForDraw" or "Gtk.Software.Draw" or
            "Gtk.Software.NativeTarget" or "Gtk.Software.PresentFlush" or "Gtk.Software.PresentFailure" or
            "WinForms.Input.Message" or "WinForms.Input.Down" or "WinForms.Input.Up" or
            "WinForms.Input.Click" or "WinForms.Input.Capture" or "Sample.Navigation";
        if (_frameState && !lifecycle && !frame) return;
        if (!_verbose && !lifecycle && !(_frameState && frame))
        {
            if (elapsed.TotalMilliseconds < 32) return;
            if (_lastSlowFrame is { } last && _clock.Elapsed - last < TimeSpan.FromSeconds(2)) { _suppressed++; return; }
            _lastSlowFrame = _clock.Elapsed;
        }
        _write($"[Mxui.Render +{_clock.Elapsed.TotalMilliseconds:F0}ms] {stage}: {subject} {elapsed.TotalMilliseconds:F1}ms; suppressed slow frames={_suppressed}");
        _suppressed = 0;
    }
    public void Dispose()
    {
        if (ReferenceEquals(RenderPerformanceDiagnostics.Sink, _sink)) RenderPerformanceDiagnostics.Sink = _previous;
        _file?.Dispose();
    }
}
