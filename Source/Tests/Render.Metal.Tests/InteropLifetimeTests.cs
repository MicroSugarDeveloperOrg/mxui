using MicroSugar.Mxui.Rendering.Metal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.Metal.Tests;

[TestClass]
public sealed class InteropLifetimeTests
{
    [TestMethod]
    public void DetachDefersReleaseUntilHostDrainsAfterPublication()
    {
        using var owner = new MetalInteropLifetimes();
        var releases = 0;
        using var lease = owner.Own(() => releases++);
        lease.Dispose(); lease.Dispose(); Assert.AreEqual(0, releases);
        owner.Drain(); Assert.AreEqual(1, releases);
        lease.Dispose(); owner.Drain(); Assert.AreEqual(1, releases);
    }

    [TestMethod]
    public void ResizeRetiresOnlyDetachedSessionsAndCloseRetiresTheRest()
    {
        using var owner = new MetalInteropLifetimes();
        var first = 0; var second = 0;
        using var a = owner.Own(() => first++); using var b = owner.Own(() => second++);
        a.Dispose(); owner.Drain(); Assert.AreEqual(1, first); Assert.AreEqual(0, second);
        owner.Dispose(); Assert.AreEqual(1, second);
        b.Dispose(); owner.Dispose(); Assert.AreEqual(1, second);
        Assert.ThrowsExactly<ObjectDisposedException>(() => owner.Own(() => { }));
    }

    [TestMethod]
    public void FaultingRetirementStillReleasesOtherSessionsExactlyOnce()
    {
        using var owner = new MetalInteropLifetimes();
        var failureCalls = 0; var releases = 0;
        using var a = owner.Own(() => { failureCalls++; throw new InvalidOperationException("failed native retirement"); });
        using var b = owner.Own(() => releases++);
        a.Dispose(); b.Dispose();
        Assert.ThrowsExactly<InvalidOperationException>(owner.Drain);
        owner.Drain(); Assert.AreEqual(1, failureCalls); Assert.AreEqual(1, releases);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NativePublicationResolvesHandoffsBeforeDetachedResourcesRetire(bool submitted)
    {
        using var owner = new MetalInteropLifetimes();
        var events = new List<string>();
        var observers = new MetalFrameObservers();
        using var lifetime = owner.Own(() => events.Add("retire"));
        observers.Add(actual => events.Add(actual ? "copy submitted" : "discard resolved"));
        lifetime.Dispose(); Assert.AreEqual(0, events.Count);
        observers.Resolve(submitted); owner.Drain(); observers.Resolve(false); owner.Dispose();
        CollectionAssert.AreEqual(new[] { submitted ? "copy submitted" : "discard resolved", "retire" }, events);
        Assert.ThrowsExactly<InvalidOperationException>(() => observers.Add(_ => { }));
    }

    [TestMethod]
    public void FailedObserverCannotPreventOtherCancellationHandoffsOrCauseDoubleSignal()
    {
        var observers = new MetalFrameObservers();
        var calls = 0;
        observers.Add(_ => throw new InvalidOperationException("native failure"));
        observers.Add(submitted => { Assert.IsFalse(submitted); calls++; });
        Assert.ThrowsExactly<InvalidOperationException>(() => observers.Resolve(false));
        observers.Resolve(false); Assert.AreEqual(1, calls);
    }
}
