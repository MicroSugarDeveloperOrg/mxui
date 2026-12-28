using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Platform;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public unsafe sealed class WindowsInputPaneObservationTests
{
    private static nint _callback;
    private static int _adviseHr, _releases, _unadvises;
    private static uint _cookie;
    private static bool _inCall, _releasedTooEarly;
    private static Action? _during; // Window messages dispatched while a COM call waits.
    private static int _locationHr;
    private static InputPaneRect _location;
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Location(nint self, InputPaneRect* rect) { *rect = _location; Dispatch(); return _locationHr; }
    private static void Dispatch()
    { if (_during is not { } during) return; _during = null; _inCall = true; during(); _inCall = false; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Advise(nint self, nint hwnd, nint callback, uint* cookie)
    {
        _inCall = true; _callback = callback;
        var rect = new InputPaneRect { Left = 100, Top = 900, Right = 1600, Bottom = 1200 };
        var show = (delegate* unmanaged[Stdcall]<nint, InputPaneRect*, int, int>)(*(nint**)callback)[3];
        show(callback, &rect, 1); *cookie = 42; _inCall = false; return _adviseHr;
    }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int Unadvise(nint self, uint cookie)
    { _unadvises++; _cookie = cookie; Dispatch(); return 0; }
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint Release(nint self) { _releases++; _releasedTooEarly |= _inCall; return 0; }
    private sealed class Pane : IDisposable
    {
        private readonly nint* _table = (nint*)NativeMemory.AllocZeroed(7, (nuint)sizeof(nint));
        private readonly nint* _self = (nint*)NativeMemory.AllocZeroed(1, (nuint)sizeof(nint));
        internal nint Pointer => (nint)_self;
        internal Pane()
        {
            _releases = _unadvises = _adviseHr = 0; _cookie = 0; _releasedTooEarly = _inCall = false;
            _locationHr = 0; _location = default; _during = null;
            _table[2] = (nint)(delegate* unmanaged[Stdcall]<nint, uint>)&Release;
            _table[4] = (nint)(delegate* unmanaged[Stdcall]<nint, nint, nint, uint*, int>)&Advise;
            _table[5] = (nint)(delegate* unmanaged[Stdcall]<nint, uint, int>)&Unadvise;
            _table[6] = (nint)(delegate* unmanaged[Stdcall]<nint, InputPaneRect*, int>)&Location;
            *_self = (nint)_table;
        }
        public void Dispose() { NativeMemory.Free(_table); NativeMemory.Free(_self); }
    }
    [TestMethod]
    public void ScreenGeometryScalesClipsAndKeepsVisibilitySeparateFromOverlap()
    {
        var state = new WindowsInputPaneState(); var content = new Rect(0, 0, 1000, 700);
        Assert.IsNull(state.Visible); Assert.IsNull(state.Project(content, Point.Zero, 1));
        state.Set(true, new() { Left = 100, Top = 900, Right = 1600, Bottom = 1200 });
        Assert.AreEqual(new Rect(0, 500, 1000, 200), state.Project(content, new Point(100, 150), 1.5));
        Assert.AreEqual(new Rect(0, 468, 1000, 200), state.Project(content, new Point(100, 198), 1.5)); // 32 logical pixels of custom chrome.
        Assert.AreEqual(Rect.Zero, state.Project(content, new Point(3000, 150), 1.5)); Assert.AreEqual(true, state.Visible);
        state.Set(false); Assert.AreEqual(false, state.Visible); Assert.AreEqual(Rect.Zero, state.Project(content, Point.Zero, 1));
        state.Set(true, new() { Right = -1 }); Assert.IsNull(state.Visible);
        Assert.IsNull(state.Project(content, Point.Zero, 0));
    }
    [TestMethod]
    public void GeneratedCallbackPublishesAndUnsubscribesExactlyOnce()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); using var pane = new Pane(); var changes = 0;
        using var observation = new WindowsInputPaneObservation(window, 0, () => changes++); observation.Attach(pane.Pointer);
        Assert.AreEqual(true, observation.State.Visible); Assert.AreEqual(1, changes);
        new WindowsInputPaneCallback(observation, -1).Hiding(0);
        Assert.AreEqual(true, observation.State.Visible); Assert.AreEqual(1, changes);
        var hide = (delegate* unmanaged[Stdcall]<nint, int, int>)(*(nint**)_callback)[4];
        Assert.AreEqual(0, hide(_callback, 0)); Assert.AreEqual(false, observation.State.Visible); Assert.AreEqual(2, changes);
        window.OnActivated(EventArgs.Empty); Assert.AreEqual(false, observation.State.Visible); // Successful empty Location.
        _location = new() { Right = 100, Bottom = 200 };
        window.OnActivated(EventArgs.Empty); Assert.AreEqual(true, observation.State.Visible);
        _locationHr = unchecked((int)0x80004005);
        window.OnActivated(EventArgs.Empty); Assert.IsNull(observation.State.Visible);
        _locationHr = 0; _location.Right = -1;
        window.OnActivated(EventArgs.Empty); Assert.IsNull(observation.State.Visible);
        observation.Dispose(); observation.Dispose(); Assert.AreEqual(1, _unadvises); Assert.AreEqual((uint)42, _cookie); Assert.AreEqual(1, _releases);
        Assert.IsNull(observation.State.Visible);
    }
    [TestMethod]
    public void SynchronousDisposalAndFailedAdviseRetireTheTransferredLease()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window();
        using (var pane = new Pane())
        {
            WindowsInputPaneObservation? observation = null;
            observation = new(window, 0, () => observation!.Dispose()); observation.Attach(pane.Pointer);
            Assert.AreEqual(1, _unadvises); Assert.AreEqual(1, _releases); Assert.IsFalse(_releasedTooEarly);
        }
        using (var pane = new Pane())
        {
            _adviseHr = unchecked((int)0x80004005);
            using var observation = new WindowsInputPaneObservation(window, 0, () => { }); observation.Attach(pane.Pointer);
            Assert.IsNull(observation.State.Visible); Assert.AreEqual(1, _unadvises); Assert.AreEqual(1, _releases);
        }
    }
    /// <summary>GitHub issue 20: a paint message dispatched by the location call closed the window.</summary>
    [TestMethod]
    public void AWindowClosedDuringTheLocationCallReleasesItsPaneOnceAfterTheCall()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); using var pane = new Pane(); var changes = 0;
        using var observation = new WindowsInputPaneObservation(window, 0, () => changes++); observation.Attach(pane.Pointer); changes = 0;
        _location = new() { Right = 100, Bottom = 200 }; var during = -1;
        _during = () => { observation.Dispose(); during = _releases; };
        window.OnActivated(EventArgs.Empty);
        Assert.AreEqual(0, during); Assert.IsFalse(_releasedTooEarly); Assert.AreEqual(1, _releases); Assert.AreEqual(1, _unadvises);
        Assert.IsNull(observation.State.Visible); Assert.AreEqual(0, changes);
        observation.Dispose(); Assert.AreEqual(1, _releases);
    }
    [TestMethod]
    public void EventsDuringTheLocationCallWinOverItsAnswer()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); using var pane = new Pane();
        using var observation = new WindowsInputPaneObservation(window, 0, () => { }); observation.Attach(pane.Pointer);
        _location = new() { Right = 100, Bottom = 200 };
        _during = () => window.OnDeactivated(EventArgs.Empty);
        window.OnActivated(EventArgs.Empty); Assert.IsNull(observation.State.Visible);
        window.OnActivated(EventArgs.Empty); Assert.AreEqual(true, observation.State.Visible);
    }
    [TestMethod]
    public void AWindowClosedWhileItsOldHandleIsUnsubscribedReleasesOnce()
    {
        TestAppContext.EnsureInitialized(); using var window = new Window(); using var pane = new Pane(); nint handle = 5;
        using var observation = new WindowsInputPaneObservation(window, () => handle, () => { }); observation.Attach(pane.Pointer);
        handle = 0; _during = observation.Dispose;
        window.OnActivated(EventArgs.Empty);
        Assert.IsFalse(_releasedTooEarly); Assert.AreEqual(1, _releases); Assert.AreEqual(1, _unadvises);
    }
    [TestCategory("Performance")]
    [TestMethod]
    public void ProjectionBudget()
    {
        var state = new WindowsInputPaneState(); state.Set(true, new() { Left = 0, Top = 500, Right = 1000, Bottom = 700 });
        var bytes = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew(); Rect? result = null;
        for (var i = 0; i < 10000; i++) result = state.Project(new Rect(0, 0, 1000, 700), Point.Zero, 1.5);
        timer.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; Assert.IsNotNull(result);
        Console.WriteLine($"InputPane 10000 projections in 1000x700 logical client, no drawing/native window: {timer.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
        Assert.IsLessThan(1000d, timer.Elapsed.TotalMilliseconds); Assert.IsLessThan(1024L * 1024, bytes);
    }
}
