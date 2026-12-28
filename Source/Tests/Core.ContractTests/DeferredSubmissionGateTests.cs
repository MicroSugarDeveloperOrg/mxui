using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public class DeferredSubmissionGateTests
{
    [TestMethod]
    public void EitherOrderCommitsExactlyOnceAndDiscardNeverSubmitsAWaitAgainstAnAbsentSignal()
    {
        foreach (var publicationFirst in new[]
        {
            false,
            true
        }

        )
        {
            var g = new GpuDeferredSubmissionGate();
            var commits = 0;
            var discarded = 0;
            if (publicationFirst)
                g.Publication(true);
            g.Recorded(() => commits++, () => discarded++);
            if (!publicationFirst)
                g.Publication(true);
            g.Publication(true);
            g.Cancel();
            g.CheckUsable();
            Assert.AreEqual(1, commits);
            Assert.AreEqual(0, discarded);
        }

        foreach (var cancelFirst in new[]
        {
            false,
            true
        }

        )
        {
            var g = new GpuDeferredSubmissionGate();
            var commits = 0;
            var discarded = 0;
            if (cancelFirst)
                g.Publication(false);
            g.Recorded(() => commits++, () => discarded++);
            if (!cancelFirst)
                g.Publication(false);
            g.Cancel();
            g.Publication(true);
            Assert.AreEqual(0, commits);
            Assert.AreEqual(1, discarded);
            Assert.ThrowsExactly<InvalidOperationException>(g.CheckUsable);
        }
    }

    [TestMethod]
    public void ConcurrentRecordingAndConsumerPublicationSettleOneNativeCommand()
    {
        for (var i = 0; i < 100; i++)
        {
            var gate = new GpuDeferredSubmissionGate();
            var committed = 0;
            var discarded = 0;
            Parallel.Invoke(() => gate.Recorded(() => Interlocked.Increment(ref committed), () => Interlocked.Increment(ref discarded)), () => gate.Publication(true));
            Assert.AreEqual(1, committed);
            Assert.AreEqual(0, discarded);
        }
    }
}
