using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingUiThreadTestContractTests
{
    [TestMethod]
    public Task AwaitAndDispatcherKeepCallbacksOnTheOwnerThread()
        => DrawingUiThreadTest.Run(async dispatcher =>
        {
            var owner = Environment.CurrentManagedThreadId;
            await Task.Yield();
            Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
            await Task.Run(() => Assert.IsTrue(dispatcher.IsInvokeRequired));
            Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
            var callbackThread = await Task.Run(() => dispatcher.InvokeAsync(async () =>
            {
                Assert.IsFalse(dispatcher.IsInvokeRequired);
                Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
                await Task.Yield();
                return Environment.CurrentManagedThreadId;
            }));
            Assert.AreEqual(owner, callbackThread);
        });

    [TestMethod]
    public Task WorkerDispatcherPropagatesExceptionsAndSkipsCanceledWork()
        => DrawingUiThreadTest.Run(async dispatcher =>
        {
            var called = false;
            using var cancellation = new CancellationTokenSource();
            Task? pending = null;
            // Do not pump until the worker has canceled its queued callback.
            Task.Run(() =>
            {
                pending = dispatcher.InvokeAsync(() => called = true, cancellation.Token);
                cancellation.Cancel();
            }).GetAwaiter().GetResult();
            try { await pending!; Assert.Fail("Expected cancellation."); }
            catch (OperationCanceledException) { }
            await Task.Run(() => dispatcher.InvokeAsync(() => { })); // Drain past canceled callback.
            Assert.IsFalse(called);
            try
            {
                await Task.Run(() => dispatcher.InvokeAsync((Action)(() =>
                    throw new InvalidOperationException("injected callback failure"))));
                Assert.Fail("Expected callback failure.");
            }
            catch (InvalidOperationException error)
            {
                Assert.AreEqual("injected callback failure", error.Message);
            }
        });

    [TestMethod]
    public Task AnimationClockStillRejectsWorkerThreadDisposal()
        => DrawingUiThreadTest.Run(async dispatcher =>
        {
            using var scene = new DrawingScene();
            var clock = scene.Animations;
            await Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => clock.Dispose()));
            Assert.IsFalse(scene.IsDisposed);
            var owner = Environment.CurrentManagedThreadId;
            var disposedThread = -1;
            scene.Disposed += (_, _) => disposedThread = Environment.CurrentManagedThreadId;
            scene.Dispose();
            Assert.AreEqual(owner, disposedThread);
        });

    [TestMethod]
    public async Task FailureUnwindsSceneLifetimeOnOwnerThreadAndReachesCaller()
    {
        var owner = -1;
        var disposedThread = -1;
        try
        {
            await DrawingUiThreadTest.Run(async dispatcher =>
            {
                owner = Environment.CurrentManagedThreadId;
                using var scene = new DrawingScene();
                _ = scene.Animations;
                scene.Disposed += (_, _) => disposedThread = Environment.CurrentManagedThreadId;
                await Task.Yield();
                throw new InvalidOperationException("injected test failure");
            });
            Assert.Fail("Expected test failure.");
        }
        catch (InvalidOperationException error)
        {
            Assert.AreEqual("injected test failure", error.Message);
        }
        Assert.AreEqual(owner, disposedThread);
        await DrawingUiThreadTest.Run(async dispatcher =>
        {
            await Task.Yield();
            Assert.IsFalse(dispatcher.IsInvokeRequired);
        });
    }
}
