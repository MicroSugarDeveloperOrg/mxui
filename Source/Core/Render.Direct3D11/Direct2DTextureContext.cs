using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Composition;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.Direct3D11;

/// <summary>GPU 2D texture drawing on a borrowed D3D11 device, usable without Render3D.
/// Initial primitive slice: clear, solid rectangle and same-device bitmap import.
/// Not yet a full DrawingScene/IDrawingContext implementation.</summary>
public sealed unsafe class Direct2DTextureContext : IDisposable
{
    private readonly Direct3D11Device _device;
    private nint _context, _brush;
    private bool _drawing;
    private readonly List<(GpuSurfaceReadFrame Read, nint Bitmap)> _imports = new();
    public Direct2DTextureContext(Direct3D11Device device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device)); device.Check();
        nint dxgi = 0, d2d = 0, context = 0, brush = 0;
        try
        {
            dxgi = QI(device.Device, new("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(D2D1CreateDevice(dxgi, null, &d2d));
            HR(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Table(d2d)[4])(d2d, 0, &context)); _context = context;
            var color = Vector4.One;
            HR(((delegate* unmanaged[Stdcall]<nint, Vector4*, void*, nint*, int>)Table(context)[8])(context, &color, null, &brush)); _brush = brush;
        }
        catch { Dispose(); throw; }
        finally { Release(ref d2d); Release(ref dxgi); }
    }
    public Target CreateTarget(GpuSurfaceWriteFrame writing)
    {
        Check(); var texture = writing.GetResource<Direct3D11Texture>();
        if (!ReferenceEquals(texture.Owner, _device)) throw new NotSupportedException("Use the same device instance.");
        return new Target(this, texture, CreateBitmap(texture, true));
    }
    /// <summary>Caller-owned cached import view. Reuse per texture; release before its lease
    /// during resize/detach. No hidden cache retaining disposed producers' textures.</summary>
    public SourceImage CreateSourceImage(GpuSurfaceReadFrame reading)
    {
        Check(); var texture = reading.GetResource<Direct3D11Texture>();
        if (!ReferenceEquals(texture.Owner, _device) || !_device.CanImport(reading.Descriptor))
            throw new NotSupportedException("Use the same current device instance.");
        return new SourceImage(this, texture, CreateBitmap(texture, false));
    }
    private nint CreateBitmap(Direct3D11Texture texture, bool target)
    {
        nint surface = 0, bitmap = 0;
        try
        {
            surface = QI(texture.Native, SurfaceId);
            var props = new BitmapProperties { Format = 87, AlphaMode = 1, DpiX = 96, DpiY = 96, Options = target ? 1u : 0u };
            HR(((delegate* unmanaged[Stdcall]<nint, nint, BitmapProperties*, nint*, int>)Table(_context)[62])(_context, surface, &props, &bitmap));
            return bitmap;
        }
        finally { Release(ref surface); }
    }
    public DrawingSession BeginDraw(Target target, GpuSurfaceWriteFrame writing)
    {
        Check(); if (_drawing) throw new InvalidOperationException("A GPU 2D drawing session is already active.");
        if (!ReferenceEquals(target.Owner, this) || target.Bitmap == 0 ||
            !ReferenceEquals(writing.GetResource<Direct3D11Texture>(), target.Texture) || !_device.CanImport(target.Texture.Descriptor))
            throw new NotSupportedException("Target must match the active write lease and device generation.");
        ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[74])(_context, target.Bitmap);
        ((delegate* unmanaged[Stdcall]<nint, void>)Table(_context)[48])(_context); _drawing = true;
        return new DrawingSession(this, target.Texture, writing);
    }
    private void Check() { _device.Check(); if (_context == 0) throw new ObjectDisposedException(nameof(Direct2DTextureContext)); }
    private void EndDraw()
    {
        try { HR(((delegate* unmanaged[Stdcall]<nint, ulong*, ulong*, int>)Table(_context)[49])(_context, null, null)); _device.CheckDeviceStatus(); }
        finally { _drawing = false; ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[74])(_context, 0); }
    }
    public void Dispose()
    {
        if (!_device.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread.");
        if (_drawing) throw new InvalidOperationException("Close the GPU 2D drawing session first.");
        Release(ref _brush); Release(ref _context);
    }
    public sealed class Target : IDisposable
    {
        internal readonly Direct2DTextureContext Owner;
        internal readonly Direct3D11Texture Texture;
        internal nint Bitmap;
        internal Target(Direct2DTextureContext owner, Direct3D11Texture texture, nint bitmap) { Owner = owner; Texture = texture; Bitmap = bitmap; }
        public void Dispose() { if (!Owner._device.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread."); Release(ref Bitmap); }
    }
    public sealed class SourceImage : IDisposable
    {
        internal readonly Direct2DTextureContext Owner;
        internal readonly Direct3D11Texture Texture;
        internal nint Bitmap;
        internal SourceImage(Direct2DTextureContext owner, Direct3D11Texture texture, nint bitmap) { Owner = owner; Texture = texture; Bitmap = bitmap; }
        public void Dispose() { if (!Owner._device.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread."); Release(ref Bitmap); }
    }
    public sealed class DrawingSession : IDisposable
    {
        private Direct2DTextureContext? _owner;
        private readonly Direct3D11Texture _target;
        private readonly GpuSurfaceWriteFrame _writing;
        private readonly List<(GpuSurfaceReadFrame Read, nint Bitmap)> _imports;
        internal DrawingSession(Direct2DTextureContext owner, Direct3D11Texture target, GpuSurfaceWriteFrame writing)
        { _owner = owner; _target = target; _writing = writing; _imports = owner._imports; }
        private Direct2DTextureContext Owner
        {
            get { var owner = _owner ?? throw new ObjectDisposedException(nameof(DrawingSession)); owner.Check(); _writing.GetResource<Direct3D11Texture>(); return owner; }
        }
        public void Clear(Vector4 rgba)
        { var owner = Owner; Validate(rgba); ((delegate* unmanaged[Stdcall]<nint, Vector4*, void>)Table(owner._context)[47])(owner._context, &rgba); }
        public void FillRectangle(Rect rect, Vector4 rgba)
        {
            var owner = Owner; Validate(rgba); var bounds = Bounds(rect);
            ((delegate* unmanaged[Stdcall]<nint, Vector4*, void>)Table(owner._brush)[8])(owner._brush, &rgba);
            ((delegate* unmanaged[Stdcall]<nint, Vector4*, nint, void>)Table(owner._context)[17])(owner._context, &bounds, owner._brush);
        }
        public bool DrawGpuSurface(IGpuSurfaceLease surface, Rect destination) => DrawGpuSurface(surface, destination, null);
        public bool DrawGpuSurface(IGpuSurfaceLease surface, Rect destination, SourceImage? image)
        {
            var owner = Owner; var bounds = Bounds(destination);
            if (!owner._device.CanImport(surface.Descriptor)) throw new NotSupportedException("GPU texture device/queue/generation mismatch.");
            if (!surface.TryAcquireRead(out var read)) return false;
            nint bitmap = 0;
            try
            {
                var texture = read!.GetResource<Direct3D11Texture>();
                if (ReferenceEquals(texture, _target)) throw new InvalidOperationException("A texture cannot sample itself while writing.");
                if (image is null) bitmap = owner.CreateBitmap(texture, false);
                else
                {
                    if (!ReferenceEquals(image.Owner, owner) || !ReferenceEquals(image.Texture, texture) || image.Bitmap == 0)
                        throw new NotSupportedException("Cached import view must match this context and texture.");
                    bitmap = image.Bitmap;
                    ((delegate* unmanaged[Stdcall]<nint, uint>)Table(bitmap)[1])(bitmap); // retain through EndDraw
                }
                ((delegate* unmanaged[Stdcall]<nint, nint, Vector4*, float, uint, void*, void>)Table(owner._context)[26])
                    (owner._context, bitmap, &bounds, 1, 1, null);
                // D2D batches commands until EndDraw: retain both scope and bitmap through submission.
                _imports.Add((read, bitmap)); read = null; bitmap = 0; return true;
            }
            finally { Release(ref bitmap); read?.Dispose(); }
        }
        private static Vector4 Bounds(Rect rect)
        {
            if (!double.IsFinite(rect.X) || !double.IsFinite(rect.Y) || !double.IsFinite(rect.Width) || !double.IsFinite(rect.Height) ||
                rect.Width < 0 || rect.Height < 0 || Math.Abs(rect.Right) > float.MaxValue || Math.Abs(rect.Bottom) > float.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(rect));
            return new((float)rect.X, (float)rect.Y, (float)rect.Right, (float)rect.Bottom);
        }
        private static void Validate(Vector4 color)
        { if (!float.IsFinite(color.X) || !float.IsFinite(color.Y) || !float.IsFinite(color.Z) || !float.IsFinite(color.W) || color.X < 0 || color.X > 1 || color.Y < 0 || color.Y > 1 || color.Z < 0 || color.Z > 1 || color.W < 0 || color.W > 1) throw new ArgumentOutOfRangeException(nameof(color)); }
        public void Dispose()
        {
            var owner = _owner; if (owner is null) return; owner.Check(); _owner = null;
            try { owner.EndDraw(); }
            finally { foreach (var imported in _imports) { var bitmap = imported.Bitmap; Release(ref bitmap); imported.Read.Dispose(); } _imports.Clear(); }
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapProperties
    { public uint Format, AlphaMode; public float DpiX, DpiY; public uint Options; public nint ColorContext; }
    [DllImport("d2d1.dll", ExactSpelling = true)] private static extern int D2D1CreateDevice(nint dxgi, void* properties, nint* device);
}
