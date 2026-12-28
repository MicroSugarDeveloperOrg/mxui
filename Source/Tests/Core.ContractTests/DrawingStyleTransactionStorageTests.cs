using System.Runtime.CompilerServices;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingStyleTransactionStorageTests
{
    [TestCategory("Performance")]
    [TestMethod]
    public void EmptyAndRepeatedSmallTransactionsHaveBoundedAllocation()
    {
        var key = new object(); Action refresh = static () => { };
        for (var i = 0; i < 20; i++)
        {
            using var warm = new DrawingStyleUpdateBatch();
            DrawingStyleUpdateBatch.Defer(key, refresh);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) { using var empty = new DrawingStyleUpdateBatch(); }
        var emptyBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            using var scope = new DrawingStyleUpdateBatch();
            DrawingStyleUpdateBatch.Defer(key, refresh);
        }
        var scheduledBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"1000 transactions: empty={emptyBytes} bytes; one callback={scheduledBytes} bytes");
        Assert.IsLessThanOrEqualTo(64_000L, emptyBytes, "Empty framework transactions need only their individual disposable scope.");
        Assert.IsLessThanOrEqualTo(128_000L, scheduledBytes, "Repeated small transactions must reuse cleared scratch capacity.");
    }

    [TestMethod]
    public void ExplicitFlushesAndNestedScopesKeepLatestCallbackAndOrder()
    {
        var key = new object(); var calls = new List<int>();
        using (new DrawingStyleUpdateBatch())
        {
            DrawingStyleUpdateBatch.Defer(key, () => calls.Add(1));
            using (new DrawingStyleUpdateBatch())
            {
                DrawingStyleUpdateBatch.Defer(key, () => calls.Add(2));
                DrawingStyleUpdateBatch.FlushPending();
                CollectionAssert.AreEqual(new[] { 2 }, calls);
                DrawingStyleUpdateBatch.Defer(key, () => calls.Add(3));
                DrawingStyleUpdateBatch.FlushPending();
                CollectionAssert.AreEqual(new[] { 2, 3 }, calls);
            }
            DrawingStyleUpdateBatch.Defer(key, () => calls.Add(4));
        }
        CollectionAssert.AreEqual(new[] { 2, 3, 4 }, calls);
    }

    [TestMethod]
    public void OldDisposedScopeCannotCancelWorkInAnotherTransaction()
    {
        var old = new DrawingStyleUpdateBatch();
        DrawingStyleUpdateBatch.Defer(new object(), static () => { }); old.Dispose();
        var calls = 0;
        using (new DrawingStyleUpdateBatch())
        {
            DrawingStyleUpdateBatch.Defer(new object(), () => calls++);
            old.Dispose();
        }
        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void LaterTransactionReadsFreshInheritedValues()
    {
        using var parent = new DrawingPanel { Theme = null, FontSize = 14 };
        using var child = new DrawingTextBlock { Theme = null }; parent.Children.Add(child);
        var observed = 0d; var key = new object(); Action read = () => observed = child.FontSize;
        using (new DrawingStyleUpdateBatch()) DrawingStyleUpdateBatch.Defer(key, read);
        Assert.AreEqual(14d, observed);
        parent.FontSize = 24;
        using (new DrawingStyleUpdateBatch()) DrawingStyleUpdateBatch.Defer(key, read);
        Assert.AreEqual(24d, observed);
    }

    [TestMethod]
    public void CompletedAndFailedTransactionsDoNotRetainCallbackOwners()
    {
        var completed = CompleteTransaction(false); var failed = CompleteTransaction(true);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(completed.Owner.TryGetTarget(out _));
        Assert.IsFalse(completed.Key.TryGetTarget(out _));
        Assert.IsFalse(failed.Owner.TryGetTarget(out _));
        Assert.IsFalse(failed.Key.TryGetTarget(out _));
        Assert.IsFalse(completed.Root.TryGetTarget(out _));
        Assert.IsFalse(failed.Root.TryGetTarget(out _));
        GC.KeepAlive(completed.Scope); GC.KeepAlive(failed.Scope);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }

    private sealed class CallbackOwner
    {
        internal readonly DrawingPanel Root = new() { Theme = null, FontSize = 17 };
        private readonly DrawingTextBlock _child = new() { Theme = null };
        private readonly bool _fail;
        internal CallbackOwner(bool fail) { _fail = fail; Root.Children.Add(_child); }
        internal void Refresh()
        {
            _ = _child.FontSize; // Populate the transaction's inherited-read scratch storage.
            if (_fail) throw new InvalidOperationException("callback failed");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (DrawingStyleUpdateBatch Scope, WeakReference<CallbackOwner> Owner, WeakReference<object> Key, WeakReference<DrawingPanel> Root) CompleteTransaction(bool fail)
    {
        var owner = new CallbackOwner(fail); var key = new object();
        var scope = new DrawingStyleUpdateBatch(); DrawingStyleUpdateBatch.Defer(key, owner.Refresh);
        if (fail) Assert.ThrowsExactly<InvalidOperationException>(scope.Dispose); else scope.Dispose();
        return (scope, new(owner), new(key), new(owner.Root));
    }
}
