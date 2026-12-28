using System.Collections.Concurrent;
using System.Numerics;
using Metal;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.Rendering.Metal;
// Owns a second queue on the consumer's actual Metal device. Targets/device are
// borrowed and must outlive CPU submission; the calling UI retains its write scope.
// Native command buffers retain textures and events during GPU execution.
internal sealed class MetalBackgroundTriangleRenderer : IDisposable
{
    private readonly IMTLDevice _device;
    private readonly MetalQueueFence _consumer;
    private readonly GraphicsDeviceIdentity _identity;
    private readonly BlockingCollection<Job> _jobs = new(2);
    private readonly Thread _worker;
    private int _outstanding, _gpuBusy;
    private readonly object _gate = new();
    private readonly HashSet<GpuDeferredSubmissionGate> _pendingGates = new();
    private volatile bool _disposed;
    private Exception? _gpuError;
    internal Exception? RenderError => Volatile.Read(ref _gpuError);

    internal event Action? CapacityAvailable;
    private sealed record Job(IMTLTexture Color, IMTLTexture Depth, GpuTriangleBatch[]? Batches, Matrix4x4 Matrix, GpuScene3DSubmission? Scene, bool Transparent, GpuFencePoint Read, GpuDeferredSubmissionGate Publication, Action<GpuFencePoint, GpuSurfaceWriteFrame> Wait, TaskCompletionSource<IGpuTriangleSubmission> Completion);
    internal MetalBackgroundTriangleRenderer(IMTLDevice device, IMTLCommandQueue consumer, GraphicsDeviceIdentity identity, Func<bool> current)
    {
        _device = device;
        _identity = identity;
        _consumer = new(device, consumer, identity, () => !_disposed && current());
        _worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "Mxui Metal triangle queue"
        };
        try
        {
            _worker.Start();
        }
        catch
        {
            _consumer.Dispose();
            _jobs.Dispose();
            throw;
        }
    }

    internal bool TryRecord(IMTLTexture color, IMTLTexture depth, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 matrix, bool transparent, IMTLCommandBuffer? pendingConsumer, Action<Action<bool>>? observeSubmission, Action<GpuFencePoint, GpuSurfaceWriteFrame> wait, out Task<IGpuTriangleSubmission>? result)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        result = null;
        if (RenderError is { } error)
            throw new InvalidOperationException("Metal background command failed.", error);
        GpuTriangleBatch.ValidateScene(batches);
        GpuTriangleBatch.ValidateViewProjection(matrix);
        return TryRecordCore(color, depth, batches.ToArray(), matrix, null, transparent, pendingConsumer, observeSubmission, wait, out result);
    }

    internal bool TryRecordScene(IMTLTexture color, IMTLTexture depth, GpuScene3DSubmission submission, bool transparent, IMTLCommandBuffer? pendingConsumer, Action<Action<bool>>? observeSubmission, Action<GpuFencePoint, GpuSurfaceWriteFrame> wait, out Task<IGpuTriangleSubmission>? result)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        result = null;
        if (RenderError is { } error)
            throw new InvalidOperationException("Metal background command failed.", error);
        submission.Validate();
        return TryRecordCore(color, depth, null, Matrix4x4.Identity, submission, transparent, pendingConsumer, observeSubmission, wait, out result);
    }

    private bool TryRecordCore(IMTLTexture color, IMTLTexture depth, GpuTriangleBatch[]? batches, Matrix4x4 matrix, GpuScene3DSubmission? scene, bool transparent, IMTLCommandBuffer? pendingConsumer, Action<Action<bool>>? observeSubmission, Action<GpuFencePoint, GpuSurfaceWriteFrame> wait, out Task<IGpuTriangleSubmission>? result)
    {
        result = null;
        if (color.Device.Handle != _device.Handle || depth.Device.Handle != _device.Handle)
            throw new NotSupportedException("Use the actual shared Metal device.");
        if (Interlocked.Increment(ref _outstanding) > 2)
        {
            Interlocked.Decrement(ref _outstanding);
            return false;
        }

        if (Interlocked.Increment(ref _gpuBusy) > 2)
        {
            Interlocked.Decrement(ref _gpuBusy);
            Interlocked.Decrement(ref _outstanding);
            return false;
        }

        var publication = new GpuDeferredSubmissionGate();
        lock (_gate)
            _pendingGates.Add(publication);
        try
        {
            if (pendingConsumer is not null && observeSubmission is null)
                throw new NotSupportedException("Pending consumer command needs an actual publication observer.");
            if (pendingConsumer is null)
                publication.Publication(true);
            else
                observeSubmission!(publication.Publication);
            var read = pendingConsumer is null ? _consumer.Signal() : _consumer.SignalInCommand(pendingConsumer);
            var source = new TaskCompletionSource<IGpuTriangleSubmission>(TaskCreationOptions.RunContinuationsAsynchronously);
            _jobs.Add(new(color, depth, batches, matrix, scene, transparent, read, publication, wait, source));
            result = source.Task;
            return true;
        }
        catch
        {
            lock (_gate)
                _pendingGates.Remove(publication);
            publication.Cancel();
            Interlocked.Decrement(ref _gpuBusy);
            Interlocked.Decrement(ref _outstanding);
            throw;
        }
    }

    internal void Wait(GpuFencePoint point, IMTLCommandBuffer? command)
    {
        if (command is null)
            _consumer.EnqueueWait(point);
        else
            _consumer.WaitInCommand(point, command);
    }

    private void Run()
    {
        IMTLCommandQueue? queue = null;
        MetalQueueFence? fence = null;
        MetalTrianglePipeline? pipeline = null;
        Exception? failed = null;
        try
        {
            queue = _device.CreateCommandQueue() ?? throw new NotSupportedException("No Metal worker queue.");
            fence = new(_device, queue, new(GpuBackend.Metal, _identity.DeviceId, Guid.NewGuid(), _identity.Generation), () => !_disposed);
            pipeline = new(_device);
        }
        catch (Exception error)
        {
            failed = error;
        }

        try
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                var handedOff = false;
                IMTLCommandBuffer? command = null;
                var slotReleased = 0;
                void ReleaseSlot()
                {
                    if (Interlocked.Exchange(ref slotReleased, 1) == 0)
                    {
                        Interlocked.Decrement(ref _gpuBusy);
                        if (!_disposed)
                            try
                            {
                                CapacityAvailable?.Invoke();
                            }
                            catch
                            {
                            }
                    }
                }

                void FinishedGate()
                {
                    lock (_gate)
                        _pendingGates.Remove(job.Publication);
                }

                try
                {
                    if (failed is not null)
                        throw new InvalidOperationException("Metal background initialization failed.", failed);
                    command = queue!.CommandBuffer() ?? throw new InvalidOperationException("No Metal worker command.");
                    fence!.WaitInCommand(job.Read, command);
                    using var pass = new MTLRenderPassDescriptor();
                    using var color = pass.ColorAttachments[0];
                    color.Texture = job.Color;
                    color.LoadAction = MTLLoadAction.Clear;
                    color.StoreAction = MTLStoreAction.Store;
                    color.ClearColor = new(0, 0, 0, job.Transparent ? 0 : 1);
                    using var depth = pass.DepthAttachment ?? throw new InvalidOperationException("Metal depth attachment unavailable.");
                    depth.Texture = job.Depth;
                    depth.LoadAction = MTLLoadAction.Clear;
                    depth.StoreAction = MTLStoreAction.DontCare;
                    depth.ClearDepth = job.Scene?.ReversedZ == true ? 0 : 1;
                    if (job.Scene is { } scene)
                        pipeline!.EncodeScene(command, pass, scene);
                    else
                        pipeline!.Encode(command, pass, job.Batches!, job.Matrix);
                    command.AddCompletedHandler(completed =>
                    {
                        if (completed.Status == MTLCommandBufferStatus.Error)
                            Volatile.Write(ref _gpuError, new InvalidOperationException(completed.Error?.LocalizedDescription ?? "Unknown Metal GPU command failure."));
                        ReleaseSlot();
                    });
                    var point = fence.SignalInCommand(command);
                    var m = pipeline.Diagnostics;
                    var recorded = command;
                    command = null;
                    handedOff = true;
                    job.Publication.Recorded(() =>
                    {
                        try
                        {
                            recorded.Commit();
                        }
                        catch
                        {
                            ReleaseSlot();
                            throw;
                        }
                        finally
                        {
                            recorded.Dispose();
                            FinishedGate();
                        }
                    }, () =>
                    {
                        try
                        {
                            recorded.Dispose();
                        }
                        finally
                        {
                            ReleaseSlot();
                            FinishedGate();
                        }
                    });
                    var snapshot = new GpuMeshUploadDiagnostics(m.GeometryUploads, m.TextureUploads, m.UploadedBytes, m.CacheHits, m.Evictions, m.ResidentBytes, m.ResidentResources, 0, m.LastUploadDuration.TotalMilliseconds, m.LastEncodeDuration.TotalMilliseconds);
                    job.Completion.SetResult(new Submission(this, point, job.Publication, job.Wait, snapshot));
                }
                catch (Exception error)
                {
                    if (!handedOff)
                        ReleaseSlot();
                    command?.Dispose();
                    job.Publication.Cancel();
                    FinishedGate();
                    Interlocked.Decrement(ref _outstanding);
                    job.Completion.SetException(error);
                }
            }
        }
        finally
        {
            // Submission results must be consumed/disposed before this owner closes.
            pipeline?.Dispose();
            fence?.Dispose();
            queue?.Dispose();
        }
    }

    private sealed class Submission(MetalBackgroundTriangleRenderer owner, GpuFencePoint point, GpuDeferredSubmissionGate publication, Action<GpuFencePoint, GpuSurfaceWriteFrame> wait, GpuMeshUploadDiagnostics metrics) : IGpuTriangleSubmission
    {
        private int _closed;
        private bool _completed;
        public GpuMeshUploadDiagnostics MeshDiagnostics => metrics;

        public void Complete(MicroSugar.Mxui.Rendering.Composition.GpuSurfaceWriteFrame target)
        {
            if (Volatile.Read(ref _closed) != 0)
                throw new ObjectDisposedException(nameof(Submission));
            // The device closure validates the active original target and owner thread.
            publication.CheckUsable();
            if (_completed)
                throw new InvalidOperationException("Submission already consumed.");
            wait(point, target);
            _completed = true;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) == 0)
            {
                if (!_completed)
                    publication.Cancel();
                Interlocked.Decrement(ref owner._outstanding);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        GpuDeferredSubmissionGate[] pending;
        lock (_gate)
            pending = _pendingGates.ToArray();
        foreach (var gate in pending)
            gate.Cancel();
        _jobs.CompleteAdding();
        _worker.Join();
        _jobs.Dispose();
        _consumer.Dispose();
        CapacityAvailable = null;
    }
}
