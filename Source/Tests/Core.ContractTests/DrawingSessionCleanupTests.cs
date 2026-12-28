using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingSessionCleanupTests
{
    [TestMethod]
    public void RunExecutesEveryStepAndRethrowsFirstFailure()
    {
        var calls = new List<int>();
        var first = new InvalidOperationException("first");
        var second = new ApplicationException("second");

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingSessionCleanup.Run(
                () => { calls.Add(1); throw first; },
                () => calls.Add(2),
                () => { calls.Add(3); throw second; },
                () => calls.Add(4)));

        Assert.AreSame(first, error);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, calls);
    }

    [TestMethod]
    public void DisposeAllAttemptsEveryResourceAndRethrowsFirstFailure()
    {
        var calls = new List<int>();
        var first = new InvalidOperationException("first");
        var resources = new[]
        {
            new DisposableAction(() => { calls.Add(1); throw first; }),
            new DisposableAction(() => calls.Add(2)),
            new DisposableAction(() => { calls.Add(3); throw new ApplicationException("third"); })
        };

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            DrawingSessionCleanup.DisposeAll(resources));

        Assert.AreSame(first, error);
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, calls);
    }

    private sealed class DisposableAction(Action dispose) : IDisposable
    {
        public void Dispose() => dispose();
    }

    [TestMethod]
    public void RollbackPreservesConstructionFailureAndAttemptsAllCleanup()
    {
        var cause = new InvalidOperationException("construction failed");
        var calls = new List<int>();
        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
        {
            try { ThrowConstructionFailure(cause); }
            catch (Exception failure)
            {
                DrawingSessionCleanup.Rollback(failure,
                    () => { calls.Add(1); throw new ApplicationException("restore failed"); },
                    () => calls.Add(2),
                    () => { calls.Add(3); throw new ApplicationException("release failed"); });
            }
        });
        Assert.AreSame(cause, error);
        StringAssert.Contains(error.StackTrace!, nameof(ThrowConstructionFailure));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, calls);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ThrowConstructionFailure(Exception cause) => throw cause;
}
