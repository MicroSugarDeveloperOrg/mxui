using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Shaders;
using static MicroSugar.Mxui.Rendering.Direct3D11.D3D11Native;

namespace MicroSugar.Mxui.Rendering.ThreeD.Direct3D11;

public sealed unsafe partial class Direct3D11Cube
{
    /// <summary>Square size of the directional shadow depth map (matches the OpenGL, Metal, Vulkan and WebGL2 backends).</summary>
    internal const int SceneShadowMapSize = 1024;

    [StructLayout(LayoutKind.Sequential)]
    internal struct SceneFrameConstants
    {
        public Matrix4x4 ViewProjection;
        public Matrix4x4 ShadowViewProjection;
        public Vector4 CameraPos;
        public Vector4 AmbientSky;
        public Vector4 AmbientGround;
        public Vector4 Counts;
        public Vector4 ShadowParams;
        public Vector4 Clip0, Clip1, Clip2, Clip3, Clip4, Clip5;
        public GpuLightParameters Light0, Light1, Light2, Light3;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SceneDrawConstants
    {
        public Matrix4x4 World;
        public Matrix4x4 NormalTransform;
        public Vector4 Tint;
        public Vector4 PbrParams;
        public Vector4 EmissiveBlend;
        public Vector4 NormalParams;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SceneInstanceData
    {
        public Matrix4x4 World;
        public Vector4 Color;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D3D11Box
    {
        public uint Left, Top, Front, Right, Bottom, Back;
    }

    // D3D11_DEPTH_STENCIL_VIEW_DESC / D3D11_SHADER_RESOURCE_VIEW_DESC for a single-mip TEXTURE2D (24 bytes each incl. union).
    [StructLayout(LayoutKind.Sequential)]
    private struct DepthViewDesc
    {
        public uint Format, Dimension, Flags, MipSlice, Unused0, Unused1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ShaderViewDesc
    {
        public uint Format, Dimension, MostDetailedMip, MipLevels, Unused0, Unused1;
    }

    private nint _sceneMeshVs, _sceneInstancedVs, _sceneMeshPs, _sceneShadowPs, _sceneLineVs, _sceneLinePs;
    private nint _sceneMeshLayout, _sceneInstancedLayout, _sceneLineLayout;
    private nint _sceneFrameConstants, _sceneDrawConstants;
    private nint _sceneReversedDepth, _sceneReversedBlendDepth;
    private nint _sceneShadowRaster, _scenePointSampler;
    private nint _sceneShadowTexture, _sceneShadowDepthView, _sceneShadowView;
    private bool _sceneShadowFailed;
    private nint _sceneInstanceBuffer;
    private int _sceneInstanceCapacity;

    /// <summary>Number of frames whose directional shadow caster pass actually ran (diagnostics for tests and hosts).</summary>
    internal long SceneShadowPasses { get; private set; }

    private void EnsureScene3D()
    {
        EnsureMesh();
        if (_sceneMeshVs != 0)
            return;
        try
        {
            if (sizeof(SceneFrameConstants) != Scene3DShaders.Direct3DPhase7FrameConstantBytes ||
                sizeof(SceneDrawConstants) != Scene3DShaders.Direct3DPhase7DrawConstantBytes ||
                sizeof(SceneInstanceData) != Scene3DShaders.InstanceStride)
                throw new InvalidOperationException("Scene3D Direct3D 11 constant/instance ABI mismatch.");

            var meshVs = Scene3DShaders.Direct3DPhase7MeshVertex;
            var instVs = Scene3DShaders.Direct3DPhase7MeshInstancedVertex;
            var meshPs = Scene3DShaders.Direct3DPhase7MeshFragment;
            var shadowPs = Scene3DShaders.Direct3DPhase7ShadowFragment;
            var lineVs = Scene3DShaders.Direct3DPhase7LinePointVertex;
            var linePs = Scene3DShaders.Direct3DPhase7LinePointFragment;

            fixed (byte* mv = meshVs, iv = instVs, mp = meshPs, sp = shadowPs, lv = lineVs, lp = linePs)
            {
                _sceneMeshVs = VertexShader(mv, meshVs.Length);
                _sceneInstancedVs = VertexShader(iv, instVs.Length);
                _sceneMeshPs = PixelShader(mp, meshPs.Length);
                _sceneShadowPs = PixelShader(sp, shadowPs.Length);
                _sceneLineVs = VertexShader(lv, lineVs.Length);
                _sceneLinePs = PixelShader(lp, linePs.Length);

                fixed (byte* position = "POSITION\0"u8, normal = "NORMAL\0"u8, color = "COLOR\0"u8, uv = "TEXCOORD\0"u8)
                {
                    InputElement* meshElems = stackalloc InputElement[4];
                    meshElems[0] = new() { Name = position, Format = 6, Offset = 0 };
                    meshElems[1] = new() { Name = normal, Format = 6, Offset = 12 };
                    meshElems[2] = new() { Name = color, Format = 2, Offset = 24 };
                    meshElems[3] = new() { Name = uv, Format = 16, Offset = 40 };
                    nint layout = 0;
                    HR(((delegate* unmanaged[Stdcall]<nint, InputElement*, uint, void*, nuint, nint*, int>)Table(_device)[11])(_device, meshElems, 4, mv, (nuint)meshVs.Length, &layout));
                    _sceneMeshLayout = layout;

                    InputElement* instElems = stackalloc InputElement[9];
                    instElems[0] = meshElems[0];
                    instElems[1] = meshElems[1];
                    instElems[2] = meshElems[2];
                    instElems[3] = meshElems[3];
                    instElems[4] = new() { Name = uv, SemanticIndex = 1, Format = 2, Slot = 1, Offset = 0, Classification = 1, StepRate = 1 };
                    instElems[5] = new() { Name = uv, SemanticIndex = 2, Format = 2, Slot = 1, Offset = 16, Classification = 1, StepRate = 1 };
                    instElems[6] = new() { Name = uv, SemanticIndex = 3, Format = 2, Slot = 1, Offset = 32, Classification = 1, StepRate = 1 };
                    instElems[7] = new() { Name = uv, SemanticIndex = 4, Format = 2, Slot = 1, Offset = 48, Classification = 1, StepRate = 1 };
                    instElems[8] = new() { Name = uv, SemanticIndex = 5, Format = 2, Slot = 1, Offset = 64, Classification = 1, StepRate = 1 };
                    layout = 0;
                    HR(((delegate* unmanaged[Stdcall]<nint, InputElement*, uint, void*, nuint, nint*, int>)Table(_device)[11])(_device, instElems, 9, iv, (nuint)instVs.Length, &layout));
                    _sceneInstancedLayout = layout;

                    InputElement* lineElems = stackalloc InputElement[2];
                    lineElems[0] = new() { Name = position, Format = 6, Offset = 0 };
                    lineElems[1] = new() { Name = color, Format = 2, Offset = 12 };
                    layout = 0;
                    HR(((delegate* unmanaged[Stdcall]<nint, InputElement*, uint, void*, nuint, nint*, int>)Table(_device)[11])(_device, lineElems, 2, lv, (nuint)lineVs.Length, &layout));
                    _sceneLineLayout = layout;
                }
            }

            _sceneFrameConstants = Buffer((uint)sizeof(SceneFrameConstants), 4, null);
            _sceneDrawConstants = Buffer((uint)sizeof(SceneDrawConstants), 4, null);

            var revOpaque = new MeshDepthDesc
            {
                Enabled = 1, WriteMask = 1, Function = 5, ReadMask = 255, WriteStencilMask = 255,
                Front = new() { Fail = 1, DepthFail = 1, Pass = 1, Function = 8 },
                Back = new() { Fail = 1, DepthFail = 1, Pass = 1, Function = 8 }
            };
            nint result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, MeshDepthDesc*, nint*, int>)Table(_device)[21])(_device, &revOpaque, &result));
            _sceneReversedDepth = result;

            var revBlend = revOpaque;
            revBlend.WriteMask = 0;
            result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, MeshDepthDesc*, nint*, int>)Table(_device)[21])(_device, &revBlend, &result));
            _sceneReversedBlendDepth = result;

            // Shadow caster rasterizer: no culling (thin CAD shells must still occlude) plus a constant + slope
            // depth bias equivalent to the reference OpenGL backend's glPolygonOffset(2, 4).
            var shadowRaster = new RasterDesc { FillMode = 3, CullMode = 1, FrontCounterClockwise = 1, DepthBias = 4, SlopeScaledDepthBias = 2f, DepthClipEnable = 1 };
            result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, RasterDesc*, nint*, int>)Table(_device)[22])(_device, &shadowRaster, &result));
            _sceneShadowRaster = result;

            // s1: point/clamp sampler for the manual 3x3 PCF over the shadow depth map.
            var pointSampler = new MeshSamplerDesc { Filter = 0, AddressU = 3, AddressV = 3, AddressW = 3, Comparison = 8, MaxLod = float.MaxValue };
            result = 0;
            HR(((delegate* unmanaged[Stdcall]<nint, MeshSamplerDesc*, nint*, int>)Table(_device)[23])(_device, &pointSampler, &result));
            _scenePointSampler = result;
        }
        catch
        {
            ReleaseScene3D();
            throw;
        }
    }

    private nint VertexShader(byte* code, int length)
    {
        nint shader = 0;
        HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Table(_device)[12])(_device, code, (nuint)length, 0, &shader));
        return shader;
    }

    private nint PixelShader(byte* code, int length)
    {
        nint shader = 0;
        HR(((delegate* unmanaged[Stdcall]<nint, void*, nuint, nint, nint*, int>)Table(_device)[15])(_device, code, (nuint)length, 0, &shader));
        return shader;
    }

    /// <summary>Creates the R32 typeless depth map viewed as D32_FLOAT for the caster pass and R32_FLOAT for sampling.
    /// A device that refuses it leaves shadows disabled instead of failing the frame, like the OpenGL backend.</summary>
    private bool EnsureSceneShadowTarget()
    {
        if (_sceneShadowView != 0)
            return true;
        if (_sceneShadowFailed)
            return false;
        nint texture = 0, depthView = 0, view = 0;
        try
        {
            var desc = new TextureDesc
            {
                Width = SceneShadowMapSize, Height = SceneShadowMapSize, MipLevels = 1, ArraySize = 1,
                Format = 39, SampleCount = 1, BindFlags = 64 | 8 // R32_TYPELESS, DEPTH_STENCIL | SHADER_RESOURCE
            };
            HR(((delegate* unmanaged[Stdcall]<nint, TextureDesc*, void*, nint*, int>)Table(_device)[5])(_device, &desc, null, &texture));
            var dsvDesc = new DepthViewDesc { Format = 40, Dimension = 3 }; // D32_FLOAT, TEXTURE2D
            HR(((delegate* unmanaged[Stdcall]<nint, nint, DepthViewDesc*, nint*, int>)Table(_device)[10])(_device, texture, &dsvDesc, &depthView));
            var srvDesc = new ShaderViewDesc { Format = 41, Dimension = 4, MipLevels = 1 }; // R32_FLOAT, TEXTURE2D
            HR(((delegate* unmanaged[Stdcall]<nint, nint, ShaderViewDesc*, nint*, int>)Table(_device)[7])(_device, texture, &srvDesc, &view));
            _sceneShadowTexture = texture;
            _sceneShadowDepthView = depthView;
            _sceneShadowView = view;
            texture = depthView = view = 0;
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A lost device must still surface; any other refusal only turns shadows off.
            _owner.CheckDeviceStatus();
            _sceneShadowFailed = true;
            return false;
        }
        finally
        {
            Release(ref view);
            Release(ref depthView);
            Release(ref texture);
        }
    }

    private void ReleaseScene3D()
    {
        Release(ref _sceneInstanceBuffer);
        _sceneInstanceCapacity = 0;
        Release(ref _sceneShadowView);
        Release(ref _sceneShadowDepthView);
        Release(ref _sceneShadowTexture);
        _sceneShadowFailed = false;
        Release(ref _scenePointSampler);
        Release(ref _sceneShadowRaster);
        Release(ref _sceneReversedBlendDepth);
        Release(ref _sceneReversedDepth);
        Release(ref _sceneDrawConstants);
        Release(ref _sceneFrameConstants);
        Release(ref _sceneLineLayout);
        Release(ref _sceneInstancedLayout);
        Release(ref _sceneMeshLayout);
        Release(ref _sceneLinePs);
        Release(ref _sceneLineVs);
        Release(ref _sceneShadowPs);
        Release(ref _sceneMeshPs);
        Release(ref _sceneInstancedVs);
        Release(ref _sceneMeshVs);
    }

    /// <summary>Full industrial Direct3D 11 multi-primitive submission powered by offline fxc SM 5.0 bytecode:
    /// Cook-Torrance PBR / Lambert / Unlit, up to 6 hardware clip planes, 4 lights, hardware per-instance draws,
    /// solid/wireframe/cull states, hardware-clipped LineList / LineStrip / PointList primitives, a 1024² directional
    /// shadow map with 3×3 PCF (instanced casters included) and screen-space derivative normal mapping.</summary>
    public void DrawScene(Target target, int width, int height, bool transparent, GpuScene3DSubmission submission)
    {
        _owner.Check();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(submission);
        submission.Validate();
        if (target.Owner != this || target.Color == 0 || target.Width != width || target.Height != height || target.Descriptor is { } d && !_owner.CanImport(d))
            throw new NotSupportedException("Use a current same-device target.");

        EnsureScene3D();
        _meshGeometry ??= new(GpuMeshResourceKind.Geometry, MeshDiagnostics);
        _meshImages ??= new(GpuMeshResourceKind.Texture, MeshDiagnostics);
        _primitiveGeometry ??= new(GpuMeshResourceKind.Geometry, MeshDiagnostics);
        MeshDiagnostics.BeginFrame();
        nint previous = 0;
        bool swapped = false;
        try
        {
            if (!_owner.IsDeferred)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)Table(_context)[131])(_context, _state, &previous);
                swapped = true;
            }

            nint* cbs = stackalloc nint[2];
            cbs[0] = _sceneFrameConstants;
            cbs[1] = _sceneDrawConstants;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[7])(_context, 0, 2, cbs);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[16])(_context, 0, 2, cbs);
            nint* samplers = stackalloc nint[2];
            samplers[0] = _meshSampler;
            samplers[1] = _scenePointSampler;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[10])(_context, 0, 2, samplers);
            // The shadow map must not be bound for sampling while it is the depth target of the caster pass.
            BindScenePixelResource(1, 0);
            BindScenePixelResource(2, 0);

            // 0. Optional directional shadow caster pass (MeshVS / MeshInstancedVS + depth-only ShadowPS).
            var useShadows = submission.HasShadows && EnsureSceneShadowTarget();
            if (useShadows)
            {
                DrawSceneShadowCasters(submission);
                SceneShadowPasses++;
            }

            var rtv = target.Color;
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Table(_context)[33])(_context, 1, &rtv, target.DepthView);
            float* clear = stackalloc float[] { 0, 0, 0, transparent ? 0 : 1 };
            ((delegate* unmanaged[Stdcall]<nint, nint, float*, void>)Table(_context)[50])(_context, rtv, clear);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, float, byte, void>)Table(_context)[53])(_context, target.DepthView, 3, submission.ReversedZ ? 0f : 1f, 0);
            var viewport = new Viewport { Width = width, Height = height, MaxDepth = 1 };
            ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Table(_context)[44])(_context, 1, &viewport);

            var frameU = BuildSceneFrameConstants(submission, pointSize: 3f, shadowsActive: useShadows);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneFrameConstants, 0, null, &frameU, 0, 0);
            if (useShadows)
                BindScenePixelResource(1, _sceneShadowView);

            // 1. Standard & Overlay Meshes (MeshVS + MeshPS)
            if (submission.Meshes.Count > 0)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _sceneMeshLayout);
                ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, 4); // TRIANGLELIST
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _sceneMeshVs, null, 0);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[9])(_context, _sceneMeshPs, null, 0);

                for (var i = 0; i < submission.Meshes.Count; i++)
                {
                    var draw = submission.Meshes[i];
                    var b = draw.Batch;
                    var mat = draw.Material;
                    var blend = b.AlphaMode == GpuMeshAlphaMode.Blend;
                    ApplyMaterialStates(mat, blend, submission.ReversedZ);

                    var normalView = SceneNormalView(mat, out var normalScale);
                    var drawU = new SceneDrawConstants
                    {
                        World = b.World,
                        NormalTransform = b.NormalTransform,
                        Tint = b.Tint,
                        PbrParams = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, b.AlphaCutoff),
                        EmissiveBlend = Vector4Factory.Create(mat.Emissive, blend ? 1f : 0f),
                        NormalParams = new Vector4(normalScale, 0f, 0f, 0f)
                    };
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);

                    var geometry = SceneGeometry(b);
                    var image = _meshImages.GetOrCreate(b.Texture?.ResourceId ?? 0,
                        b.Texture?.Pixels.Length ?? 4, () => CreateMeshImage(b.Texture));
                    var vb = geometry.Vertices;
                    uint stride = BasicMeshShaders.VertexStride, offset = 0;
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vb, &stride, &offset);
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, void>)Table(_context)[19])(_context, geometry.Indices, 42, 0);
                    BindScenePixelResource(0, image.View);
                    BindScenePixelResource(2, normalView);
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, int, void>)Table(_context)[12])(_context, (uint)b.Indices.Length, 0, 0);
                }
            }

            // 2. Hardware-Instanced Meshes (MeshInstancedVS + MeshPS + DrawIndexedInstanced)
            if (submission.InstancedMeshes.Count > 0)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _sceneInstancedLayout);
                ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, 4); // TRIANGLELIST
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _sceneInstancedVs, null, 0);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[9])(_context, _sceneMeshPs, null, 0);

                for (var i = 0; i < submission.InstancedMeshes.Count; i++)
                {
                    var inst = submission.InstancedMeshes[i];
                    if (inst.InstanceCount <= 0) continue;

                    var proto = inst.Prototype;
                    var mat = inst.Material;
                    var blend = proto.AlphaMode == GpuMeshAlphaMode.Blend;
                    ApplyMaterialStates(mat, blend, submission.ReversedZ);

                    var normalView = SceneNormalView(mat, out var normalScale);
                    var drawU = new SceneDrawConstants
                    {
                        World = Matrix4x4.Identity,
                        NormalTransform = Matrix4x4.Identity,
                        Tint = proto.Tint,
                        PbrParams = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, proto.AlphaCutoff),
                        EmissiveBlend = Vector4Factory.Create(mat.Emissive, blend ? 1f : 0f),
                        NormalParams = new Vector4(normalScale, 0f, 0f, 0f)
                    };
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);

                    var image = _meshImages.GetOrCreate(proto.Texture?.ResourceId ?? 0,
                        proto.Texture?.Pixels.Length ?? 4, () => CreateMeshImage(proto.Texture));
                    BindSceneInstances(inst);
                    BindScenePixelResource(0, image.View);
                    BindScenePixelResource(2, normalView);
                    // ID3D11DeviceContext::DrawIndexedInstanced (vtable slot 20)
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, int, uint, void>)Table(_context)[20])(_context, (uint)proto.Indices.Length, (uint)inst.InstanceCount, 0, 0, 0);
                }
            }

            // 3. Hardware-Clipped LineList, LineStrip, and PointList (LinePointVS + LinePointPS)
            if (submission.Lines.Count > 0 || submission.Points.Count > 0)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[43])(_context, _raster);
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _sceneLineLayout);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _sceneLineVs, null, 0);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[9])(_context, _sceneLinePs, null, 0);
                ((delegate* unmanaged[Stdcall]<nint, nint, float*, uint, void>)Table(_context)[35])(_context, _meshBlend, null, uint.MaxValue);
                uint stride = VertexColorShaders.VertexStride, offset = 0;

                for (var i = 0; i < submission.Lines.Count; i++)
                {
                    var line = submission.Lines[i];
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(_context)[36])(_context, ResolveSceneDepthState(line.DepthTest, depthWrite: true, submission.ReversedZ), 0);
                    ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, line.Topology == GpuPrimitiveTopology.LineStrip ? 3u : 2u);
                    var drawU = new SceneDrawConstants { World = line.World };
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);
                    var geom = _primitiveGeometry.GetOrCreate(line.ResourceId, (long)line.Vertices.Length * 4, () => CreatePrimitiveGeometry(line.Vertices.Span));
                    var vb = geom.Vertices;
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vb, &stride, &offset);
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Table(_context)[13])(_context, (uint)line.VertexCount, 0);
                }

                for (var i = 0; i < submission.Points.Count; i++)
                {
                    var pt = submission.Points[i];
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(_context)[36])(_context, ResolveSceneDepthState(pt.DepthTest, depthWrite: true, submission.ReversedZ), 0);
                    ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, 1u); // POINTLIST
                    var drawU = new SceneDrawConstants { World = pt.World };
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);
                    var geom = _primitiveGeometry.GetOrCreate(pt.ResourceId, (long)pt.Vertices.Length * 4, () => CreatePrimitiveGeometry(pt.Vertices.Span));
                    var vb = geom.Vertices;
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vb, &stride, &offset);
                    ((delegate* unmanaged[Stdcall]<nint, uint, uint, void>)Table(_context)[13])(_context, (uint)pt.PointCount, 0);
                }
            }

            // Leave no shadow/normal view bound so the next caster pass (or a deferred context) never sees a read/write hazard.
            BindScenePixelResource(1, 0);
            BindScenePixelResource(2, 0);
            _owner.CheckDeviceStatus();
        }
        finally
        {
            if (swapped)
            {
                nint ignored = 0;
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)Table(_context)[131])(_context, previous, &ignored);
                Release(ref ignored);
            }
            Release(ref previous);
            MeshDiagnostics.EndFrame();
        }
    }

    /// <summary>Renders opaque, non-overlay meshes and instanced prototypes into the light-space depth map
    /// (the same caster set as the OpenGL backend: blended and overlay geometry casts no shadow).</summary>
    private void DrawSceneShadowCasters(GpuScene3DSubmission submission)
    {
        var dsv = _sceneShadowDepthView;
        ((delegate* unmanaged[Stdcall]<nint, uint, nint*, nint, void>)Table(_context)[33])(_context, 0, null, dsv);
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, float, byte, void>)Table(_context)[53])(_context, dsv, 1, 1f, 0); // CLEAR_DEPTH
        var viewport = new Viewport { Width = SceneShadowMapSize, Height = SceneShadowMapSize, MaxDepth = 1 };
        ((delegate* unmanaged[Stdcall]<nint, uint, Viewport*, void>)Table(_context)[44])(_context, 1, &viewport);
        ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[43])(_context, _sceneShadowRaster);
        ((delegate* unmanaged[Stdcall]<nint, nint, float*, uint, void>)Table(_context)[35])(_context, 0, null, uint.MaxValue);
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(_context)[36])(_context, 0, 0); // default LESS + write
        ((delegate* unmanaged[Stdcall]<nint, uint, void>)Table(_context)[24])(_context, 4); // TRIANGLELIST
        ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[9])(_context, _sceneShadowPs, null, 0);

        var frameU = BuildSceneShadowPassConstants(submission);
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneFrameConstants, 0, null, &frameU, 0, 0);

        var meshesBound = false;
        for (var i = 0; i < submission.Meshes.Count; i++)
        {
            var draw = submission.Meshes[i];
            var b = draw.Batch;
            if (draw.IsOverlay || b.AlphaMode == GpuMeshAlphaMode.Blend) continue;
            if (!meshesBound)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _sceneMeshLayout);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _sceneMeshVs, null, 0);
                meshesBound = true;
            }
            var drawU = new SceneDrawConstants { World = b.World, NormalTransform = b.NormalTransform, Tint = Vector4.One };
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);
            var geometry = SceneGeometry(b);
            var vb = geometry.Vertices;
            uint stride = BasicMeshShaders.VertexStride, offset = 0;
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 1, &vb, &stride, &offset);
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, void>)Table(_context)[19])(_context, geometry.Indices, 42, 0);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, int, void>)Table(_context)[12])(_context, (uint)b.Indices.Length, 0, 0);
        }

        var instancesBound = false;
        for (var i = 0; i < submission.InstancedMeshes.Count; i++)
        {
            var inst = submission.InstancedMeshes[i];
            if (inst.InstanceCount <= 0 || inst.Prototype.AlphaMode == GpuMeshAlphaMode.Blend) continue;
            if (!instancesBound)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[17])(_context, _sceneInstancedLayout);
                ((delegate* unmanaged[Stdcall]<nint, nint, nint*, uint, void>)Table(_context)[11])(_context, _sceneInstancedVs, null, 0);
                instancesBound = true;
            }
            var drawU = new SceneDrawConstants { World = Matrix4x4.Identity, NormalTransform = Matrix4x4.Identity, Tint = Vector4.One };
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneDrawConstants, 0, null, &drawU, 0, 0);
            BindSceneInstances(inst);
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, int, uint, void>)Table(_context)[20])(_context, (uint)inst.Prototype.Indices.Length, (uint)inst.InstanceCount, 0, 0, 0);
        }
    }

    private MeshGeometry SceneGeometry(GpuTriangleBatch batch) =>
        _meshGeometry!.GetOrCreate(batch.GeometryId, ((long)batch.Vertices.Length + batch.Indices.Length) * 4, () => CreateMeshGeometry(batch));

    /// <summary>Uploads per-instance world/colour rows and binds prototype geometry plus the instance stream.</summary>
    private void BindSceneInstances(GpuInstancedMeshDraw inst)
    {
        var count = inst.InstanceCount;
        var instData = new SceneInstanceData[count];
        var worlds = inst.InstanceWorlds.Span;
        var colors = inst.InstanceColors.Span;
        for (var k = 0; k < count; k++)
            instData[k] = new SceneInstanceData { World = worlds[k], Color = colors[k] };
        UploadInstanceData(instData);

        var geometry = SceneGeometry(inst.Prototype);
        nint* vbs = stackalloc nint[2] { geometry.Vertices, _sceneInstanceBuffer };
        uint* strides = stackalloc uint[2] { BasicMeshShaders.VertexStride, (uint)sizeof(SceneInstanceData) };
        uint* offsets = stackalloc uint[2] { 0u, 0u };
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, uint*, uint*, void>)Table(_context)[18])(_context, 0, 2, vbs, strides, offsets);
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, void>)Table(_context)[19])(_context, geometry.Indices, 42, 0);
    }

    /// <summary>Returns the normal-map view for a material (cached with the base-colour images, uploaded as linear
    /// R8G8B8A8_UNORM) and its strength, or no view with strength 0 so the shader keeps the geometric normal.</summary>
    private nint SceneNormalView(GpuEngineeringMaterial mat, out float scale)
    {
        if (mat.NormalTexture is { } normal && mat.NormalScale > 0.001f)
        {
            scale = mat.NormalScale;
            return _meshImages!.GetOrCreate(normal.ResourceId, normal.Pixels.Length, () => CreateMeshImage(normal)).View;
        }
        scale = 0f;
        return 0;
    }

    private void BindScenePixelResource(uint slot, nint view) =>
        ((delegate* unmanaged[Stdcall]<nint, uint, uint, nint*, void>)Table(_context)[8])(_context, slot, 1, &view);

    private void UploadInstanceData(SceneInstanceData[] data)
    {
        var count = data.Length;
        var bytes = checked((uint)(count * sizeof(SceneInstanceData)));
        if (count > _sceneInstanceCapacity || _sceneInstanceBuffer == 0)
        {
            Release(ref _sceneInstanceBuffer);
            var capacity = Math.Max(count, Math.Max(16, _sceneInstanceCapacity * 2));
            _sceneInstanceBuffer = Buffer(checked((uint)(capacity * sizeof(SceneInstanceData))), 1, null);
            _sceneInstanceCapacity = capacity;
        }
        fixed (SceneInstanceData* ptr = data)
        {
            if (count == _sceneInstanceCapacity)
            {
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneInstanceBuffer, 0, null, ptr, 0, 0);
            }
            else
            {
                var box = new D3D11Box { Left = 0, Top = 0, Front = 0, Right = bytes, Bottom = 1, Back = 1 };
                ((delegate* unmanaged[Stdcall]<nint, nint, uint, void*, void*, uint, uint, void>)Table(_context)[48])(_context, _sceneInstanceBuffer, 0, &box, ptr, 0, 0);
            }
        }
    }

    private void ApplyMaterialStates(GpuEngineeringMaterial mat, bool blend, bool reversedZ)
    {
        var raster = mat.FillMode == GpuFillMode.Wireframe
            ? _rasterWireframe
            : mat.CullMode == GpuCullMode.Back ? _rasterCullBack
            : mat.CullMode == GpuCullMode.Front ? _rasterCullFront
            : _raster;
        ((delegate* unmanaged[Stdcall]<nint, nint, void>)Table(_context)[43])(_context, raster);
        ((delegate* unmanaged[Stdcall]<nint, nint, float*, uint, void>)Table(_context)[35])(_context, blend ? _meshBlend : 0, null, uint.MaxValue);
        ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Table(_context)[36])(_context, ResolveSceneDepthState(mat.DepthTest, mat.DepthWrite && !blend, reversedZ), 0);
    }

    private nint ResolveSceneDepthState(bool depthTest, bool depthWrite, bool reversedZ)
    {
        if (!depthTest) return _meshNoDepth;
        if (reversedZ) return depthWrite ? _sceneReversedDepth : _sceneReversedBlendDepth;
        return depthWrite ? 0 : _meshBlendDepth;
    }

    /// <summary>Main-pass frame constants. With <paramref name="shadowsActive"/> the light view-projection is passed
    /// unchanged: the HLSL maps light clip space to texture space with a top-left origin (v = 0.5 − y/2), which is
    /// exactly how Direct3D rasterized the caster pass, so no Y flip is needed (unlike Vulkan's sampling matrix).</summary>
    internal static SceneFrameConstants BuildSceneFrameConstants(GpuScene3DSubmission s, float pointSize, bool shadowsActive = false)
    {
        var shadows = shadowsActive && s.ShadowViewProjection.HasValue;
        var u = new SceneFrameConstants
        {
            ViewProjection = s.ViewProjection,
            ShadowViewProjection = shadows ? s.ShadowViewProjection!.Value : Matrix4x4.Identity,
            CameraPos = Vector4Factory.Create(s.CameraPosition, 0f),
            AmbientSky = Vector4Factory.Create(s.AmbientSkyColor, s.AmbientIntensity),
            AmbientGround = Vector4Factory.Create(s.AmbientGroundColor, 0f),
            Counts = new Vector4(Math.Min(6, s.ClipPlanes.Count), Math.Min(4, s.Lights.Count), pointSize, 0f),
            ShadowParams = shadows ? new Vector4(1f, s.ShadowBias, s.ShadowStrength, 1f / SceneShadowMapSize) : Vector4.Zero
        };
        if (s.ClipPlanes.Count > 0) u.Clip0 = s.ClipPlanes[0];
        if (s.ClipPlanes.Count > 1) u.Clip1 = s.ClipPlanes[1];
        if (s.ClipPlanes.Count > 2) u.Clip2 = s.ClipPlanes[2];
        if (s.ClipPlanes.Count > 3) u.Clip3 = s.ClipPlanes[3];
        if (s.ClipPlanes.Count > 4) u.Clip4 = s.ClipPlanes[4];
        if (s.ClipPlanes.Count > 5) u.Clip5 = s.ClipPlanes[5];
        if (s.Lights.Count > 0) u.Light0 = s.Lights[0];
        if (s.Lights.Count > 1) u.Light1 = s.Lights[1];
        if (s.Lights.Count > 2) u.Light2 = s.Lights[2];
        if (s.Lights.Count > 3) u.Light3 = s.Lights[3];
        return u;
    }

    /// <summary>Caster-pass frame constants: the light view-projection replaces the camera's, section planes still apply.</summary>
    internal static SceneFrameConstants BuildSceneShadowPassConstants(GpuScene3DSubmission s)
    {
        var u = BuildSceneFrameConstants(s, pointSize: 1f);
        u.ViewProjection = s.ShadowViewProjection ?? Matrix4x4.Identity;
        return u;
    }
}
