using System.Collections.Concurrent;
using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;

#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
// Only copied scene values and shared color names cross the thread boundary.
// FBO/VAO ownership is context-local; no toolkit or Skia GRContext enters the worker.
internal sealed unsafe class GlBackgroundTriangleRenderer : IDisposable
{
    private readonly NativeGlSharedContext.Source _source;
    private readonly GlApi _consumer;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly ConcurrentQueue<nint> _failedReads = new();
    private readonly BlockingCollection<Action<GlApi, GlTrianglePipeline>> _work = new();
    private readonly Thread _worker;
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<nint> _fences = new(); // worker only
    private readonly object _gate = new();
    private volatile bool _disposed;
    private Exception? _error;
    private int _outstanding;
    internal Exception? RenderError => Volatile.Read(ref _error);

    internal event Action? CapacityAvailable;
    internal GlBackgroundTriangleRenderer(GlApi consumer, Func<IGlWorkerContext>? contextFactory = null)
    {
        _consumer = consumer;
        _source = NativeGlSharedContext.Capture(consumer.IsEs, contextFactory);
        _worker = new Thread(Run)
        {
            IsBackground = true,
            Name = "Mxui shared GL triangles"
        };
        try
        {
            _worker.Start();
        }
        catch
        {
            _source.Cancel?.Invoke();
            _work.Dispose();
            _stop.Dispose();
            throw;
        }
    }

    private void Run()
    {
        NativeGlSharedContext? native = null;
        GlApi? gl = null;
        GlTrianglePipeline? pipeline = null;
        try
        {
            native = _source.Create();
            using (native.EnterCurrent(_stop.Token))
            {
                gl = new(native.Resolve, _consumer.IsEs); pipeline = new(gl);
            }
            foreach (var work in _work.GetConsumingEnumerable())
            {
                IDisposable? current = null;
                try
                {
                    current = native.EnterCurrent(_stop.Token);
                }
                catch (Exception error)
                {
                    // This item was already dequeued. Fail it before draining
                    // the remaining items, or resize/close could await it forever.
                    Volatile.Write(ref _error, error);
                    work(null!, null!);
                    throw;
                }

                try { work(gl, pipeline); } finally { current?.Dispose(); }
            }
        }
        catch (Exception error)
        {
            Volatile.Write(ref _error, error);
            // Initialization/binding failure completes every pending task. Failed
            // reads go back to the consumer for cleanup; no lost-context GL call.
            foreach (var work in _work.GetConsumingEnumerable())
                work(null!, null!);
        }
        finally
        {
            var releasePipeline = pipeline?.DetachCleanup();
            void Cleanup()
            {
                try
                {
                    if (gl is not null)
                    {
                        foreach (var fence in _fences) gl.DeleteSync(fence);
                        releasePipeline?.Invoke();
                    }
                }
                catch (Exception error) { Volatile.Write(ref _error, error); }
                finally { _fences.Clear(); gl?.Dispose(); }
            }
            try { if (native is not null) native.Retire(Cleanup); else _source.Cancel?.Invoke(); }
            catch (Exception error) { Volatile.Write(ref _error, error); }
        }
    }

    internal bool TryRecord(GpuSurfaceWriteFrame original, GlTriangleDevice.TriangleTarget target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 matrix, bool transparent, out Task<IGpuTriangleSubmission>? result)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        result = null;
        DrainFailedReads();
        if (!_source.IsCurrent())
            throw new InvalidOperationException("Use the actual consumer GL context.");
        if (RenderError is { } error)
            throw new InvalidOperationException("GL worker failed.", error);
        GpuTriangleBatch.ValidateScene(batches);
        GpuTriangleBatch.ValidateViewProjection(matrix);
        var snapshot = batches.ToArray();
        return TryRecordCore(original, target, (pipeline, fbo, width, height) => pipeline.Draw(fbo, width, height, snapshot, matrix, transparent), out result);
    }

    internal bool TryRecordScene(GpuSurfaceWriteFrame original, GlTriangleDevice.TriangleTarget target, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? result)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        result = null;
        DrainFailedReads();
        if (!_source.IsCurrent())
            throw new InvalidOperationException("Use the actual consumer GL context.");
        if (RenderError is { } error)
            throw new InvalidOperationException("GL worker failed.", error);
        submission.Validate();
        return TryRecordCore(original, target, (pipeline, fbo, width, height) => pipeline.DrawScene(fbo, width, height, submission, transparent), out result);
    }

    private bool TryRecordCore(GpuSurfaceWriteFrame original, GlTriangleDevice.TriangleTarget target, Action<GlTrianglePipeline, uint, int, int> draw, out Task<IGpuTriangleSubmission>? result)
    {
        result = null;
        if (Interlocked.Increment(ref _outstanding) > 2)
        {
            Interlocked.Decrement(ref _outstanding);
            return false;
        }

        nint read = 0;
        try
        {
            read = _consumer.FenceSync(0x9117, 0);
            if (read == 0)
                throw new InvalidOperationException("Consumer GL fence unavailable.");
            _consumer.Flush();
            _consumer.CheckError();
            var completion = new TaskCompletionSource<IGpuTriangleSubmission>(TaskCreationOptions.RunContinuationsAsynchronously);
            var borrowedRead = read;
            _work.Add((gl, pipeline) =>
            {
                uint fbo = 0;
                nint written = 0;
                var handedOff = false;
                try
                {
                    if (RenderError is { } failed)
                        throw new InvalidOperationException("GL worker unavailable.", failed);
                    gl.WaitSync(borrowedRead, 0, ulong.MaxValue);
                    gl.DeleteSync(borrowedRead);
                    borrowedRead = 0;
                    var t = target.Target.Texture;
                    gl.GenFramebuffers(1, &fbo);
                    gl.BindFramebuffer(0x8d40, fbo);
                    gl.FramebufferTexture2D(0x8d40, 0x8ce0, 0x0de1, t.Handle, 0);
                    // Renderbuffers are shareable. The lease exclusively owns
                    // both color and depth; borrow its depth storage rather than
                    // allocating an unbudgeted extra attachment per worker job.
                    gl.FramebufferRenderbuffer(0x8d40, 0x821a, 0x8d41, target.Target.Stencil);
                    if (fbo == 0 || gl.CheckFramebufferStatus(0x8d40) != 0x8cd5)
                        throw new InvalidOperationException("Worker GL target incomplete.");
                    draw(pipeline, fbo, t.Width, t.Height);
                    written = gl.FenceSync(0x9117, 0);
                    if (written == 0)
                        throw new InvalidOperationException("Producer GL fence unavailable.");
                    gl.Flush();
                    gl.CheckError();
                    _fences.Add(written);
                    var m = pipeline.Diagnostics;
                    var d = new GpuMeshUploadDiagnostics(m.GeometryUploads, m.TextureUploads, m.UploadedBytes, m.CacheHits, m.Evictions, m.ResidentBytes, m.ResidentResources, 0, m.LastUploadDuration.TotalMilliseconds, m.LastEncodeDuration.TotalMilliseconds);
                    completion.SetResult(new Submission(this, original, target, written, d));
                    handedOff = true;
                }
                catch (Exception failure)
                {
                    Volatile.Write(ref _error, failure);
                    completion.TrySetException(failure);
                }
                finally
                {
                    if (gl is null && borrowedRead != 0)
                        _failedReads.Enqueue(borrowedRead);
                    if (gl is not null)
                    {
                        if (borrowedRead != 0)
                            gl.DeleteSync(borrowedRead);
                        if (!handedOff && written != 0)
                            gl.DeleteSync(written);
                        if (fbo != 0)
                        {
                            gl.BindFramebuffer(0x8d40, 0);
                            gl.DeleteFramebuffers(1, &fbo);
                        }
                    }

                    if (!handedOff)
                        ReleaseSlot();
                }
            });
            read = 0;
            result = completion.Task;
            return true;
        }
        catch
        {
            if (read != 0)
                _consumer.DeleteSync(read);
            ReleaseSlot();
            throw;
        }
    }

    private void ReleaseSlot()
    {
        Interlocked.Decrement(ref _outstanding);
        if (!_disposed)
            try
            {
                CapacityAvailable?.Invoke();
            }
            catch
            { /* A subscriber must not strand worker cleanup. */
            }
    }

    private sealed class Submission(GlBackgroundTriangleRenderer owner, GpuSurfaceWriteFrame original, GlTriangleDevice.TriangleTarget target, nint fence, GpuMeshUploadDiagnostics diagnostics) : IGpuTriangleSubmission
    {
        private bool _closed, _completed;
        public GpuMeshUploadDiagnostics MeshDiagnostics => diagnostics;

        public void Complete(GpuSurfaceWriteFrame frame)
        {
            lock (owner._gate)
            {
                ObjectDisposedException.ThrowIf(_closed || owner._disposed, this);
                if (_completed)
                    throw new InvalidOperationException("GL submission is one-shot.");
                if (Environment.CurrentManagedThreadId != owner._thread || !owner._source.IsCurrent() || target.Retired || !ReferenceEquals(frame, original) || frame.GetResource<GlTriangleDevice.TriangleTarget>() != target)
                    throw new InvalidOperationException("Complete on the original live target and consumer GL context.");
                owner._consumer.WaitSync(fence, 0, ulong.MaxValue);
                owner._consumer.CheckError();
                _completed = true;
            }
        }

        public void Dispose()
        {
            lock (owner._gate)
            {
                if (_closed)
                    return;
                _closed = true;
                if (!owner._disposed)
                    owner._work.Add((gl, _) =>
                    {
                        if (gl is not null && owner._fences.Remove(fence))
                            gl.DeleteSync(fence);
                    });
            }

            owner.ReleaseSlot();
        }
    }

    private void DrainFailedReads()
    {
        if (_source.IsCurrent())
            while (_failedReads.TryDequeue(out var read))
                _consumer.DeleteSync(read);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _stop.Cancel();
            _work.CompleteAdding();
        }

        // Join bounded CPU recording only; never glFinish or a CPU GPU wait.
        _worker.Join();
        DrainFailedReads();
        _work.Dispose();
        _stop.Dispose();
    }
}
