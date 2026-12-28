using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Shaders;
using MicroSugar.Mxui.Rendering.Composition;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;
namespace MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;

// Private blittable COM ABI, checked against Windows SDK d3d11.h/d3d11_1.h/d2d1_1.h.
// No COM RCW, runtime reflection, shader compiler, engine dependency, readback or public raw handle.
public sealed unsafe partial class Direct3D11Cube : IDisposable
{
    private nint _device, _context, _state, _vs, _ps, _layout, _vertices, _constants, _raster;
    private readonly Direct3D11Device _owner;
    private bool _disposed;
    public string DeviceDescription { get; private set; } = string.Empty;
    public bool HardwareAccelerated { get; private set; }
    private static readonly Guid DeviceId = new("db6f6ddb-ac77-4e88-8253-819df9bbf140");
    public Direct3D11Cube(Direct3D11Device device)
    {
        _owner = device ?? throw new ArgumentNullException(nameof(device));
        try
        {
            _device = device.Device; _context = device.Context;
            ReadAdapter();
            uint level = 0; uint* levels = stackalloc uint[] { 0xb100, 0xb000, 0xa100, 0xa000 }; var deviceId = DeviceId; nint state = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, uint, uint*, uint, uint, Guid*, uint*, nint*, int>)Table(_device)[47])(_device, 0, levels, 4, 7, &deviceId, &level, &state)); _state = state;
            var vs = Shader(ShaderStage.Vertex); var ps = Shader(ShaderStage.Fragment);
            fixed (byte* vertexCode = vs, pixelCode = ps)
            {
                nint shader = 0;
                HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Table(_device)[12])(_device, vertexCode, (nuint)vs.Length, 0, &shader)); _vs = shader;
                shader = 0; HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Table(_device)[15])(_device, pixelCode, (nuint)ps.Length, 0, &shader)); _ps = shader;
                fixed (byte* position = "POSITION\0"u8, color = "COLOR\0"u8)
                {
                    InputElement* elements = stackalloc InputElement[2];
                    elements[0] = new() { Name = position, Format = 6, Offset = VertexColorShaders.PositionOffset };
                    elements[1] = new() { Name = color, Format = 2, Offset = VertexColorShaders.ColorOffset };
                    nint layout = 0;
                    HR(((delegate* unmanaged[Stdcall]<nint, InputElement*, uint, void*, nuint, nint*, int>)Table(_device)[11])(_device, elements, 2, vertexCode, (nuint)vs.Length, &layout)); _layout = layout;
                }
            }
            var mesh = Render3DCubeMesh.CreateVertices();
            var vertices = new Vertex[36];
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = new() { Position = new(mesh[i * 6], mesh[i * 6 + 1], mesh[i * 6 + 2]),
                    Color = new(mesh[i * 6 + 3], mesh[i * 6 + 4], mesh[i * 6 + 5], 1) };
            fixed (Vertex* data = vertices) _vertices = Buffer((uint)(vertices.Length * sizeof(Vertex)), 1, data);
            _constants = Buffer(VertexColorShaders.TransformBytes, 4, null);
            var raster = new RasterDesc { FillMode = 3, CullMode = 1, DepthClipEnable = 1 }; nint rasterState = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, RasterDesc*, nint*, int>)Table(_device)[22])(_device, &raster, &rasterState)); _raster = rasterState;
        }
        catch { Dispose(); throw; }
    }
    private static byte[] Shader(ShaderStage stage)
    {
        using var stream = VertexColorShaders.OpenDirect3D11Bytecode(stage);
        using var output = new MemoryStream(); stream.CopyTo(output); return output.ToArray();
    }
    private nint Buffer(uint size, uint bind, void* data)
    {
        var desc = new BufferDesc { ByteWidth = size, BindFlags = bind }; var initial = new Subresource { Data = data }; nint buffer = 0;
        HR(((delegate* unmanaged[Stdcall]<nint, BufferDesc*, Subresource*, nint*, int>)Table(_device)[3])(_device, &desc, data is null ? null : &initial, &buffer)); return buffer;
    }
    public Target CreateTarget(GpuSurfaceWriteFrame writing)
    {
        var texture = writing.GetResource<Direct3D11Texture>();
        if (!ReferenceEquals(texture.Owner, _owner)) throw new NotSupportedException("Use the same device instance.");
        var target = CreateNativeTarget(texture.Native, texture.Descriptor.PixelWidth, texture.Descriptor.PixelHeight);
        target.Descriptor = texture.Descriptor; return target;
    }
    internal Target CreateNativeTarget(nint texture, int width, int height)
    {
        _owner.Check();
        if (_disposed) throw new ObjectDisposedException(nameof(Direct3D11Cube));
        if (texture == 0 || width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(texture));
        nint rtv = 0, depth = 0, dsv = 0;
        try
        {
            HR(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Table(_device)[9])(_device, texture, null, &rtv));
            var desc = new TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = 45, SampleCount = 1, BindFlags = 64 };
            HR(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Table(_device)[5])(_device, &desc, null, &depth));
            HR(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Table(_device)[10])(_device, depth, null, &dsv));
            var target = new Target(this, rtv, dsv, depth, width, height); rtv = dsv = depth = 0; return target;
        }
        finally { Release(ref rtv); Release(ref depth); Release(ref dsv); }
    }
    public void Draw(Target target, Matrix4x4 matrix, int width, int height, bool transparent, bool drawCube)
    {
        _owner.Check();
        if (_disposed) throw new ObjectDisposedException(nameof(Direct3D11Cube));
        if (!ReferenceEquals(target.Owner, this) || target.Color == 0 || target.Width != width || target.Height != height ||
            target.Descriptor is { } descriptor && !_owner.CanImport(descriptor))
            throw new NotSupportedException("Target must belong to this pipeline and current device generation.");
        nint previous = 0; var swapped = false;
        try
        {
            if (!_owner.IsDeferred) { ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)Table(_context)[131])(_context, _state, &previous); swapped = true; }
            nint rtv = target.Color;
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Table(_context)[33])(_context, 1, &rtv, target.DepthView);
            float* clear = stackalloc float[] { 0, 0, 0, transparent ? 0 : 1 };
            ((delegate* unmanaged[Stdcall]<nint, nint, float*, void>)Table(_context)[50])(_context, rtv, clear);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, float, byte, void>)Table(_context)[53])(_context, target.DepthView, 3, 1, 0);
            if (!drawCube) { _owner.CheckDeviceStatus(); return; }
            var viewport = new Viewport { Width = width, Height = height, MaxDepth = 1 };
            ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Table(_context)[44])(_context, 1, &viewport);
            ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[43])(_context, _raster);
            ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _layout);
            uint stride = VertexColorShaders.VertexStride, offset = 0; nint vertices = _vertices;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vertices, &stride, &offset);
            ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, 4);
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _vs, null, 0);
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[9])(_context, _ps, null, 0);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _constants, 0, null, &matrix, 0, 0);
            nint constants = _constants;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[7])(_context, VertexColorShaders.TransformBinding, 1, &constants);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Table(_context)[13])(_context, 36, 0);
            // A removed D3D device makes void context calls silently discard commands.
            // Check status without waiting for GPU completion, before publishing this slot.
            _owner.CheckDeviceStatus();
        }
        finally
        {
            if (swapped) { nint ignored = 0; ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)Table(_context)[131])(_context, previous, &ignored); Release(ref ignored); }
            Release(ref previous);
        }
    }
    public void Dispose()
    {
        if (!_owner.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread.");
        if (_disposed) return; _disposed = true;
        ReleaseMesh(); Release(ref _raster); Release(ref _constants); Release(ref _vertices); Release(ref _layout);
        Release(ref _ps); Release(ref _vs); Release(ref _state); _context = _device = 0;
    }
    private void ReadAdapter()
    {
        nint dxgi = 0, adapter = 0, adapter1 = 0;
        try
        {
            dxgi = QI(_device, new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"));
            HR(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Table(dxgi)[7])(dxgi, &adapter));
            adapter1 = QI(adapter, new Guid("29038f61-3839-4626-91fd-086879011a05"));
            AdapterDesc description = default;
            HR(((delegate* unmanaged[Stdcall]<nint, AdapterDesc*, int>)Table(adapter1)[10])(adapter1, &description));
            DeviceDescription = new string(description.Description, 0, 128).TrimEnd('\0'); HardwareAccelerated = (description.Flags & 2) == 0;
        }
        finally { Release(ref adapter1); Release(ref adapter); Release(ref dxgi); }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterDesc
    { public fixed char Description[128]; public uint Vendor, Device, Subsystem, Revision; public nuint VideoBytes, SystemBytes, SharedBytes; public uint LuidLow; public int LuidHigh; public uint Flags; }
    public sealed class Target : IDisposable
    {
        internal readonly Direct3D11Cube Owner;
        internal readonly int Width, Height;
        internal GpuSurfaceDescriptor? Descriptor;
        internal nint Color, DepthView;
        private nint _depth;
        internal Target(Direct3D11Cube owner, nint color, nint depthView, nint depth, int width, int height)
        { Owner = owner; Color = color; DepthView = depthView; _depth = depth; Width = width; Height = height; }
        public void Dispose()
        {
            if (!Owner._owner.CheckAccess()) throw new InvalidOperationException("Release on the graphics thread.");
            Release(ref Color); Release(ref DepthView); Release(ref _depth);
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct InputElement { public byte* Name; public uint SemanticIndex, Format, Slot, Offset, Classification, StepRate; }
    [StructLayout(LayoutKind.Sequential)] private struct Vertex { public Vector3 Position; public Vector4 Color; }
    [StructLayout(LayoutKind.Sequential)] private struct BufferDesc { public uint ByteWidth, Usage, BindFlags, CpuAccess, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)] private struct Subresource { public void* Data; public uint Pitch, SlicePitch; }
    [StructLayout(LayoutKind.Sequential)] private struct TextureDesc { public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, BindFlags, CpuAccess, Misc; }
    [StructLayout(LayoutKind.Sequential)] private struct Viewport { public float X, Y, Width, Height, MinDepth, MaxDepth; }
    [StructLayout(LayoutKind.Sequential)] private struct RasterDesc { public uint FillMode, CullMode; public int FrontCounterClockwise, DepthBias; public float DepthBiasClamp, SlopeScaledDepthBias; public int DepthClipEnable, ScissorEnable, MultisampleEnable, AntialiasedLineEnable; }
}
