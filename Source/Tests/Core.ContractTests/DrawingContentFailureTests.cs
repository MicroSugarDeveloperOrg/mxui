using MicroSugar.Mxui.Rendering.Hosting;

namespace MicroSugar.Mxui.ContractTests;

public partial class DrawingButtonContractTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedConstructionReleasesPresentationAndAllowsRemount(bool failBinding)
    {
        var failure = new InvalidOperationException("injected initialization failure");
        var host = new Host { BindFailure = failBinding ? failure : null };
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent { RendererFailure = failBinding ? null : failure };
        Assert.AreSame(failure, Assert.ThrowsExactly<InvalidOperationException>(() => new DrawingContentView(content)));
        Assert.AreEqual(1, host.Disposals);
        Assert.AreEqual(failBinding ? 0 : 1, host.LeaseDisposals);
        Assert.IsFalse(content.Presented); Assert.IsFalse(content.IsDisposed);
        content.RendererFailure = null; host = new Host();
        using var view = new DrawingContentView(content);
        Assert.IsTrue(content.Presented);
    }

    [TestMethod]
    public void InitializationAndCleanupFailuresAreBothPreserved()
    {
        var initial = new InvalidOperationException("renderer creation");
        var cleanup = new InvalidOperationException("host disposal");
        var host = new Host { DisposeFailure = cleanup };
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent { RendererFailure = initial };
        var error = Assert.ThrowsExactly<AggregateException>(() => new DrawingContentView(content));
        CollectionAssert.AreEqual(new Exception[] { initial, cleanup }, error.Flatten().InnerExceptions.ToArray());
        Assert.IsFalse(content.Presented); Assert.AreEqual(1, host.Disposals);
    }

    [TestMethod]
    public void DisconnectAttemptsAllCleanupAndPreservesMultipleFailures()
    {
        var lease = new InvalidOperationException("input lease disposal");
        var hostError = new InvalidOperationException("host disposal");
        var host = new Host { LeaseFailure = lease, DisposeFailure = hostError };
        using var providers = TestAppContext.OverrideProvider(_ =>
        {
            var provider = new Provider();
            provider.RegisterDrawingContentViews(() => host);
            return provider;
        });

        using var content = new IndependentContent();
        using var view = new DrawingContentView(content);
        var handler = view.Handler!;
        var error = Assert.ThrowsExactly<AggregateException>(() => handler.DisconnectHandler());
        CollectionAssert.AreEqual(new Exception[] { lease, hostError }, error.Flatten().InnerExceptions.ToArray());
        Assert.IsNull(view.Handler); Assert.IsFalse(content.Presented);
        Assert.AreEqual(1, host.LeaseDisposals); Assert.AreEqual(1, host.Disposals);
        handler.DisconnectHandler(); content.InvalidateVisual();
        Assert.AreEqual(1, host.Disposals);
    }
}
