using MicroSugar.Mxui.WinUI.Rendering.Interop;
using System.Numerics;
using MicroSugar.Mxui.Rendering;
using Microsoft.Graphics.Canvas;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.WinUI.Rendering.ThreeD;

// The WinUI adapter borrows the actual Win2D device and keeps its lock boundary.
// Shader/mesh/depth pipeline is shared with WinForms, not copied into a second backend.
internal sealed unsafe class WinUIDirect3D11Interop : IDisposable
{
    private readonly CanvasDevice _canvasDevice;
    private Direct3D11Device? _device;
    private Direct3D11Cube? _cube;
    private Direct3D11BackgroundRenderer? _background;
    internal GpuMeshUploadDiagnostics MeshDiagnostics => _cube!.MeshDiagnostics;
    internal string DeviceDescription => _cube!.DeviceDescription;
    internal bool HardwareAccelerated => _cube!.HardwareAccelerated;
    internal WinUIDirect3D11Interop(CanvasRenderTarget target, bool background = false)
    {
        _canvasDevice = target.Device;
        nint texture = 0;
        try
        {
            using var deviceLock = _canvasDevice.Lock();
            texture = CanvasNativeTexture.Acquire(target);
            _device = Direct3D11Device.BorrowTextureDevice(texture); _cube = new(_device);
            if(background)_background=new(_device);
        }
        catch { Dispose(); throw; }
        finally { Release(ref texture); }
    }
    internal Target CreateTarget(CanvasRenderTarget canvas, int width, int height)
    {
        using var deviceLock = _canvasDevice.Lock();
        nint texture = 0;
        try { texture = CanvasNativeTexture.Acquire(canvas); return new(_cube!.CreateNativeTarget(texture, width, height)); }
        finally { Release(ref texture); }
    }
    internal void Draw(Target target, Matrix4x4 matrix, int width, int height, bool transparent, bool drawCube)
    {
        using var deviceLock = _canvasDevice.Lock();
        _cube!.Draw(target.Native, matrix, width, height, transparent, drawCube);
    }
    internal void Draw(Target target, Matrix4x4 viewProjection, int width, int height, bool transparent, IReadOnlyList<GpuTriangleBatch> batches)
    { using var deviceLock = _canvasDevice.Lock(); _cube!.Draw(target.Native, viewProjection, width, height, transparent, batches); }
    internal void DrawScene(Target target, int width, int height, bool transparent, GpuScene3DSubmission submission)
    { using var deviceLock = _canvasDevice.Lock(); _cube!.DrawScene(target.Native, width, height, transparent, submission); }
    internal bool TryRecord(CanvasRenderTarget target,IReadOnlyList<GpuTriangleBatch> batches,System.Numerics.Matrix4x4 matrix,
        bool transparent,out Task<Direct3D11BackgroundRenderer.Commands>? result)
    {
        if(!ReferenceEquals(target.Device,_canvasDevice))throw new NotSupportedException("Foreign Canvas device.");
        using var deviceLock=_canvasDevice.Lock();nint texture=0;
        try{texture=CanvasNativeTexture.Acquire(target);return _background!.TryRecordNativeTexture(texture,(int)target.SizeInPixels.Width,(int)target.SizeInPixels.Height,batches,matrix,transparent,out result);}
        finally{Release(ref texture);}
    }
    internal bool TryRecordScene(CanvasRenderTarget target, GpuScene3DSubmission submission, bool transparent, out Task<Direct3D11BackgroundRenderer.Commands>? result)
    {
        if (!ReferenceEquals(target.Device, _canvasDevice)) throw new NotSupportedException("Foreign Canvas device.");
        using var deviceLock = _canvasDevice.Lock(); nint texture = 0;
        try { texture = CanvasNativeTexture.Acquire(target); return _background!.TryRecordSceneNativeTexture(texture, (int)target.SizeInPixels.Width, (int)target.SizeInPixels.Height, submission, transparent, out result); }
        finally { Release(ref texture); }
    }
    internal void Execute(CanvasRenderTarget target,Direct3D11BackgroundRenderer.Commands commands)
    {
        using var deviceLock=_canvasDevice.Lock();nint texture=0;
        try{texture=CanvasNativeTexture.Acquire(target);commands.ExecuteNativeTexture(texture);}
        finally{Release(ref texture);}
    }
    public void Dispose()
    {
        // Only release owned COM references here. Lock() may fail after device loss/disposal;
        // that must not prevent cleanup. Drawing/target creation retain the Win2D lock boundary.
        try { _background?.Dispose(); _background=null; _cube?.Dispose(); }
        finally { _cube = null; _device?.Dispose(); _device = null; }
    }
    internal sealed class Target(Direct3D11Cube.Target target) : IDisposable
    {
        internal Direct3D11Cube.Target Native => target;
        public void Dispose() => target.Dispose();
    }
}
