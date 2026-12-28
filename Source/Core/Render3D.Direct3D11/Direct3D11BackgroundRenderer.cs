using System.Collections.Concurrent;
using System.Numerics;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
/// <summary>Explicit same-device background command recording. D3D11 has one
/// immediate submission queue, not a second hardware queue. Keep the UI write scope
/// active until Commands.Execute returns. No worker accesses a lease or UI context.
/// At most two recordings (including returned undisposed results) may be outstanding.</summary>
public sealed unsafe class Direct3D11BackgroundRenderer : IDisposable
{
    private readonly Direct3D11Device _owner;
    private readonly GraphicsDeviceIdentity _identity;
    private readonly BlockingCollection<Job> _jobs = new(2);
    private readonly Thread _worker;
    public GraphicsDeviceIdentity Identity => _identity;

    private int _outstanding;
    private bool _disposed;
    private sealed record Job(nint Texture, int Width, int Height, GpuTriangleBatch[]? Batches, Matrix4x4 Matrix, GpuScene3DSubmission? Scene, bool Transparent, TaskCompletionSource<Commands> Completion);
    public Direct3D11BackgroundRenderer(Direct3D11Device owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
        owner.CheckDeviceStatus();
        _identity = owner.Identity;
        var device = owner.RetainNativeDevice();
        _worker = new Thread(() => Run(device))
        {
            IsBackground = true,
            Name = "Mxui D3D11 recording"
        };
        try
        {
            _worker.Start();
        }
        catch
        {
            Release(ref device);
            _jobs.Dispose();
            throw;
        }
    }

    public bool TryRecord(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent, out Task<Commands>? completion)
    {
        _owner.CheckDeviceStatus();
        ObjectDisposedException.ThrowIf(_disposed, this);
        completion = null;
        GpuTriangleBatch.ValidateScene(batches);
        // Also validate matrix before handing any native resource to the worker.
        GpuTriangleBatch.ValidateViewProjection(viewProjection);
        var texture = target.GetResource<Direct3D11Texture>();
        if (!ReferenceEquals(texture.Owner, _owner) || !_owner.Identity.Owns(texture.Descriptor) || _owner.Identity.Generation != _identity.Generation)
            throw new NotSupportedException("Use a current texture from the recording device.");
        return TryRecordNativeTexture(texture.Native, texture.Descriptor.PixelWidth, texture.Descriptor.PixelHeight, batches, viewProjection, transparent, out completion);
    }

    public bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent, out Task<Commands>? completion)
    {
        _owner.CheckDeviceStatus();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        completion = null;
        submission.Validate();
        var texture = target.GetResource<Direct3D11Texture>();
        if (!ReferenceEquals(texture.Owner, _owner) || !_owner.Identity.Owns(texture.Descriptor) || _owner.Identity.Generation != _identity.Generation)
            throw new NotSupportedException("Use a current texture from the recording device.");
        return TryRecordSceneNativeTexture(texture.Native, texture.Descriptor.PixelWidth, texture.Descriptor.PixelHeight, submission, transparent, out completion);
    }

    // WinUI uses this inside its real CanvasDevice lock, preserving its existing
    // output lease instead of constructing an alias lease with invented identity.
    internal bool TryRecordNativeTexture(nint nativeTexture, int width, int height, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent, out Task<Commands>? completion)
    {
        _owner.CheckDeviceStatus();
        ObjectDisposedException.ThrowIf(_disposed, this);
        completion = null;
        if (_owner.Identity.Generation != _identity.Generation)
            throw new NotSupportedException("Stale recording generation.");
        GpuTriangleBatch.ValidateScene(batches);
        GpuTriangleBatch.ValidateViewProjection(viewProjection);
        return TryRecordNativeCore(nativeTexture, width, height, batches.ToArray(), viewProjection, null, transparent, out completion);
    }

    internal bool TryRecordSceneNativeTexture(nint nativeTexture, int width, int height, GpuScene3DSubmission submission, bool transparent, out Task<Commands>? completion)
    {
        _owner.CheckDeviceStatus();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        completion = null;
        if (_owner.Identity.Generation != _identity.Generation)
            throw new NotSupportedException("Stale recording generation.");
        submission.Validate();
        return TryRecordNativeCore(nativeTexture, width, height, null, Matrix4x4.Identity, submission, transparent, out completion);
    }

    private bool TryRecordNativeCore(nint nativeTexture, int width, int height, GpuTriangleBatch[]? batches, Matrix4x4 viewProjection, GpuScene3DSubmission? scene, bool transparent, out Task<Commands>? completion)
    {
        completion = null;
        nint device = 0, device1 = 0;
        try
        {
            ((delegate* unmanaged[Stdcall]<nint, nint*, void> )Table(nativeTexture)[3])(nativeTexture, &device);
            device1 = QI(device, new("a04bfb29-08ef-43d6-a49c-a9bdbdcbe686"));
            if (device1 != _owner.Device)
                throw new NotSupportedException("Foreign native texture device.");
        }
        finally
        {
            Release(ref device1);
            Release(ref device);
        }

        if (Interlocked.Increment(ref _outstanding) > 2)
        {
            Interlocked.Decrement(ref _outstanding);
            return false;
        }

        var pointer = nativeTexture;
        ((delegate* unmanaged[Stdcall]<nint, uint> )Table(pointer)[1])(pointer);
        try
        {
            var source = new TaskCompletionSource<Commands>(TaskCreationOptions.RunContinuationsAsynchronously);
            var job = new Job(pointer, width, height, batches, viewProjection, scene, transparent, source);
            _jobs.Add(job);
            completion = source.Task;
            return true;
        }
        catch
        {
            Release(ref pointer);
            Interlocked.Decrement(ref _outstanding);
            throw;
        }
    }

    private void Run(nint retainedDevice)
    {
        Direct3D11Device? device = null;
        Direct3D11Cube? pipeline = null;
        Exception? initializationFailure = null;
        try
        {
            device = Direct3D11Device.CreateDeferred(retainedDevice, _identity);
            retainedDevice = 0;
            pipeline = new(device);
        }
        catch (Exception error)
        {
            initializationFailure = error;
            retainedDevice = 0;
        }

        try
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                var texture = job.Texture;
                nint commands = 0;
                try
                {
                    if (initializationFailure is not null)
                        throw new InvalidOperationException("Background context initialization failed.", initializationFailure);
                    using (var target = pipeline!.CreateNativeTarget(texture, job.Width, job.Height))
                    {
                        if (job.Scene is { } scene)
                            pipeline.DrawScene(target, job.Width, job.Height, job.Transparent, scene);
                        else
                            pipeline.Draw(target, job.Matrix, job.Width, job.Height, job.Transparent, job.Batches!);
                    }
                    commands = device!.FinishRecording();
                    var metrics = pipeline!.MeshDiagnostics;
                    var snapshot = new GpuMeshUploadDiagnostics(metrics.GeometryUploads, metrics.TextureUploads, metrics.UploadedBytes, metrics.CacheHits, metrics.Evictions, metrics.ResidentBytes, metrics.ResidentResources, metrics.LastDecodeDuration.TotalMilliseconds, metrics.LastUploadDuration.TotalMilliseconds, metrics.LastEncodeDuration.TotalMilliseconds);
                    job.Completion.SetResult(new(this, commands, texture, snapshot));
                    commands = texture = 0;
                }
                catch (Exception error)
                {
                    // Discard a partly recorded list before the next independent frame.
                    if (device is not null)
                    {
                        try
                        {
                            var discarded = device.FinishRecording();
                            Release(ref discarded);
                        }
                        catch
                        {
                        }
                    }

                    job.Completion.SetException(error);
                    Interlocked.Decrement(ref _outstanding);
                }
                finally
                {
                    Release(ref commands);
                    Release(ref texture);
                }
            }
        }
        finally
        {
            pipeline?.Dispose();
            device?.Dispose();
            Release(ref retainedDevice);
        }
    }

    public void Dispose()
    {
        _owner.Check();
        if (_disposed)
            return;
        _disposed = true;
        _jobs.CompleteAdding();
        _worker.Join();
        _jobs.Dispose();
    }

    /// <summary>One-shot immutable native command list. Execute only on the owner
    /// thread with the original still-active write scope; publication stays the caller's job.</summary>
    public sealed class Commands : IDisposable
    {
        private readonly Direct3D11BackgroundRenderer _renderer;
        private nint _commands, _texture;
        private bool _executed;
        private readonly object _gate = new();
        public GpuMeshUploadDiagnostics MeshDiagnostics { get; }

        internal Commands(Direct3D11BackgroundRenderer renderer, nint commands, nint texture, GpuMeshUploadDiagnostics diagnostics)
        {
            _renderer = renderer;
            _commands = commands;
            _texture = texture;
            MeshDiagnostics = diagnostics;
        }

        public void Execute(GpuSurfaceWriteFrame target)
        {
            _renderer._owner.Check();
            var texture = target.GetResource<Direct3D11Texture>();
            if (!ReferenceEquals(texture.Owner, _renderer._owner))
                throw new NotSupportedException("Foreign target device.");
            ExecuteNativeTexture(texture.Native);
        }

        internal void ExecuteNativeTexture(nint texture)
        {
            _renderer._owner.Check();
            lock (_gate)
            {
                if (_commands == 0)
                    throw new ObjectDisposedException(nameof(Commands));
                if (_renderer._disposed || _executed)
                    throw new InvalidOperationException("Recording is closed or already executed.");
                if (texture != _texture)
                    throw new NotSupportedException("Execute against the original active target.");
                _renderer._owner.ExecuteRecording(_commands, _renderer._identity);
                _executed = true;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                var commands = Interlocked.Exchange(ref _commands, 0);
                if (commands == 0)
                    return;
                Release(ref commands);
                Release(ref _texture);
                Interlocked.Decrement(ref _renderer._outstanding);
            }
        }
    }
}
