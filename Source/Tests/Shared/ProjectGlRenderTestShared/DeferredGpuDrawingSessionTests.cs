using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DeferredGpuDrawingSessionTests
{
    private sealed class Session : IAbortableDrawingSession
    {
        internal int Disposals, Aborts;
        internal bool FailDispose, FailAbort;
        public IDrawingContext Context => throw new NotSupportedException();
        public void Dispose() { Disposals++; if (FailDispose) throw new InvalidOperationException(); }
        public void Abort() { Aborts++; if (FailAbort) throw new InvalidOperationException(); }
    }
    [TestMethod]
    public void SuccessfulEncodingIsEligibleOnlyAfterDispose()
    {
        var inner = new Session(); var session = new DeferredGpuDrawingSession(inner);
        Assert.IsFalse(session.Completed); session.Dispose(); session.Dispose();
        Assert.IsTrue(session.Completed); Assert.AreEqual(1, inner.Disposals);
    }
    [TestMethod]
    public void LaterCallbackFailureCancelsEvenADisposedSession()
    {
        var inner = new Session(); var session = new DeferredGpuDrawingSession(inner);
        session.Dispose(); session.Abort(); session.Dispose();
        Assert.IsFalse(session.Completed); Assert.AreEqual(1, inner.Disposals); Assert.AreEqual(0, inner.Aborts);
    }
    [TestMethod]
    public void EarlyAbortNeverCompletesOrFinishesTheInnerSession()
    {
        var inner = new Session(); var session = new DeferredGpuDrawingSession(inner);
        session.Abort(); session.Dispose(); session.Abort();
        Assert.IsFalse(session.Completed); Assert.AreEqual(0, inner.Disposals); Assert.AreEqual(1, inner.Aborts);
    }
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CleanupFailureCannotMakeTheFramePublishable(bool abort)
    {
        var inner = new Session { FailDispose = !abort, FailAbort = abort };
        var session = new DeferredGpuDrawingSession(inner);
        Assert.ThrowsExactly<InvalidOperationException>(() => { if (abort) session.Abort(); else session.Dispose(); });
        session.Dispose(); session.Abort();
        Assert.IsFalse(session.Completed); Assert.AreEqual(1, inner.Disposals + inner.Aborts);
    }
}
