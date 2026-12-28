using System.Collections.Concurrent;
using MicroSugar.Mxui.Rendering.NativeWindows;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class WindowsDisplayFrameClockTests
{
    [TestMethod]
    public void FramesAreOneShotCoalescedAndDeliveredOnlyByUiPost()
    {
        var posts = new ConcurrentQueue<Action>();
        using var entered = new AutoResetEvent(false); using var pulse = new AutoResetEvent(false);
        var outputs = new ConcurrentQueue<string>(); var count = 0; var window = "A";
        using var clock = new WindowsDisplayFrameClock(posts.Enqueue, _ => window, (output, cancel) =>
        { outputs.Enqueue(output); entered.Set(); return WaitHandle.WaitAny([pulse, cancel]) == 0; });
        clock.RequestFrame(1, () => count++, error => Assert.Fail(error.Message));
        Assert.IsTrue(entered.WaitOne(2000));
        clock.RequestFrame(1, () => count += 100, error => Assert.Fail(error.Message));
        pulse.Set(); Assert.IsTrue(SpinWait.SpinUntil(() => !posts.IsEmpty, 2000));
        Assert.AreEqual(0, count); Assert.IsTrue(clock.IsPending);
        Assert.IsTrue(posts.TryDequeue(out var deliver)); deliver(); Assert.AreEqual(1, count); Assert.IsFalse(clock.IsPending);
        window = "B";
        clock.RequestFrame(2, () => count++, error => Assert.Fail(error.Message));
        Assert.IsTrue(entered.WaitOne(2000)); pulse.Set();
        Assert.IsTrue(SpinWait.SpinUntil(() => !posts.IsEmpty, 2000));
        Assert.IsTrue(posts.TryDequeue(out deliver)); deliver(); Assert.AreEqual(2, count);
        CollectionAssert.AreEqual(new[] { "A", "B" }, outputs.ToArray());
    }
    [TestMethod]
    public void CancellationAndDisposeDoNotWaitForMonitorOrDeliverStaleCallbacks()
    {
        var posts = new ConcurrentQueue<Action>();
        using var entered = new AutoResetEvent(false); using var exited = new AutoResetEvent(false);
        var count = 0;
        var clock = new WindowsDisplayFrameClock(posts.Enqueue, _ => "output", (_, cancel) =>
        { entered.Set(); cancel.WaitOne(); exited.Set(); return false; });
        clock.RequestFrame(1, () => count++, _ => count++); Assert.IsTrue(entered.WaitOne(2000));
        clock.CancelFrame(); Assert.IsTrue(exited.WaitOne(2000)); Assert.IsFalse(clock.IsPending);
        clock.RequestFrame(1, () => count++, _ => count++); Assert.IsTrue(entered.WaitOne(2000));
        clock.Dispose(); Assert.IsTrue(exited.WaitOne(2000));
        while (posts.TryDequeue(out var callback)) callback();
        Assert.AreEqual(0, count);
        Assert.ThrowsExactly<ObjectDisposedException>(() => clock.RequestFrame(1, () => { }, _ => { }));
    }
    [TestMethod]
    public void NativeFailureIsPostedOnceAndQueuedFramesCanBeCancelled()
    {
        var posts = new ConcurrentQueue<Action>(); var failures = 0; var frames = 0;
        using var clock = new WindowsDisplayFrameClock(posts.Enqueue, _ => "output", (_, _) => throw new InvalidOperationException("lost output"));
        clock.RequestFrame(1, () => frames++, _ => failures++);
        Assert.IsTrue(SpinWait.SpinUntil(() => !posts.IsEmpty, 2000)); clock.CancelFrame();
        Assert.IsTrue(posts.TryDequeue(out var deliver)); deliver(); Assert.AreEqual(0, failures);
        clock.RequestFrame(1, () => frames++, _ => failures++);
        Assert.IsTrue(SpinWait.SpinUntil(() => !posts.IsEmpty, 2000));
        Assert.IsTrue(posts.TryDequeue(out deliver)); deliver();
        Assert.AreEqual(1, failures); Assert.AreEqual(0, frames); Assert.IsFalse(clock.IsPending);
    }
    [TestMethod]
    public void CompatibilityTimerRaisesOnceAcrossTwoClocksAndRestoresOnIdleOrCancel()
    {
        var begins = 0; var ends = 0;
        var resolution = new WindowsTimerResolution(() => begins++, () => ends++);
        var posts1 = new ConcurrentQueue<Action>(); var posts2 = new ConcurrentQueue<Action>();
        using var entered1 = new AutoResetEvent(false); using var pulse1 = new AutoResetEvent(false);
        using var entered2 = new AutoResetEvent(false); using var pulse2 = new AutoResetEvent(false);
        using var clock1 = new WindowsDisplayFrameClock(posts1.Enqueue, _ => "A", (_, cancel) => { entered1.Set(); return WaitHandle.WaitAny([pulse1, cancel]) == 0; }, resolution);
        using var clock2 = new WindowsDisplayFrameClock(posts2.Enqueue, _ => "B", (_, cancel) => { entered2.Set(); return WaitHandle.WaitAny([pulse2, cancel]) == 0; }, resolution);

        // Without entering compatibility fallback, timer resolution is never raised.
        clock1.RequestFrame(1, () => { }, error => Assert.Fail(error.Message));
        Assert.IsTrue(entered1.WaitOne(2000));
        Assert.AreEqual(0, begins);

        // Entering compatibility fallback raises once across both clocks.
        clock1.EnterCompatibilityTimer();
        clock2.RequestFrame(2, () => { }, error => Assert.Fail(error.Message));
        Assert.IsTrue(entered2.WaitOne(2000));
        clock2.EnterCompatibilityTimer();
        Assert.AreEqual(1, begins); Assert.AreEqual(0, ends); Assert.AreEqual(2, resolution.ActiveCount);

        // First clock stopping on cancel keeps resolution raised for the second.
        clock1.CancelFrame();
        Assert.AreEqual(0, ends); Assert.AreEqual(1, resolution.ActiveCount);

        // Second clock finishing with no follow-up request restores resolution on idle.
        pulse2.Set();
        Assert.IsTrue(SpinWait.SpinUntil(() => !posts2.IsEmpty, 2000));
        Assert.IsTrue(posts2.TryDequeue(out var deliver2)); deliver2();
        Assert.AreEqual(1, ends); Assert.AreEqual(0, resolution.ActiveCount);
    }
}
