using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class DrawingNotificationBatchTests
{
    [TestMethod]
    public void EmptyAndSuccessfulNotificationsDoNotCreateAnError()
    {
        var batch = new DrawingNotificationBatch();
        batch.ThrowIfAny();
        var called = false;
        batch.Run(() => called = true);
        batch.ThrowIfAny();
        Assert.IsTrue(called);
    }

    [TestMethod]
    public void SingleErrorKeepsIdentityAndMultipleErrorsKeepTheirOrder()
    {
        var first = new InvalidOperationException("first");
        var single = new DrawingNotificationBatch();
        single.Run(() => throw first);
        Assert.AreSame(first, Assert.ThrowsExactly<InvalidOperationException>(single.ThrowIfAny));
        var second = new ArgumentException("second");
        var multiple = new DrawingNotificationBatch();
        multiple.Run(() => throw first); multiple.Run(() => throw second);
        var aggregate = Assert.ThrowsExactly<AggregateException>(multiple.ThrowIfAny);
        CollectionAssert.AreEqual(new Exception[] { first, second }, aggregate.InnerExceptions.ToArray());
    }

    [TestMethod]
    public void FailedStyleFlushStillRunsRemainingWorkAndReleasesTheScope()
    {
        var expected = new InvalidOperationException("style callback");
        var scope = new DrawingStyleUpdateBatch();
        var completed = false;
        DrawingStyleUpdateBatch.Defer(new object(), () => throw expected);
        DrawingStyleUpdateBatch.Defer(new object(), () => completed = true);
        Assert.AreSame(expected, Assert.ThrowsExactly<InvalidOperationException>(scope.Dispose));
        Assert.IsTrue(completed);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
        using (new DrawingStyleUpdateBatch())
            DrawingStyleUpdateBatch.Defer(new object(), () => completed = false);
        Assert.IsFalse(completed);
        Assert.IsFalse(DrawingStyleUpdateBatch.IsActive);
    }
}
