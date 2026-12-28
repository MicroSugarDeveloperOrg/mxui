using System.Diagnostics;
using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.Wasm.Rendering.ThreeD;
public sealed partial class WasmWebGl3DSession
{
    private long _version, _epoch;
    private readonly HashSet<GpuSurfaceWriteFrame> _workerWrites = new();
    private int _workerRecordings;
    private bool _pendingWorker;
    private Exception? _workerError;
    private IGpuSurfaceLease? RenderWorker(WasmWebGlSurfaceHost host, RenderSurfaceInfo info)
    {
        if (_workerError is { } error)
            throw new InvalidOperationException("Worker 3D submission failed.", error);
        if (_pendingWorker || !_dirty && _ready?.IsValid == true)
            return _ready;
        if (_workerRecordings >= 2)
        {
            Diagnostics.SkippedBusyFrames++;
            return _ready;
        }

        foreach (var slot in _slots)
        {
            if (ReferenceEquals(slot, _ready) || !slot.TryBeginWrite(out var writing))
                continue;
            string? jsonPacket = null;
            byte[]? binaryPacket = null;
            try
            {
                Render3DContent.ResolveSceneSubmission(_content, _camera, (float)(info.LogicalSize.Width / info.LogicalSize.Height), supportsSceneSubmission: true, out var sceneSubmission, out var batches, out var vp, out var compiled);
                Diagnostics.SceneCompile = compiled?.Diagnostics;
                if (sceneSubmission is not null)
                    binaryPacket = GpuScene3DBinaryPacket.Serialize(sceneSubmission, _options.TransparentBackground);
                else
                    jsonPacket = GpuTrianglePacket.Serialize(batches, vp);
            }
            catch
            {
                writing!.Dispose();
                throw;
            }

            _pendingWorker = true;
            _workerRecordings++;
            _workerWrites.Add(writing!);
            RecordWorker(host, slot, writing!, jsonPacket, binaryPacket, _epoch, _version);
            return _ready;
        }

        Diagnostics.SkippedBusyFrames++;
        return _ready;
    }

    private async void RecordWorker(WasmWebGlSurfaceHost host, IGpuSurfaceLease slot, GpuSurfaceWriteFrame writing, string? jsonPacket, byte[]? binaryPacket, long epoch, long version)
    {
        var began = Stopwatch.GetTimestamp();
        try
        {
            var target = writing.GetResource<WasmWebGlSurfaceResource>();
            using var metrics = binaryPacket is not null
                ? await WebGlWorkerInterop.DrawSceneAsync(_pipeline!, target.Target, binaryPacket, _options.TransparentBackground)
                : await WebGlWorkerInterop.DrawMeshesAsync(_pipeline!, target.Target, jsonPacket!, _options.TransparentBackground);
            if (_disposed || epoch != _epoch || !ReferenceEquals(host, _host) || !slot.IsValid)
                return;
            // The acknowledgement means CPU GL submission in this one worker
            // queue. Presentation is subsequently queued on that same context;
            // it is not a GPU completion fence or a foreign-context texture.
            writing.Publish();
            _ready = slot;
            _dirty = version != _version;
            Diagnostics.SubmittedFrames++;
            Diagnostics.LastSubmitDuration = TimeSpan.FromSeconds((double)(Stopwatch.GetTimestamp() - began) / Stopwatch.Frequency);
            Diagnostics.DeviceDescription = host.Device.GetPropertyAsString("renderer");
            Diagnostics.HardwareAccelerated = host.Device.GetPropertyAsString("hardware") switch
            {
                "yes" => true,
                "no" => false,
                _ => null
            };
            Diagnostics.MeshUploads = new((long)metrics.GetPropertyAsDouble("geometryUploads"), (long)metrics.GetPropertyAsDouble("textureUploads"), (long)metrics.GetPropertyAsDouble("uploadedBytes"), (long)metrics.GetPropertyAsDouble("cacheHits"), (long)metrics.GetPropertyAsDouble("evictions"), (long)metrics.GetPropertyAsDouble("residentBytes"), (int)metrics.GetPropertyAsDouble("residentResources"), metrics.GetPropertyAsDouble("lastDecodeMs"), metrics.GetPropertyAsDouble("lastUploadMs"), metrics.GetPropertyAsDouble("lastEncodeMs"));
        }
        catch (Exception error)
        {
            if (!_disposed && epoch == _epoch)
                _workerError = error;
        }
        finally
        {
            writing.Dispose();
            _workerWrites.Remove(writing);
            _workerRecordings--;
            if (epoch == _epoch)
                _pendingWorker = false;
            // Promise continuations resume on the browser thread. No dispatcher
            // or synchronous waiting for a worker/GPU fence is needed here.
            if (!_disposed && _host is not null)
                FrameRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
