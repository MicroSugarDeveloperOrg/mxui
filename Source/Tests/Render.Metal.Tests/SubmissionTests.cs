using MicroSugar.Mxui.Rendering.Metal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Metal.Tests;

[TestClass]
public sealed class SubmissionTests
{
    [TestMethod]
    public void InFlightSlotsCannotBeOverwritten()
    {
        using var slots = new MetalSubmissionSlots(2, () => { });
        using var first = slots.TryAcquire()!; using var second = slots.TryAcquire()!;
        Assert.AreNotEqual(first.Index, second.Index); Assert.IsNull(slots.TryAcquire());
        first.Dispose(); using var third = slots.TryAcquire()!;
        Assert.AreEqual(first.Index, third.Index); Assert.IsNull(slots.TryAcquire());
        first.Dispose(); Assert.IsNull(slots.TryAcquire(), "A duplicate old completion must not release a reused slot.");
    }
    [TestMethod]
    public void BusyInvalidationsCoalesceIntoOneRedraw()
    {
        var redraws = 0; using var slots = new MetalSubmissionSlots(2, () => redraws++);
        using var first = slots.TryAcquire()!; using var second = slots.TryAcquire()!;
        for (var i = 0; i < 100; i++) Assert.IsNull(slots.TryAcquire());
        first.Dispose(); second.Dispose(); Assert.AreEqual(1, redraws);
    }
    [TestMethod]
    public void CompletionWithoutPendingInvalidationDoesNotAnimate()
    {
        var redraws = 0; using var slots = new MetalSubmissionSlots(2, () => redraws++);
        for (var i = 0; i < 100; i++) { using var lease = slots.TryAcquire()!; }
        Assert.AreEqual(0, redraws);
    }
    [TestMethod]
    public void DetachIgnoresLateCompletions()
    {
        var redraws = 0; using var slots = new MetalSubmissionSlots(1, () => redraws++);
        using var lease = slots.TryAcquire()!; Assert.IsNull(slots.TryAcquire());
        slots.Dispose(); lease.Dispose(); lease.Dispose();
        Assert.AreEqual(0, redraws); Assert.ThrowsExactly<ObjectDisposedException>(() => slots.TryAcquire());
    }
    [TestMethod]
    public async Task ConcurrentDriverCompletionsWakeOnlyOnce()
    {
        var redraws = 0; using var slots = new MetalSubmissionSlots(2, () => Interlocked.Increment(ref redraws));
        using var first = slots.TryAcquire()!; using var second = slots.TryAcquire()!;
        Assert.IsNull(slots.TryAcquire());
        await Task.WhenAll(Task.Run(first.Dispose), Task.Run(second.Dispose), Task.Run(first.Dispose));
        Assert.AreEqual(1, redraws); using var a = slots.TryAcquire()!; using var b = slots.TryAcquire()!;
        Assert.AreNotEqual(a.Index, b.Index);
    }
    [TestMethod]
    public void CompletionCallbackCanAcquireTheFreedSlot()
    {
        MetalSubmissionSlots? slots = null; MetalSubmissionSlots.Lease? retry = null;
        using var owner = slots = new(1, () => retry = slots!.TryAcquire());
        using var first = slots.TryAcquire()!; Assert.IsNull(slots.TryAcquire()); first.Dispose();
        Assert.IsNotNull(retry); Assert.AreEqual(first.Index, retry.Index); retry.Dispose();
    }
    [TestMethod]
    public void AbortAfterSessionDisposalStillPreventsPresentation()
    {
        var publication = new MetalFramePublication(); publication.BeginSession(); publication.Seal();
        Assert.IsTrue(publication.CanSubmit); publication.Abort();
        Assert.IsFalse(publication.CanSubmit); Assert.ThrowsExactly<InvalidOperationException>(publication.Submitted);
    }
    [TestMethod]
    public void PartialFramesNeverPublishAndSuccessfulFramesPublishOnce()
    {
        var publication = new MetalFramePublication(); Assert.IsFalse(publication.CanSubmit);
        Assert.ThrowsExactly<InvalidOperationException>(publication.Seal);
        publication.BeginSession(); Assert.IsFalse(publication.CanSubmit);
        Assert.ThrowsExactly<InvalidOperationException>(publication.BeginSession);
        publication.Seal(); publication.Submitted(); Assert.IsFalse(publication.CanSubmit);
        Assert.ThrowsExactly<InvalidOperationException>(publication.Submitted);
    }
    [TestMethod]
    public void AbortedEncodingCannotBeReactivatedByCleanup()
    {
        var publication = new MetalFramePublication(); publication.BeginSession(); publication.Abort(); publication.Seal();
        Assert.IsFalse(publication.CanSubmit); Assert.ThrowsExactly<InvalidOperationException>(publication.Submitted);
    }
}
