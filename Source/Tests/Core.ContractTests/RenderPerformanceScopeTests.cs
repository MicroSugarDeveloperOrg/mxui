using System.Diagnostics;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class RenderPerformanceScopeTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestCategory("Performance")]
    [TestMethod]
    public void DisabledScopesDoNotReadAllocationCountersOrAcquireLaterObservers()
    {
        var previous = RenderPerformanceDiagnostics.Sink; var counter = RenderPerformanceDiagnostics.AllocationCounter;
        try
        {
            RenderPerformanceDiagnostics.Sink = null;
            var reads = 0; var callbacks = 0;
            RenderPerformanceDiagnostics.AllocationCounter = () => { reads++; return 0; };
            for (var i = 0; i < 1000; i++) using (RenderPerformanceDiagnostics.Begin("disabled", "render")) { }
            var watch = new Stopwatch(); var bytes = GC.GetAllocatedBytesForCurrentThread(); watch.Start();
            for (var i = 0; i < 200000; i++) using (RenderPerformanceDiagnostics.Begin("disabled", "render")) { }
            watch.Stop(); bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            TestContext.WriteLine($"200000 disabled scopes: {watch.Elapsed.TotalMilliseconds:F2}ms, {bytes}B.");
            Assert.AreEqual(0L, bytes);
            var open = RenderPerformanceDiagnostics.Begin("disabled", "late-subscriber");
            using var observer = RenderPerformanceDiagnostics.Subscribe(_ => callbacks++);
            open.Dispose(); Assert.AreEqual(0, callbacks);
            Assert.AreEqual(0, reads, "A disabled scope must not sample allocation counters.");
            using (RenderPerformanceDiagnostics.Begin("enabled", "render")) { }
            Assert.AreEqual(1, callbacks); Assert.AreEqual(2, reads);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; RenderPerformanceDiagnostics.AllocationCounter = counter; }
    }

    [TestMethod]
    public void FaultingLegacySinkDoesNotPreventObserverTimingAndThreadIdentity()
    {
        var previous = RenderPerformanceDiagnostics.Sink; var counter = RenderPerformanceDiagnostics.AllocationCounter;
        try
        {
            RenderPerformanceDiagnostics.Sink = (_, _, _) => throw new InvalidOperationException("diagnostics");
            RenderPerformanceDiagnostics.AllocationCounter = null;
            RenderPerformanceSample? received = null;
            using var observer = RenderPerformanceDiagnostics.Subscribe(value => received = value);
            using (RenderPerformanceDiagnostics.Begin("draw", "owner")) { }
            Assert.IsNotNull(received); Assert.AreEqual("draw", received.Value.Stage);
            Assert.AreEqual(Environment.CurrentManagedThreadId, received.Value.ThreadId);
            Assert.IsTrue(received.Value.EndTimestamp >= received.Value.StartTimestamp);
            Assert.IsNull(received.Value.AllocatedBytes);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; RenderPerformanceDiagnostics.AllocationCounter = counter; }
    }
}
