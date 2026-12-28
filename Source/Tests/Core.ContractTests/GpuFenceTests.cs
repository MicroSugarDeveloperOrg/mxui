using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class GpuFenceTests
{
    private sealed class Queue(Guid device, List<string> log, string name) : IGpuQueueFence
    {
        public GraphicsDeviceIdentity Identity { get; } = new(GpuBackend.Metal, device, Guid.NewGuid(), 1);

        private ulong _value;
        public bool Fail;
        public GpuFencePoint Signal()
        {
            if (Fail)
                throw new InvalidOperationException("lost");
            log.Add(name + ":signal");
            return new(this, ++_value);
        }

        public bool CanWait(GpuFencePoint p) => p.Fence.Identity.DeviceId == Identity.DeviceId;
        public void EnqueueWait(GpuFencePoint p)
        {
            log.Add(name + ":wait:" + (p.Fence == this ? name : p.Fence == null ? "none" : "other"));
        }

        public bool IsComplete(GpuFencePoint p) => false;
        public void Dispose()
        {
        }
    }

    [TestMethod]
    public void QueueWaitsProtectBothDirectionsWithoutCpuCompletionPolling()
    {
        var log = new List<string>();
        var id = Guid.NewGuid();
        using var a = new Queue(id, log, "producer");
        using var b = new Queue(id, log, "consumer");
        var sync = new FencedGpuQueueSynchronization(a, b);
        Assert.IsTrue(sync.TryBeginWrite());
        Assert.IsFalse(sync.TryBeginRead(1));
        sync.EndWrite(true);
        Task.Run(() =>
        {
            Assert.IsTrue(sync.TryBeginRead(1));
            Assert.IsFalse(sync.TryBeginWrite());
            sync.EndRead();
        }).GetAwaiter().GetResult();
        Assert.IsTrue(sync.TryBeginWrite());
        sync.EndWrite(false);
        Assert.IsFalse(sync.TryBeginRead(2));
        CollectionAssert.AreEqual(new[] { "producer:signal", "consumer:wait:other", "consumer:signal", "producer:wait:other" }, log);
        using var foreign = new Queue(Guid.NewGuid(), log, "foreign");
        Assert.ThrowsExactly<NotSupportedException>(() => new FencedGpuQueueSynchronization(a, foreign));
    }

    [TestMethod]
    public void FailedSignalInvalidatesOverwrittenPixelsAndClosesHandoff()
    {
        var log = new List<string>();
        using var a = new Queue(Guid.NewGuid(), log, "a");
        var sync = new FencedGpuQueueSynchronization(a, a);
        using var lease = new GpuSurfaceLease<object>(new(GpuBackend.Metal, a.Identity.DeviceId, 1, 2, 2), new(), _ =>
        {
        }, () => true, sync);
        Assert.IsTrue(lease.TryBeginWrite(out var initial));
        initial!.Publish();
        initial.Dispose();
        Assert.AreEqual(1, lease.FrameVersion);
        Assert.IsTrue(lease.TryBeginWrite(out var failed));
        failed!.Publish();
        a.Fail = true;
        Assert.ThrowsExactly<InvalidOperationException>(failed.Dispose);
        Assert.AreEqual(0, lease.FrameVersion);
        Assert.IsFalse(lease.TryAcquireRead(out _));
        Assert.ThrowsExactly<InvalidOperationException>(() => sync.TryBeginWrite());
    }
}
