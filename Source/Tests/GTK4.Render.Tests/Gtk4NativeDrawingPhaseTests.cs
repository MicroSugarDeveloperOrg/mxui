using System.Diagnostics;
using System.Runtime.CompilerServices;
using MicroSugar.Mxui.GTK4;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class Gtk4NativeDrawingPhaseTests
{
    [TestMethod]
    public void NestedHostsShareOneIdleAndLeavingDrawingNeverFlushesNativeWork()
    {
        var posted = new Queue<Action>(); var calls = new List<string>();
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue);
        using (Gtk4NativeDrawingPhase.Enter())
        {
            Gtk4NativeDrawingPhase.Run(() => calls.Add("first host close"));
            using (Gtk4NativeDrawingPhase.Enter())
            { Gtk4NativeDrawingPhase.Run(() => calls.Add("second host resize")); }
            Assert.IsTrue(Gtk4NativeDrawingPhase.IsDeferred); Assert.HasCount(0, calls); Assert.HasCount(1, posted);
        }
        Assert.HasCount(0, calls, "A managed draw exit is still inside GTK snapshot.");
        Assert.IsTrue(Gtk4NativeDrawingPhase.IsDeferred);
        Gtk4NativeDrawingPhase.Run(() => calls.Add("first host reopen"));
        Assert.HasCount(1, posted); Assert.HasCount(0, calls);
        posted.Dequeue()();
        CollectionAssert.AreEqual(new[] { "first host close", "second host resize", "first host reopen" }, calls);
        Assert.IsFalse(Gtk4NativeDrawingPhase.IsDeferred);
    }

    [TestMethod]
    public void DrainRunsReentrantNativeOperationsDirectlyWithoutSchedulingAnotherIdle()
    {
        var posted = new Queue<Action>(); var calls = new List<int>();
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue);
        using (Gtk4NativeDrawingPhase.Enter())
        {
            Gtk4NativeDrawingPhase.Run(() =>
            {
                Assert.IsFalse(Gtk4NativeDrawingPhase.IsDeferred); calls.Add(1);
                Gtk4NativeDrawingPhase.Run(() => calls.Add(2)); calls.Add(3);
            });
            Gtk4NativeDrawingPhase.Run(() => calls.Add(4));
        }
        posted.Dequeue()(); CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, calls); Assert.HasCount(0, posted);
    }

    [TestMethod]
    public void ReenteredDrawAndPrematureIdleNeverExecuteNativeWorkInsideDrawing()
    {
        var posted = new Queue<Action>(); var calls = new List<int>();
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue);
        using (Gtk4NativeDrawingPhase.Enter())
        {
            Gtk4NativeDrawingPhase.Run(() =>
            {
                using (Gtk4NativeDrawingPhase.Enter())
                { Gtk4NativeDrawingPhase.Run(() => calls.Add(2)); Assert.HasCount(0, calls); }
                calls.Add(1);
            });
            posted.Dequeue()(); Assert.HasCount(0, calls); Assert.HasCount(1, posted);
        }
        Assert.HasCount(0, calls); posted.Dequeue()(); CollectionAssert.AreEqual(new[] { 1, 2 }, calls);
    }

    [TestMethod]
    public void FailedRegistrationKeepsCleanupForTheNextRunInFifoOrderAndRetiresItsCallback()
    {
        var posted = new Queue<Action>(); var registrations = 0; var calls = new List<string>();
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(callback =>
        { posted.Enqueue(callback); if (++registrations == 1) throw new InvalidOperationException("registration failed"); });
        using (Gtk4NativeDrawingPhase.Enter())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => Gtk4NativeDrawingPhase.Run(() => calls.Add("retired host cleanup")));
            Assert.IsTrue(Gtk4NativeDrawingPhase.IsDeferred);
            Gtk4NativeDrawingPhase.Run(() => calls.Add("new host open"));
            Assert.HasCount(0, calls); Assert.AreEqual(2, registrations);
        }
        posted.Dequeue()(); Assert.HasCount(0, calls, "The add-then-throw callback is stale.");
        var retry = posted.Dequeue(); retry(); retry();
        CollectionAssert.AreEqual(new[] { "retired host cleanup", "new host open" }, calls);
        Assert.IsFalse(Gtk4NativeDrawingPhase.IsDeferred); Assert.HasCount(0, posted);
    }

    [TestMethod]
    public void OuterDrawingExitRetriesFailedRegistrationWithoutExecutingNativeWork()
    {
        var posted = new Queue<Action>(); var registrations = 0; var calls = 0;
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(callback =>
        { posted.Enqueue(callback); if (++registrations == 1) throw new InvalidOperationException("registration failed"); });
        using (Gtk4NativeDrawingPhase.Enter())
        {
            using (Gtk4NativeDrawingPhase.Enter())
                Assert.ThrowsExactly<InvalidOperationException>(() => Gtk4NativeDrawingPhase.Run(() => calls++));
            Assert.AreEqual(1, registrations, "An inner draw exit must not register native work.");
        }
        Assert.AreEqual(2, registrations); Assert.AreEqual(0, calls);
        posted.Dequeue()(); Assert.AreEqual(0, calls, "The failed registration cannot execute cleanup.");
        posted.Dequeue()(); Assert.AreEqual(1, calls); Assert.IsFalse(Gtk4NativeDrawingPhase.IsDeferred);
    }

    [TestMethod]
    public void RepeatedRegistrationFailureIsBoundedAndPendingCapturesAreReleasedByScopeRetirement()
    {
        var registrations = 0; WeakReference pending;
        using (Gtk4NativeDrawingPhase.OverridePostForTesting(_ =>
               { registrations++; throw new InvalidOperationException("registration failed"); }))
        {
            var draw = Gtk4NativeDrawingPhase.Enter();
            pending = QueueCaptureWithFailedRegistration();
            Assert.AreEqual(1, registrations);
            Assert.ThrowsExactly<InvalidOperationException>(() => draw.Dispose());
            Assert.AreEqual(2, registrations, "A draw exit tries posting once, without a retry loop.");
            Assert.IsTrue(Gtk4NativeDrawingPhase.IsDeferred);
            Assert.ThrowsExactly<InvalidOperationException>(() => Gtk4NativeDrawingPhase.Run(Noop));
            Assert.AreEqual(3, registrations);
        }
        for (var i = 0; i < 3 && pending.IsAlive; i++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(pending.IsAlive, "Retiring the scheduler releases unscheduled host captures.");
    }

    [TestMethod]
    public void FailureKeepsTheFirstExceptionAndRunsEveryRemainingCleanup()
    {
        var posted = new Queue<Action>(); var calls = new List<int>();
        var first = new InvalidOperationException("first");
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue);
        using (Gtk4NativeDrawingPhase.Enter())
        {
            Gtk4NativeDrawingPhase.Run(() => { calls.Add(1); throw first; });
            Gtk4NativeDrawingPhase.Run(() => calls.Add(2));
            Gtk4NativeDrawingPhase.Run(() => { calls.Add(3); throw new NotSupportedException("later"); });
        }
        Assert.AreSame(first, Assert.ThrowsExactly<InvalidOperationException>(posted.Dequeue()));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, calls); Assert.IsFalse(Gtk4NativeDrawingPhase.IsDeferred);
        Gtk4NativeDrawingPhase.Run(() => calls.Add(4)); Assert.HasCount(4, calls);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference QueueCapture()
    {
        var captured = new object(); var weak = new WeakReference(captured);
        Gtk4NativeDrawingPhase.Run(() => GC.KeepAlive(captured)); return weak;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference QueueCaptureWithFailedRegistration()
    {
        var captured = new object(); var weak = new WeakReference(captured);
        Assert.ThrowsExactly<InvalidOperationException>(() => Gtk4NativeDrawingPhase.Run(() => GC.KeepAlive(captured)));
        return weak;
    }

    [TestMethod]
    public void DrainedOrRetiredQueuesReleaseCapturedHosts()
    {
        var posted = new Queue<Action>(); WeakReference drained, retired;
        using (Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue))
        {
            using (Gtk4NativeDrawingPhase.Enter()) drained = QueueCapture();
            posted.Dequeue()();
            using (Gtk4NativeDrawingPhase.Enter()) retired = QueueCapture();
        }
        posted.Dequeue()();
        for (var i = 0; i < 3 && (drained.IsAlive || retired.IsAlive); i++)
        { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.IsFalse(drained.IsAlive); Assert.IsFalse(retired.IsAlive);
    }

    [TestMethod]
    public void ScopeAndDeferredCallbackRejectAnotherThreadWithoutLosingTheOwnerState()
    {
        var posted = new Queue<Action>(); var calls = 0; Exception? wrongScope = null, wrongDrain = null;
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(posted.Enqueue);
        var scope = Gtk4NativeDrawingPhase.Enter(); Gtk4NativeDrawingPhase.Run(() => calls++);
        var callback = posted.Dequeue();
        var thread = new Thread(() =>
        {
            try { scope.Dispose(); } catch (Exception error) { wrongScope = error; }
            try { callback(); } catch (Exception error) { wrongDrain = error; }
        });
        thread.Start(); thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(wrongScope); Assert.IsInstanceOfType<InvalidOperationException>(wrongDrain);
        Assert.AreEqual(0, calls); scope.Dispose(); callback(); Assert.AreEqual(1, calls);
    }

    private static readonly Action Noop = static () => { };

    [TestMethod]
    public void NormalDrawingScopeAndImmediateNativeWorkDoNotAllocateOrPostPerFrame()
    {
        var posts = 0;
        using var scheduler = Gtk4NativeDrawingPhase.OverridePostForTesting(_ => posts++);
        for (var i = 0; i < 100; i++) { using (Gtk4NativeDrawingPhase.Enter()) { } Gtk4NativeDrawingPhase.Run(Noop); }
        var watch = new Stopwatch(); var before = GC.GetAllocatedBytesForCurrentThread(); watch.Start();
        for (var i = 0; i < 100000; i++) { using (Gtk4NativeDrawingPhase.Enter()) { } Gtk4NativeDrawingPhase.Run(Noop); }
        watch.Stop(); var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"100000 GTK4 phase Enter/Exit and immediate Run: {watch.Elapsed.TotalMilliseconds:F3} ms / {allocated} B; native idle posts {posts}.");
        Assert.AreEqual(0, posts); Assert.IsLessThan(4096L, allocated); Assert.IsLessThan(10000d, watch.Elapsed.TotalMilliseconds);
    }
}
