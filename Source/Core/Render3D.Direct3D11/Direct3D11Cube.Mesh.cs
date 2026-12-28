using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Shaders;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;
public sealed unsafe partial class Direct3D11Cube : IGpuMeshDiagnosticsFeature
{
    public GpuMeshUploadDiagnostics MeshDiagnostics { get; } = new();
    private GpuMeshResourceCache<MeshGeometry>? _meshGeometry;
    private GpuMeshResourceCache<MeshImage>? _meshImages;
    private GpuMeshResourceCache<PrimitiveGeometry>? _primitiveGeometry;
    private sealed class MeshGeometry(nint vertices, nint indices) : IDisposable
    {
        internal nint Vertices = vertices, Indices = indices;
        public void Dispose() { Release(ref Indices); Release(ref Vertices); }
    }
    private sealed class PrimitiveGeometry(nint vertices) : IDisposable
    {
        internal nint Vertices = vertices;
        public void Dispose() => Release(ref Vertices);
    }
    private sealed class MeshImage(nint texture, nint view) : IDisposable
    {
        internal nint Texture = texture, View = view;
        public void Dispose() { Release(ref View); Release(ref Texture); }
    }
    private nint _meshBlend, _meshBlendDepth, _meshNoDepth;
    private nint _rasterCullBack, _rasterCullFront, _rasterWireframe;
    private nint _meshVs, _meshPs, _meshLayout, _meshConstants, _meshSampler;
    private void EnsureMesh()
    {
        if (_meshVs != 0)
            return;
        try
        {
            var vs = BasicMeshShaders.Direct3DVertex;
            var ps = BasicMeshShaders.Direct3DFragment;
            fixed (byte* v = vs, p = ps)
            {
                nint shader = 0;
                HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int> )Table(_device)[12])(_device, v, (nuint)vs.Length, 0, &shader));
                _meshVs = shader;
                shader = 0;
                HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int> )Table(_device)[15])(_device, p, (nuint)ps.Length, 0, &shader));
                _meshPs = shader;
                fixed (byte* position = "POSITION\0"u8, normal = "NORMAL\0"u8, color = "COLOR\0"u8, uv = "TEXCOORD\0"u8)
                {
                    InputElement* elements = stackalloc InputElement[4];
                    elements[0] = new()
                    {
                        Name = position,
                        Format = 6,
                        Offset = 0
                    };
                    elements[1] = new()
                    {
                        Name = normal,
                        Format = 6,
                        Offset = 12
                    };
                    elements[2] = new()
                    {
                        Name = color,
                        Format = 2,
                        Offset = 24
                    };
                    elements[3] = new()
                    {
                        Name = uv,
                        Format = 16,
                        Offset = 40
                    };
                    nint layout = 0;
                    HR(((delegate* unmanaged[Stdcall]<nint, InputElement*, uint, void*, nuint, nint*, int> )Table(_device)[11])(_device, elements, 4, v, (nuint)vs.Length, &layout));
                    _meshLayout = layout;
                }
            }

            _meshConstants = Buffer(BasicMeshShaders.UniformBytes, 4, null);
            var sampler = new MeshSamplerDesc
            {
                Filter = 0x15,
                AddressU = 3,
                AddressV = 3,
                AddressW = 3,
                Comparison = 8,
                MaxLod = float.MaxValue
            };
            nint result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, MeshSamplerDesc*, nint*, int> )Table(_device)[23])(_device, &sampler, &result));
            _meshSampler = result;
            MeshBlendDesc blend = default;
            blend.Target = new() { Enabled = 1, Source = 2, Destination = 6, Operation = 1,
                AlphaSource = 2, AlphaDestination = 6, AlphaOperation = 1, Mask = 15 };
            result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint,MeshBlendDesc*,nint*,int>)Table(_device)[20])(_device,&blend,&result)); _meshBlend=result;
            var depth = new MeshDepthDesc { Enabled=1, WriteMask=0, Function=2, ReadMask=255, WriteStencilMask=255,
                Front=new(){Fail=1,DepthFail=1,Pass=1,Function=8},Back=new(){Fail=1,DepthFail=1,Pass=1,Function=8} };
            result=0;
            HR(((delegate* unmanaged[Stdcall]<nint,MeshDepthDesc*,nint*,int>)Table(_device)[21])(_device,&depth,&result)); _meshBlendDepth=result;
            var noDepth = new MeshDepthDesc { Enabled=0, WriteMask=0, Function=8, ReadMask=255, WriteStencilMask=255,
                Front=new(){Fail=1,DepthFail=1,Pass=1,Function=8},Back=new(){Fail=1,DepthFail=1,Pass=1,Function=8} };
            result=0;
            HR(((delegate* unmanaged[Stdcall]<nint,MeshDepthDesc*,nint*,int>)Table(_device)[21])(_device,&noDepth,&result)); _meshNoDepth=result;
            var rcBack = new RasterDesc { FillMode = 3, CullMode = 3, FrontCounterClockwise = 1, DepthClipEnable = 1 };
            result = 0; HR(((delegate* unmanaged[Stdcall]<nint, RasterDesc*, nint*, int>)Table(_device)[22])(_device, &rcBack, &result)); _rasterCullBack = result;
            var rcFront = new RasterDesc { FillMode = 3, CullMode = 2, FrontCounterClockwise = 1, DepthClipEnable = 1 };
            result = 0; HR(((delegate* unmanaged[Stdcall]<nint, RasterDesc*, nint*, int>)Table(_device)[22])(_device, &rcFront, &result)); _rasterCullFront = result;
            var rcWire = new RasterDesc { FillMode = 2, CullMode = 1, FrontCounterClockwise = 1, DepthBias = -100, SlopeScaledDepthBias = -1.5f, DepthClipEnable = 1 };
            result = 0; HR(((delegate* unmanaged[Stdcall]<nint, RasterDesc*, nint*, int>)Table(_device)[22])(_device, &rcWire, &result)); _rasterWireframe = result;
        }
        catch
        {
            ReleaseMesh();
            throw;
        }
    }

    public void Draw(Target target, Matrix4x4 viewProjection, int width, int height, bool transparent, IReadOnlyList<GpuTriangleBatch> batches)
    {
        _owner.Check();
        ObjectDisposedException.ThrowIf(_disposed, this);
        batches = GpuTriangleBatch.OrderForRendering(batches, viewProjection);
        if (target.Owner != this || target.Color == 0 || target.Width != width || target.Height != height || target.Descriptor is { } d && !_owner.CanImport(d))
            throw new NotSupportedException("Use a current same-device target.");
        EnsureMesh();
        _meshGeometry ??= new(GpuMeshResourceKind.Geometry, MeshDiagnostics);
        _meshImages ??= new(GpuMeshResourceKind.Texture, MeshDiagnostics);
        MeshDiagnostics.BeginFrame();
        nint previous = 0;
        bool swapped = false;
        try
        {
            if (!_owner.IsDeferred)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void> )Table(_context)[131])(_context, _state, &previous);
                swapped = true;
            }
            var rtv = target.Color;
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void> )Table(_context)[33])(_context, 1, &rtv, target.DepthView);
            float* clear = stackalloc float[]
            {
                0,
                0,
                0,
                transparent ? 0 : 1
            };
            ((delegate* unmanaged[Stdcall]<nint, nint, float*, void> )Table(_context)[50])(_context, rtv, clear);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, float, byte, void> )Table(_context)[53])(_context, target.DepthView, 3, 1, 0);
            var viewport = new Viewport
            {
                Width = width,
                Height = height,
                MaxDepth = 1
            };
            ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void> )Table(_context)[44])(_context, 1, &viewport);
            ((delegate* unmanaged[Stdcall]<nint, nint, void> )Table(_context)[43])(_context, _raster);
            ((delegate* unmanaged[Stdcall]<nint, nint, void> )Table(_context)[17])(_context, _meshLayout);
            ((delegate* unmanaged[Stdcall]<nint, uint, void> )Table(_context)[24])(_context, 4);
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void> )Table(_context)[11])(_context, _meshVs, null, 0);
            ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void> )Table(_context)[9])(_context, _meshPs, null, 0);
            var constants = _meshConstants;
            var sampler = _meshSampler;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void> )Table(_context)[7])(_context, 0, 1, &constants);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void> )Table(_context)[16])(_context, 0, 1, &constants);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void> )Table(_context)[10])(_context, 0, 1, &sampler);
            foreach (var batch in batches)
            {
                var blend = batch.AlphaMode == GpuMeshAlphaMode.Blend;
                ((delegate* unmanaged[Stdcall]<nint,nint,float*,uint,void>)Table(_context)[35])(_context,blend?_meshBlend:0,null,uint.MaxValue);
                ((delegate* unmanaged[Stdcall]<nint,nint,uint,void>)Table(_context)[36])(_context,blend?_meshBlendDepth:0,0);
                var u = batch.Uniforms(viewProjection);
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, constants, 0, null, &u, 0, 0);
                var geometry = _meshGeometry.GetOrCreate(batch.GeometryId,
                    ((long)batch.Vertices.Length + batch.Indices.Length) * 4, () => CreateMeshGeometry(batch));
                var image = _meshImages.GetOrCreate(batch.Texture?.ResourceId ?? 0,
                    batch.Texture?.Pixels.Length ?? 4, () => CreateMeshImage(batch.Texture));
                var vb = geometry.Vertices;
                uint stride = BasicMeshShaders.VertexStride, offset = 0;
                ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vb, &stride, &offset);
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, void>)Table(_context)[19])(_context, geometry.Indices, 42, 0);
                var srv = image.View;
                ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[8])(_context, 0, 1, &srv);
                ((delegate* unmanaged[Stdcall]<nint, uint, uint, int, void>)Table(_context)[12])(_context, (uint)batch.Indices.Length, 0, 0);
            }

            _owner.CheckDeviceStatus();
        }
        finally
        {
            if (swapped)
            {
                nint ignored = 0;
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void> )Table(_context)[131])(_context, previous, &ignored);
                Release(ref ignored);
            }

            Release(ref previous);
            MeshDiagnostics.EndFrame();
        }
    }

    private PrimitiveGeometry CreatePrimitiveGeometry(ReadOnlySpan<float> vertices)
    {
        nint vb = 0;
        try
        {
            fixed (float* v = vertices) vb = Buffer(checked((uint)vertices.Length * 4), 1, v);
            return new(vb);
        }
        catch { Release(ref vb); throw; }
    }

    private MeshGeometry CreateMeshGeometry(GpuTriangleBatch batch)
    {
        nint vertices = 0, indices = 0;
        try
        {
            fixed (float* v = batch.Vertices.Span) vertices = Buffer(checked((uint)batch.Vertices.Length * 4), 1, v);
            fixed (uint* i = batch.Indices.Span) indices = Buffer(checked((uint)batch.Indices.Length * 4), 2, i);
            return new(vertices, indices);
        }
        catch { Release(ref indices); Release(ref vertices); throw; }
    }
    private MeshImage CreateMeshImage(GpuTextureData? image)
    {
        nint texture = 0, view = 0;
        try
        {
            byte[] white = [255,255,255,255];
            var pixels = image is null ? white.AsSpan() : image.Pixels.Span;
            var desc = new TextureDesc
            {
                Width = (uint)(image?.Width ?? 1), Height = (uint)(image?.Height ?? 1),
                MipLevels = 1, ArraySize = 1, Format = 28, SampleCount = 1, BindFlags = 8
            };
            fixed (byte* data = pixels)
            {
                var sub = new Subresource { Data = data, Pitch = desc.Width * 4 };
                HR(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, Subresource*, nint*, int>)Table(_device)[5])(_device, &desc, &sub, &texture));
            }
            HR(((delegate* unmanaged[Stdcall]<nint, nint, void*, nint*, int>)Table(_device)[7])(_device, texture, null, &view));
            return new(texture, view);
        }
        catch { Release(ref view); Release(ref texture); throw; }
    }

    private void ReleaseMesh()
    {
        ReleaseScene3D();
        _meshGeometry?.Dispose(); _meshGeometry = null;
        _meshImages?.Dispose(); _meshImages = null;
        _primitiveGeometry?.Dispose(); _primitiveGeometry = null;
        Release(ref _rasterWireframe); Release(ref _rasterCullFront); Release(ref _rasterCullBack);
        Release(ref _meshNoDepth); Release(ref _meshBlend); Release(ref _meshBlendDepth);
        Release(ref _meshSampler);
        Release(ref _meshConstants);
        Release(ref _meshLayout);
        Release(ref _meshPs);
        Release(ref _meshVs);
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct MeshSamplerDesc
    {
        public uint Filter, AddressU, AddressV, AddressW;
        public float MipBias;
        public uint Anisotropy, Comparison;
        public fixed float Border[4];
        public float MinLod, MaxLod;
    }
}

public sealed unsafe partial class Direct3D11Cube
{
    [StructLayout(LayoutKind.Sequential)] private struct MeshBlendTarget
    { public int Enabled; public uint Source,Destination,Operation,AlphaSource,AlphaDestination,AlphaOperation; public byte Mask; }
    [StructLayout(LayoutKind.Sequential)] private struct MeshBlendDesc
    { public int AlphaToCoverage,Independent; public MeshBlendTarget Target,T1,T2,T3,T4,T5,T6,T7; }
    [StructLayout(LayoutKind.Sequential)] private struct MeshStencilFace { public uint Fail,DepthFail,Pass,Function; }
    [StructLayout(LayoutKind.Sequential)] private struct MeshDepthDesc
    { public int Enabled; public uint WriteMask,Function; public int StencilEnabled; public byte ReadMask,WriteStencilMask; public MeshStencilFace Front,Back; }
}
