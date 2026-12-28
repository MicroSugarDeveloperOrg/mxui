using System.Runtime.InteropServices;
using System.Threading;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

/// <summary>One-shot, monitor-specific vertical-blank scheduling. Native waits run on a
/// cancellable worker; UI callbacks are posted, never executed by that worker. No drawing device.</summary>
public sealed class WindowsDisplayFrameClock : IDisposable
{
    private readonly Action<Action> _post;
    private readonly Func<nint, string> _output;
    private readonly Func<string, WaitHandle, bool> _wait;
    private readonly Action? _close;
    private readonly VerticalBlank? _native;
    private readonly WindowsTimerResolution.Scope _compatibilityTimer;
    public bool IsDisplaySynchronized => _native?.IsSynchronized ?? false;
    public Exception? SynchronizationError => _native?.LastError;
    public RenderSurfaceFrameEventArgs? FrameTiming { get; private set; }
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly ManualResetEvent _cancel = new(false);
    private Thread? _worker;
    private Request? _pending;
    private bool _disposed;
    private sealed class Request(string output, Action frame, Action<Exception> failed)
    {
        internal string Output { get; } = output;
        internal Action? Frame = frame;
        internal Action<Exception>? Failed = failed;
        internal void Clear() { Frame = null; Failed = null; }
    }
    public WindowsDisplayFrameClock(Action<Action> post)
    {
        _post = post ?? throw new ArgumentNullException(nameof(post));
        _compatibilityTimer = new WindowsTimerResolution.Scope(WindowsTimerResolution.Shared);
        var native = _native = new VerticalBlank(EnterCompatibilityTimer, ExitCompatibilityTimer);
        _output = VerticalBlank.Output; _wait = native.Wait; _close = native.Dispose;
    }
    internal WindowsDisplayFrameClock(Action<Action> post, Func<nint, string> output,
        Func<string, WaitHandle, bool> wait, WindowsTimerResolution? timerResolution = null)
    {
        _post = post; _output = output; _wait = wait;
        _compatibilityTimer = new WindowsTimerResolution.Scope(timerResolution ?? WindowsTimerResolution.Shared);
    }
    internal void EnterCompatibilityTimer()
    {
        lock (_gate)
        {
            if (_disposed || _pending is null) return;
            _compatibilityTimer.SetActive(true);
        }
    }
    internal void ExitCompatibilityTimer() => _compatibilityTimer.SetActive(false);
    public bool IsPending { get { lock (_gate) return _pending is not null; } }
    public void RequestFrame(nint window, Action frame, Action<Exception> failed)
    {
        if (frame is null) throw new ArgumentNullException(nameof(frame));
        if (failed is null) throw new ArgumentNullException(nameof(failed));
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsDisplayFrameClock));
            if (_pending is not null) return;
        }
        string output;
        try { output = _output(window); }
        catch (Exception error) { failed(error); return; }
        lock (_gate)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(WindowsDisplayFrameClock));
            if (_pending is not null) return;
            _pending = new(output, frame, failed);
            if (_worker is null)
            {
                _worker = new Thread(Run) { IsBackground = true, Name = "Mxui display clock" };
                try { _worker.Start(); }
                catch { _worker = null; _pending.Clear(); _pending = null; throw; }
            }
            _wake.Set();
        }
    }
    public void CancelFrame()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pending?.Clear(); _pending = null; _cancel.Set();
            _compatibilityTimer.SetActive(false);
        }
    }
    private void Run()
    {
        try
        {
            while (true)
            {
                _wake.WaitOne();
                Request? request;
                lock (_gate)
                {
                    if (_disposed) return;
                    request = _pending;
                    if (request is null) continue;
                    // Reset only after the previous native wait has returned. A new UI request
                    // must not erase cancellation of an older request on a disconnected output.
                    _cancel.Reset();
                }
                Exception? failure = null;
                try { if (!_wait(request.Output, _cancel)) continue; }
                catch (Exception error) { failure = error; }
                var errorToDeliver = failure;
                var timing = RenderSurfaceFrameEventArgs.MonotonicNow();
                try { _post(() => Deliver(request, errorToDeliver, timing)); }
                catch { lock (_gate) { if (ReferenceEquals(_pending, request)) _pending = null; request.Clear(); } }
            }
        }
        finally { _compatibilityTimer.Dispose(); _close?.Invoke(); _wake.Dispose(); _cancel.Dispose(); }
    }
    private void Deliver(Request request, Exception? error, RenderSurfaceFrameEventArgs timing)
    {
        Action? frame; Action<Exception>? failed;
        lock (_gate)
        {
            if (_disposed || !ReferenceEquals(request, _pending)) return;
            _pending = null; frame = request.Frame; failed = request.Failed; request.Clear();
            FrameTiming = timing;
        }
        if (error is null) frame?.Invoke(); else failed?.Invoke(error);
        bool idle;
        lock (_gate) { idle = _pending is null; }
        if (idle) _compatibilityTimer.SetActive(false);
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true; _pending?.Clear(); _pending = null;
            _compatibilityTimer.Dispose();
            _cancel.Set(); _wake.Set();
            // No UI-thread Join: cancel is included in the kernel wait itself.
            if (_worker is null) { _close?.Invoke(); _wake.Dispose(); _cancel.Dispose(); }
        }
    }
    private sealed unsafe class VerticalBlank : IDisposable
    {
        private readonly Action _enterCompatibility;
        private readonly Action _exitCompatibility;
        private uint _adapter, _source;
        private string? _output;
        private string? _failedOutput;
        private Exception? _lastError;
        private int _synchronized;
        internal VerticalBlank(Action enterCompatibility, Action exitCompatibility)
        {
            _enterCompatibility = enterCompatibility;
            _exitCompatibility = exitCompatibility;
        }
        internal bool IsSynchronized => Volatile.Read(ref _synchronized) != 0;
        internal Exception? LastError => Volatile.Read(ref _lastError);
        internal static string Output(nint window)
        {
            var info = new Monitor { Size = sizeof(Monitor) };
            if (!GetMonitorInfoW(MonitorFromWindow(window, 2), ref info)) throw new InvalidOperationException("Cannot resolve the window's display output.");
            return new string(info.Device);
        }
        // Without 1 ms timer resolution, WaitOne(16) sleeps ~31 ms at Windows' default tick.
        // Raise resolution only while actively using the compatibility clock (never on vsync).
        // See https://github.com/microsoft/microsoft-ui-xaml/issues/12073
        private bool WaitCompatibility(WaitHandle cancelled)
        {
            _enterCompatibility();
            var signaled = cancelled.WaitOne(16);
            if (signaled) _exitCompatibility();
            return !signaled;
        }
        internal bool Wait(string output, WaitHandle cancelled)
        {
            // Remote/headless adapters may not implement the KMT wait. Keep ordinary UI
            // rendering functional with explicit clock diagnostics, never switch renderers.
            if (_failedOutput == output) return WaitCompatibility(cancelled);
            try
            {
                var ready = WaitCore(output, cancelled);
                if (ready)
                {
                    _exitCompatibility();
                    _failedOutput = null; Volatile.Write(ref _lastError, null); Volatile.Write(ref _synchronized, 1);
                }
                return ready;
            }
            catch (Exception error)
            {
                Dispose(); _failedOutput = output;
                Volatile.Write(ref _lastError, error); Volatile.Write(ref _synchronized, 0);
                return WaitCompatibility(cancelled);
            }
        }
        private bool WaitCore(string output, WaitHandle cancelled)
        {
            if (_adapter == 0 || _output != output)
            {
                Dispose();
                var dc = CreateDCW(null, output, null, 0);
                if (dc == 0) throw new InvalidOperationException("Cannot open the selected display output.");
                try
                {
                    var open = new OpenAdapter { Dc = dc };
                    Check(D3DKMTOpenAdapterFromHdc(ref open));
                    _adapter = open.Adapter; _source = open.Source; _output = output;
                }
                finally { DeleteDC(dc); }
            }
            var wait = new WaitForBlank { Adapter = _adapter, Source = _source, Count = 1 };
            var handle = cancelled.SafeWaitHandle.DangerousGetHandle();
            wait.Objects[0] = IntPtr.Size == 4 ? unchecked((uint)handle.ToInt32()) : unchecked((ulong)handle.ToInt64());
            var status = D3DKMTWaitForVerticalBlankEvent2(ref wait);
            if (cancelled.WaitOne(0)) return false;
            if (status < 0) { Dispose(); Check(status); }
            return true;
        }
        private static void Check(int status)
        { if (status < 0) throw new InvalidOperationException($"Display synchronization failed (NTSTATUS 0x{status:X8})."); }
        public void Dispose()
        {
            if (_adapter != 0) { var close = _adapter; _adapter = 0; D3DKMTCloseAdapter(ref close); }
            _output = null;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Monitor
        { internal int Size; internal int L,T,R,B, WL,WT,WR,WB; internal uint Flags; internal fixed char Device[32]; }
        [StructLayout(LayoutKind.Sequential)] private struct OpenAdapter
        { internal nint Dc; internal uint Adapter, LuidLow; internal int LuidHigh; internal uint Source; }
        [StructLayout(LayoutKind.Sequential)] private struct WaitForBlank
        { internal uint Adapter, Device, Source, Count; internal fixed ulong Objects[8]; }
        [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorInfoW(nint monitor, ref Monitor info);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern nint CreateDCW(string? driver, string device, string? output, nint mode);
        [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteDC(nint dc);
        [DllImport("gdi32.dll")] private static extern int D3DKMTOpenAdapterFromHdc(ref OpenAdapter adapter);
        [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint adapter);
        [DllImport("gdi32.dll")] private static extern int D3DKMTWaitForVerticalBlankEvent2(ref WaitForBlank wait);
    }
}
