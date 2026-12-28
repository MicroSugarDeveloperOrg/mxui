using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class TriangleSessionTests
{
    private class Device : IGpuTriangleSurfaceFeature
    {
        public GpuBackend GpuBackend => GpuBackend.OpenGL;
        public Guid DeviceId { get; } = Guid.NewGuid();
        public string TriangleBackend => "test";

        public int Released, Rendered;
        public bool FailRelease;
        public bool CanImport(GpuSurfaceDescriptor d) => d.DeviceId == DeviceId;
        public virtual IGpuSurfaceLease CreateGpuSurface(int w, int h) => new GpuSurfaceLease<object>(new(GpuBackend, DeviceId, 0, w, h), new(), _ =>
        {
            Released++;
            if (FailRelease)
                throw new InvalidOperationException("release");
        }, () => true, new OrderedGpuQueueSynchronization());
        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> meshes, Matrix4x4 projection, bool transparent)
        {
            Rendered++;
        }
    }

    private sealed class TileDevice : Device, IGpuTriangleSurfaceLimitsFeature, IGpuTransientDepthFeature
    {
        public bool UsesMemorylessDepth { get; private set; } = true;
        public bool RejectTransient { get; init; }
        public long SingleTargetBudgetBytes => 24L << 20;
        public long MaximumTrianglePoolBytes => 14L << 20;
        public int MaximumTrianglePixelDimension => 4096;
        public override IGpuSurfaceLease CreateGpuSurface(int w, int h)
        {
            if (UsesMemorylessDepth && RejectTransient)
            {
                UsesMemorylessDepth = false;
                throw new NotSupportedException();
            }
            return base.CreateGpuSurface(w, h);
        }
    }

    private sealed class OwnerQueue : SynchronizationContext
    {
        public readonly Queue<Action> Pending = new();
        public override void Post(SendOrPostCallback d, object? state) => Pending.Enqueue(() => d(state));
    }

    private static void AttachWithContext(TriangleSurfaceSession session, Device device, SynchronizationContext? context)
    {
        var previous = SynchronizationContext.Current;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            session.Attach(device);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [TestMethod]
    public void DefaultInstanceAndOmittedOptionsBothFitFullScreen()
    {
        foreach (var options in new Render3DViewportOptions?[] { null, new() })
        {
            using var session = new TriangleSurfaceSession(options);
            session.Attach(new TileDevice());
            session.Resize(new(new Size(1032, 1324), 2064, 2648, 2, 1));
            Assert.AreEqual(2064L * 2648 * 4, session.Diagnostics.AllocatedBytes);
            Assert.AreEqual(2648, session.Render(new(1, default, default))!.Descriptor.PixelHeight);
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void LastReaderPostsOneOwnerRepaintWithoutExternalRender(int count)
    {
        var device = new TileDevice();
        var queue = new OwnerQueue();
        var owner = Environment.CurrentManagedThreadId;
        using var session = new TriangleSurfaceSession(new Render3DViewportOptions(outputSlots: count));
        AttachWithContext(session, device, queue);
        session.Resize(new(new Size(100, 100), 200, 200, 2, 1));
        var frame = new RenderFrame(1, default, default);
        var lease = session.Render(frame)!;
        Assert.IsTrue(lease.TryAcquireRead(out var first));
        Assert.IsTrue(lease.TryAcquireRead(out var last));
        int events = 0;
        session.FrameRequested += (_, _) =>
        {
            Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
            events++;
            session.Render(frame);
        };
        if (count == 2) session.Camera = Camera3D.Default;
        var latest = new Cube3DContent(Matrix4x4.CreateRotationY(1));
        session.Content = new Cube3DContent();
        session.Content = latest;
        Assert.AreEqual(count, device.Rendered);
        first!.Dispose();
        Assert.AreEqual(0, queue.Pending.Count);
        int before = events;
        last!.Dispose();
        Assert.AreEqual(before, events);
        Assert.AreEqual(1, queue.Pending.Count);
        queue.Pending.Dequeue()();
        Assert.AreEqual(before + 1, events);
        Assert.AreEqual(count + 1, device.Rendered);
        Assert.AreSame(latest, session.Content);
        Assert.AreEqual(2L, lease.FrameVersion);
        Assert.AreEqual(0, queue.Pending.Count);
    }

    private static void ReturnFromWorker(GpuSurfaceReadFrame read)
    {
        Exception? failure = null;
        var worker = new Thread(() =>
        {
            try
            {
                read.Dispose();
                read.Dispose(); // A duplicate return must not decrement the reader count again.
            }
            catch (Exception error) { failure = error; }
        });
        worker.Start();
        Assert.IsTrue(worker.Join(TimeSpan.FromSeconds(5)));
        Assert.IsNull(failure, failure?.ToString());
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void WorkerReturnsRepaintLatestVersionOnlyOnOwner(int slots)
    {
        var device = new TileDevice();
        var queue = new OwnerQueue();
        var owner = Environment.CurrentManagedThreadId;
        using var session = new TriangleSurfaceSession(new Render3DViewportOptions(outputSlots: slots));
        AttachWithContext(session, device, queue);
        session.Resize(new(new Size(100, 100), 200, 200, 2, 1));
        var frame = new RenderFrame(1, default, default);
        var lease = session.Render(frame)!;
        Assert.IsTrue(lease.TryAcquireRead(out var first));
        Assert.IsTrue(lease.TryAcquireRead(out var last));
        if (slots == 2)
        {
            session.Camera = Camera3D.Default;
            session.Render(frame);
        }
        var latest = new Cube3DContent(Matrix4x4.CreateRotationY(1));
        session.Content = latest;
        session.Render(frame);
        Assert.AreEqual(slots, device.Rendered);
        int events = 0;
        session.FrameRequested += (_, _) =>
        {
            Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
            Assert.AreEqual(1, ++events);
            Assert.AreSame(latest, session.Content);
            Assert.AreSame(lease, session.Render(frame));
        };
        ReturnFromWorker(first!);
        while (queue.Pending.Count > 0) queue.Pending.Dequeue()();
        Assert.AreEqual(0, events);
        ReturnFromWorker(last!);
        Assert.AreEqual(0, events);
        while (queue.Pending.Count > 0) queue.Pending.Dequeue()();
        Assert.AreEqual(1, events);
        Assert.AreEqual(slots + 1, device.Rendered);
        Assert.AreEqual(2L, lease.FrameVersion);
    }

    [TestMethod]
    public void WorkerReturnAfterDetachReleasesRetiredSlotOnOwnerWithoutRepaint()
    {
        var device = new TileDevice();
        var queue = new OwnerQueue();
        using var session = new TriangleSurfaceSession();
        AttachWithContext(session, device, queue);
        session.Resize(new(new Size(100, 100), 100, 100, 1, 1));
        var frame = new RenderFrame(1, default, default);
        Assert.IsTrue(session.Render(frame)!.TryAcquireRead(out var read));
        session.Camera = Camera3D.Default;
        session.Render(frame);
        session.FrameRequested += (_, _) => Assert.Fail("Retired slot requested a frame.");
        session.Detach();
        ReturnFromWorker(read!);
        Assert.AreEqual(0, device.Released);
        while (queue.Pending.Count > 0) queue.Pending.Dequeue()();
        Assert.AreEqual(1, device.Released);
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public void NoDispatcherDrainsOnceOnNextOwnerOperationAndDetachCancelsQueuedRetry(bool worker)
    {
        foreach (var queue in new OwnerQueue?[] { null, new() })
        {
            using var session = new TriangleSurfaceSession();
            AttachWithContext(session, new TileDevice(), queue);
            session.Resize(new(new Size(100, 100), 100, 100, 1, 1));
            var frame = new RenderFrame(1, default, default);
            Assert.IsTrue(session.Render(frame)!.TryAcquireRead(out var read));
            session.Camera = Camera3D.Default;
            session.Render(frame);
            int events = 0;
            int owner = Environment.CurrentManagedThreadId;
            session.FrameRequested += (_, _) =>
            {
                Assert.AreEqual(owner, Environment.CurrentManagedThreadId);
                events++;
                session.Render(frame);
            };
            // Other fixtures can publish an application-wide dispatcher even when
            // SynchronizationContext.Current is null. Isolate both dispatch sources.
            var application = MxuiApplication.SharedApplication;
            try
            {
                MxuiApplication.SharedApplication = null!;
                if (worker) ReturnFromWorker(read!);
                else read!.Dispose();
            }
            finally { MxuiApplication.SharedApplication = application; }
            Assert.AreEqual(0, events);
            if (queue == null)
            {
                session.RefreshTransferDiagnostics();
                session.RefreshTransferDiagnostics();
                Assert.AreEqual(1, events);
                Assert.AreEqual(2L, session.Diagnostics.SubmittedFrames);
            }
            else
            {
                session.Detach();
                while (queue.Pending.Count > 0) queue.Pending.Dequeue()();
                Assert.AreEqual(0, events);
            }
        }
    }

    [TestMethod]
    public void UnsupportedSingleSlotNeverAllocatesOrThrowsDuringRender()
    {
        foreach (var device in new Device[] { new Device(), new TileDevice { RejectTransient = true } })
        {
            using var session = new TriangleSurfaceSession(new Render3DViewportOptions(outputSlots: 1));
            session.Attach(device);
            session.Resize(new(new Size(100, 100), 100, 100, 1, 1));
            Assert.IsNull(session.Render(new(1, default, default)));
            Assert.IsInstanceOfType<NotSupportedException>(session.Diagnostics.OutputError);
            Assert.AreEqual(0L, session.Diagnostics.AllocatedBytes);
        }
    }

    [TestMethod]
    public void RejectedTransientDepthRefitsAndAccountsForBothPrivateDepthSlots()
    {
        var device = new TileDevice { RejectTransient = true };
        using var session = new TriangleSurfaceSession();
        session.Attach(device);
        session.Resize(new(new Size(1032, 1324), 2064, 2648, 2, 1));
        var target = session.Render(new(1, TimeSpan.Zero, TimeSpan.Zero))!.Descriptor;
        Assert.IsFalse(device.UsesMemorylessDepth);
        Assert.IsTrue(target.PixelHeight < 2048);
        Assert.AreEqual((long)target.PixelWidth * target.PixelHeight * 8 * 2, session.Diagnostics.AllocatedBytes);
        Assert.IsTrue(session.Diagnostics.AllocatedBytes <= device.MaximumTrianglePoolBytes);
    }

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    public void ExplicitEdgeAndSlotCountAreIndependent(int requested, int expected)
    {
        using var session = new TriangleSurfaceSession(new Render3DViewportOptions(maximumPixelDimension: 512, outputSlots: requested));
        session.Attach(new TileDevice());
        session.Resize(new(new Size(1024, 1024), 1024, 1024, 1, 1));
        Assert.AreEqual(512L * 512 * 4 * expected, session.Diagnostics.AllocatedBytes);
    }

    private sealed class LimitedDevice : Device, IGpuTriangleSurfaceLimitsFeature
    {
        public int MaximumTrianglePixelDimension { get; set; } = 2048;
        public long MaximumTrianglePoolBytes { get; set; } = 48L * 1024 * 1024;
    }
    [TestMethod]
    public void HostPoolLimitFitsLargeTargetsWithoutChangingLogicalLayout()
    {
        var device = new LimitedDevice();using var session = new TriangleSurfaceSession();session.Attach(device);
        var logical = new Size(1800,1800);session.Resize(new(logical,2700,2700,1.5,1));
        var lease = session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero))!;
        Assert.AreEqual(1773,lease.Descriptor.PixelWidth);Assert.AreEqual(1773,lease.Descriptor.PixelHeight);
        Assert.IsTrue(session.Diagnostics.AllocatedBytes<=device.MaximumTrianglePoolBytes);
        // Repeated sizing keeps the same bounded pool and logical size.
        session.Resize(new(logical,2700,2700,1.5,2));Assert.IsTrue(session.Diagnostics.AllocatedBytes<=device.MaximumTrianglePoolBytes);
    }
    [TestMethod]
    public void HostAndCallerBudgetScaleOrReportInsufficientCapacity()
    {
        var device = new LimitedDevice { MaximumTrianglePixelDimension=512 };
        using var session = new TriangleSurfaceSession();session.Attach(device);
        session.Resize(new(new Size(800,400),1600,800,2,1));
        var lease=session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero))!;
        Assert.AreEqual(512,lease.Descriptor.PixelWidth);Assert.AreEqual(256,lease.Descriptor.PixelHeight);
        device.MaximumTrianglePoolBytes=16;
        session.Resize(new(new Size(1,1000),1,1000,1,2));
        var thin=session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero))!;
        Assert.AreEqual(1,thin.Descriptor.PixelWidth);Assert.AreEqual(1,thin.Descriptor.PixelHeight);
        using var strict = new TriangleSurfaceSession(new Render3DViewportOptions(maximumBytes:1024));strict.Attach(device);
        device.MaximumTrianglePoolBytes=4096;
        strict.Resize(new(new Size(100,100),100,100,1,1));
        Assert.AreEqual(1024L, strict.Diagnostics.AllocatedBytes);
        device.MaximumTrianglePoolBytes=1;
        session.Resize(new(new Size(100,100),100,100,1,1));
        Assert.IsNull(session.Render(new(1, default, default)));
        Assert.IsFalse(thin.IsValid);
        Assert.AreEqual(0L, session.Diagnostics.AllocatedBytes);
        StringAssert.Contains(session.Diagnostics.OutputError!.Message, "16 bytes, available 1 bytes");
        device.MaximumTrianglePoolBytes=4096;
        session.Resize(new(new Size(100,100),100,100,1,1));
        Assert.IsNull(session.Diagnostics.OutputError);
    }

    [TestMethod]
    public void BusyReadersDoNotLoseLastFrameAndLogicalResizeRepaintsWithoutAllocating()
    {
        var device = new Device();
        using var session = new TriangleSurfaceSession();
        session.Attach(device);
        session.Resize(new(new Size(100, 100), 200, 200, 2, 0));
        var f = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        var a = session.Render(f)!;
        Assert.AreSame(a, session.Render(f));
        Assert.AreEqual(1, device.Rendered);
        Assert.IsTrue(a.TryAcquireRead(out var readA));
        using (readA)
        {
            session.Content = Mesh3DContent.CreateCube();
            var b = session.Render(f)!;
            Assert.IsTrue(b.TryAcquireRead(out var readB));
            using (readB)
            {
                session.Camera = Camera3D.Default;
                Assert.AreSame(b, session.Render(f));
            }
        }

        Assert.AreSame(a, session.Render(f));
        session.Resize(new(new Size(200, 100), 200, 200, 1, 2, 0));
        session.Render(f);
        Assert.AreEqual(0, device.Released);
        session.Resize(new(Size.Zero, 0, 0, 1, 0));
        Assert.IsNull(session.Render(f));
        Assert.AreEqual(2, device.Released);
        Assert.IsFalse(a.IsValid);
    }

    [TestMethod]
    public void ReleaseFailureStillRetiresEverySlot()
    {
        var device = new Device();
        var session = new TriangleSurfaceSession();
        session.Attach(device);
        session.Resize(new(new Size(10, 10), 10, 10, 1, 0));
        device.FailRelease = true;
        Assert.ThrowsExactly<InvalidOperationException>(session.Dispose);
        Assert.AreEqual(2, device.Released);
        session.Dispose();
    }
    private class BackgroundDevice:Device,IGpuBackgroundTriangleSurfaceFeature
    {
        private readonly Queue<(GpuSurfaceWriteFrame Target,TaskCompletionSource<IGpuTriangleSubmission> Source)> _pending=new();
        public event EventHandler? BackgroundCapacityAvailable;
        public Exception? BackgroundRenderError=>null;
        public int Completed,Disposed;
        public bool FailSubmissionDispose;
        public bool TryRecordTriangles(GpuSurfaceWriteFrame target,IReadOnlyList<GpuTriangleBatch> batches,Matrix4x4 matrix,bool transparent,out Task<IGpuTriangleSubmission>? completion)
        {
            var source=new TaskCompletionSource<IGpuTriangleSubmission>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pending.Enqueue((target,source));completion=source.Task;return true;
        }
        public void Finish(){var p=_pending.Dequeue();p.Source.SetResult(new Submission(this,p.Target));BackgroundCapacityAvailable?.Invoke(this,EventArgs.Empty);}
        private sealed class Submission(BackgroundDevice device,GpuSurfaceWriteFrame original):IGpuTriangleSubmission
        {
            public GpuMeshUploadDiagnostics MeshDiagnostics {get;}=new(geometryUploads:1);
            public void Complete(GpuSurfaceWriteFrame target)
            {Assert.AreSame(original,target);_=target.GetResource<object>();device.Completed++;}
            public void Dispose(){device.Disposed++;if(device.FailSubmissionDispose)throw new InvalidOperationException("submission release");}
        }
    }
    [TestMethod]
    public void BackgroundCompletionOnlyPublishesOnOwnerAndResizeDiscardsUnconsumedSubmission()
    {
        var device=new BackgroundDevice();var callbacks=new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session=new TriangleSurfaceSession(callbacks.Enqueue);session.Attach(device);
        session.Resize(new(new Size(16,16),16,16,1,1));var frame=new RenderFrame(1,TimeSpan.Zero,TimeSpan.Zero);
        Assert.IsNull(session.Render(frame));Assert.IsNull(session.Render(frame));device.Finish();
        Assert.AreEqual(0,device.Completed,"CPU completion must not publish a lease on the worker.");
        var ready=session.Render(frame)!;Assert.AreEqual(1,device.Completed);Assert.AreEqual(1,device.Disposed);
        Assert.AreEqual(1L,session.Diagnostics.MeshUploads!.GeometryUploads);
        session.Content=new Cube3DContent(Matrix4x4.CreateRotationY(.2f));Assert.AreSame(ready,session.Render(frame));
        device.Finish();session.Resize(new(Size.Zero,0,0,1,2));
        Assert.IsFalse(ready.IsValid);Assert.AreEqual(1,device.Completed);Assert.AreEqual(2,device.Disposed);
        while(callbacks.TryDequeue(out var callback))callback();session.Detach();Assert.AreEqual(2,device.Released);
    }
    [TestMethod]
    public void UnsupportedBackgroundTransportIsRejectedWithoutChangingTheDefaultPath()
    {
        using var background=new TriangleSurfaceSession(action=>action());
        Assert.ThrowsExactly<NotSupportedException>(()=>background.Attach(new Device()));
        using var regular=new TriangleSurfaceSession();regular.Attach(new Device());regular.Resize(new(new Size(8,8),8,8,1,1));
        Assert.IsNotNull(regular.Render(new(1,TimeSpan.Zero,TimeSpan.Zero)));
    }

    private sealed class IndependentDevice : BackgroundDevice, IGpuIndependentBackgroundProducerFeature { }
    [TestMethod, Timeout(10000)]
    public void IndependentProducerResizeAndDetachDiscardLateWorkWithoutBlockingOwner()
    {
        var device = new IndependentDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new TriangleSurfaceSession(callbacks.Enqueue);
        session.Attach(device); session.Resize(new(new Size(16,16),16,16,1,1));
        Assert.IsNull(session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero)));
        session.Resize(new(new Size(32,32),32,32,1,2));
        Assert.AreEqual(2, device.Released);
        session.Detach(); Assert.AreEqual(4, device.Released);
        device.Finish();
        Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref device.Disposed) == 1, TimeSpan.FromSeconds(5)));
        while (callbacks.TryDequeue(out var action)) action();
        Assert.AreEqual(0,device.Completed); Assert.AreEqual(1,device.Disposed); Assert.AreEqual(4,device.Released);
    }
    private sealed class TransferDevice : BackgroundDevice, IGpuTriangleTransferSurfaceFeature { }
    private sealed class ControlledTransferDevice : BackgroundDevice, IGpuTriangleTransferSurfaceFeature, IGpuTriangleTransferControlFeature
    {
        public event EventHandler? TriangleTransferStateChanged { add { } remove { } }
        public GpuTriangleTransferStatus TriangleTransferStatus { get; private set; } = new(GpuTriangleTransferState.Ready, true, epoch:1);
        public bool RetiredDiagnostics;
        public GpuTriangleTransferDiagnostics TriangleTransferDiagnostics => RetiredDiagnostics
            ? throw new ObjectDisposedException("diagnostics") : new();
        public bool IsTransferProfilingEnabled { get; set; }
        public Task<GpuTriangleTransferStatus> ProbeTriangleTransferAsync() => Task.FromResult(TriangleTransferStatus);
        public void RetryTriangleTransfer() => TriangleTransferStatus = new(GpuTriangleTransferState.Ready, true, epoch:TriangleTransferStatus.Epoch+1);
    }
    [TestMethod]
    public void TransferEpochChangeDiscardsOldPendingResultAndPreservesCurrentScene()
    {
        var device = new ControlledTransferDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new TriangleSurfaceSession(callbacks.Enqueue, GpuTriangleBackgroundTransport.CopiedFrame) { ProfileTransfer = true };
        session.Attach(device);session.Resize(new(new Size(16,16),16,16,1,1));
        var frame = new RenderFrame(1,TimeSpan.Zero,TimeSpan.Zero);
        Assert.IsNull(session.Render(frame));
        var scene = new Cube3DContent(Matrix4x4.CreateRotationY(.3f));session.Content=scene;
        device.RetryTriangleTransfer();device.Finish();
        Assert.IsNull(session.Render(frame));Assert.AreEqual(0,device.Completed);Assert.AreEqual(1,device.Disposed);
        Assert.AreEqual(2,device.Released);Assert.IsTrue(device.IsTransferProfilingEnabled);
        device.Finish();Assert.IsNotNull(session.Render(frame));Assert.AreEqual(1,device.Completed);
        Assert.AreSame(scene,session.Content);Assert.AreEqual(2L,session.TransferStatus!.Epoch);
        while(callbacks.TryDequeue(out var callback))callback();
    }
    [TestMethod]
    public void RetiredDiagnosticOwnerDoesNotPreventDetachOrContaminateNextAttachment()
    {
        var device = new ControlledTransferDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new TriangleSurfaceSession(callbacks.Enqueue, GpuTriangleBackgroundTransport.CopiedFrame);
        session.Attach(device);session.Resize(new(new Size(16,16),16,16,1,1));
        var frame = new RenderFrame(1,TimeSpan.Zero,TimeSpan.Zero);
        session.Render(frame);device.Finish();session.Render(frame);
        device.RetiredDiagnostics=true;session.Detach();Assert.AreEqual(2,device.Released);
        session.Attach(new TransferDevice());Assert.IsNull(session.TransferStatus);
        Assert.IsNull(session.Diagnostics.TriangleTransfer);
        while(callbacks.TryDequeue(out var callback))callback();
    }

    [TestMethod]
    [Timeout(10000)]
    public void CopiedFrameResizeRetiresUnfinishedRecordingWithoutBlockingOwner()
    {
        var device = new TransferDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new TriangleSurfaceSession(callbacks.Enqueue, GpuTriangleBackgroundTransport.CopiedFrame);
        session.Attach(device); session.Resize(new(new Size(16,16),16,16,1,1));
        Assert.IsNull(session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero)));
        // Finish needs the owner event loop. Resize/Dispose must return first.
        session.Resize(new(Size.Zero,0,0,1,2));
        Assert.AreEqual(2, device.Released); Assert.AreEqual(0, device.Completed);
        session.Dispose(); device.Finish();
        Assert.IsTrue(SpinWait.SpinUntil(() => !callbacks.IsEmpty, TimeSpan.FromSeconds(5)));
        while (callbacks.TryDequeue(out var callback)) callback();
        Assert.AreEqual(0, device.Completed); Assert.AreEqual(1, device.Disposed);
    }

    [TestMethod]
    public void CopiedTransportRequiresItsOwnExplicitCapability()
    {
        using var session = new TriangleSurfaceSession(action => action(), GpuTriangleBackgroundTransport.CopiedFrame);
        Assert.ThrowsExactly<NotSupportedException>(() => session.Attach(new BackgroundDevice()));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TriangleSurfaceSession(action => action(), (GpuTriangleBackgroundTransport)7));
    }

    [TestMethod]
    public void CopiedSnapshotReleaseFailureStillRetiresEveryTarget()
    {
        var device = new TransferDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var session = new TriangleSurfaceSession(callbacks.Enqueue, GpuTriangleBackgroundTransport.CopiedFrame);
        session.Attach(device); session.Resize(new(new Size(16,16),16,16,1,1));
        Assert.IsNull(session.Render(new(1,TimeSpan.Zero,TimeSpan.Zero)));
        device.Finish(); device.FailSubmissionDispose = true;
        Assert.ThrowsExactly<InvalidOperationException>(session.Dispose);
        Assert.AreEqual(2, device.Released); Assert.AreEqual(1, device.Disposed);
        while (callbacks.TryDequeue(out var callback)) callback();
    }

    [TestMethod]
    public void BackgroundDispatchFailureRetiresPendingAndRecoversOnNextRender()
    {
        var device = new BackgroundDevice();
        var callbacks = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        var failDispatch = true;
        using var session = new TriangleSurfaceSession(action =>
        {
            if (Volatile.Read(ref failDispatch))
                throw new InvalidOperationException("Dispatcher handle not yet created.");
            callbacks.Enqueue(action);
        });
        session.Attach(device);
        session.Resize(new(new Size(16, 16), 16, 16, 1, 1));
        var frame = new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero);
        Assert.IsNull(session.Render(frame));
        device.Finish();
        Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref device.Disposed) == 1, TimeSpan.FromSeconds(5)));

        // Next Render() on UI thread must NOT throw "Background submission already released.";
        // it must dispose the abandoned write frame and enqueue a clean retry recording.
        Volatile.Write(ref failDispatch, false);
        Assert.IsNull(session.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)));
        device.Finish();
        Assert.IsTrue(SpinWait.SpinUntil(() => !callbacks.IsEmpty, TimeSpan.FromSeconds(5)));
        while (callbacks.TryDequeue(out var callback)) callback();
        var ready = session.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsNotNull(ready);
        Assert.AreEqual(1L, session.Diagnostics.SubmittedFrames);
    }

}
