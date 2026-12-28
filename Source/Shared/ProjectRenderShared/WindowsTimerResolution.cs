using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.NativeWindows;

/// <summary>
/// Process-wide reference-counted 1 ms Windows timer resolution request.
/// Windows falls back to Sleep(16) / WaitOne(16) when a display-synchronized clock is unavailable;
/// at the default ~15.6 ms system tick those waits sleep ~31 ms (~30 FPS).
/// Raise resolution only while a frame loop actively needs the fallback clock and always restore on stop.
/// See https://github.com/microsoft/microsoft-ui-xaml/issues/12073
/// </summary>
internal sealed class WindowsTimerResolution
{
    private readonly object _gate = new object();
    private readonly Action _begin;
    private readonly Action _end;
    private int _active;

    internal static WindowsTimerResolution Shared { get; } = CreateShared();

    internal WindowsTimerResolution(Action begin, Action end)
    {
        _begin = begin ?? throw new ArgumentNullException(nameof(begin));
        _end = end ?? throw new ArgumentNullException(nameof(end));
    }

    internal int ActiveCount { get { lock (_gate) return _active; } }
    internal bool IsRaised { get { lock (_gate) return _active > 0; } }

    internal void Acquire()
    {
        lock (_gate)
        {
            if (_active == 0) _begin();
            _active++;
        }
    }

    internal void Release()
    {
        lock (_gate)
        {
            if (_active == 0) return;
            _active--;
            if (_active == 0) _end();
        }
    }

    internal void ReleaseAll()
    {
        lock (_gate)
        {
            if (_active == 0) return;
            _active = 0;
            _end();
        }
    }

    /// <summary>Per-window/per-clock idempotent lease over a shared <see cref="WindowsTimerResolution"/>.</summary>
    internal sealed class Scope : IDisposable
    {
        private readonly object _gate = new object();
        private readonly WindowsTimerResolution _owner;
        private bool _held;

        internal Scope(WindowsTimerResolution owner)
        {
            _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        }

        internal bool IsHeld { get { lock (_gate) return _held; } }

        internal void SetActive(bool active)
        {
            lock (_gate)
            {
                if (_held == active) return;
                if (active)
                {
                    _owner.Acquire();
                    _held = true;
                }
                else
                {
                    _held = false;
                    _owner.Release();
                }
            }
        }

        public void Dispose() => SetActive(false);
    }

    /// <summary>Probes the compositor clock on each animation start (not cached, so display changes
    /// and remote-desktop switches are picked up) and gates timer resolution raises.</summary>
    internal sealed class FallbackController : IDisposable
    {
        private readonly object _gate = new object();
        private readonly Func<bool> _isClockAvailable;
        private readonly Scope _scope;
        private bool _active;

        internal FallbackController(Func<bool> isClockAvailable, WindowsTimerResolution resolution)
        {
            _isClockAvailable = isClockAvailable ?? throw new ArgumentNullException(nameof(isClockAvailable));
            _scope = new Scope(resolution);
        }

        internal bool IsHeld => _scope.IsHeld;

        internal void SetActive(bool active)
        {
            lock (_gate)
            {
                if (!active)
                {
                    _active = false;
                    _scope.SetActive(false);
                    return;
                }
                if (_active) return;
                _active = true;
                if (_isClockAvailable()) return;
                _scope.SetActive(true);
            }
        }

        public void Dispose() => SetActive(false);
    }

    private static WindowsTimerResolution CreateShared()
    {
        var raised = false;
        var instance = new WindowsTimerResolution(
            () =>
            {
                try
                {
                    if (timeBeginPeriod(1) == 0) raised = true;
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            },
            () =>
            {
                if (!raised) return;
                raised = false;
                try { timeEndPeriod(1); }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            });
        AppDomain.CurrentDomain.ProcessExit += (_, _) => instance.ReleaseAll();
        return instance;
    }

    /// <summary>Probes without waiting whether Windows exposes a functioning compositor clock
    /// (absent on Windows 10, or fails immediately with errors such as 0xC01E0006 in some display
    /// configurations). Both WAIT_OBJECT_0 (0) and WAIT_TIMEOUT (0x102) mean the clock is healthy.</summary>
    internal static bool ProbeCompositorClock()
    {
        const uint WaitObject0 = 0;
        const uint WaitTimeout = 0x102;
        try
        {
            var result = DCompositionWaitForCompositorClock(0, IntPtr.Zero, 0);
            return result == WaitObject0 || result == WaitTimeout;
        }
        catch (EntryPointNotFoundException) { return false; }
        catch (DllNotFoundException) { return false; }
    }

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint timeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", ExactSpelling = true)]
    private static extern uint timeEndPeriod(uint milliseconds);

    [DllImport("dcomp.dll", ExactSpelling = true)]
    private static extern uint DCompositionWaitForCompositorClock(uint count, IntPtr handles, uint timeout);
}
