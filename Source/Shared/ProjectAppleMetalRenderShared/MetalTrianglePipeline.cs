using Metal;
using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.Shaders;

namespace MicroSugar.Mxui.Rendering.Metal;
internal sealed unsafe class MetalTrianglePipeline : IDisposable
{
    internal GpuMeshUploadDiagnostics Diagnostics { get; } = new();
    private readonly GpuMeshResourceCache<Geometry> _meshes;
    private readonly GpuMeshResourceCache<Image> _images;
    private readonly GpuMeshResourceCache<PrimitiveBuffer> _primitives;
    private sealed class Geometry(IMTLBuffer vertices, IMTLBuffer indices) : IDisposable
    {
        internal readonly IMTLBuffer Vertices = vertices, Indices = indices;
        public void Dispose() { Indices.Dispose(); Vertices.Dispose(); }
    }
    private sealed class PrimitiveBuffer(IMTLBuffer vertices) : IDisposable
    {
        internal readonly IMTLBuffer Vertices = vertices;
        public void Dispose() => Vertices.Dispose();
    }
    private sealed class Image(IMTLTexture texture) : IDisposable
    {
        internal readonly IMTLTexture Texture = texture;
        public void Dispose() => Texture.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SceneFrameUniforms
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
    private struct SceneDrawUniforms
    {
        public Matrix4x4 World;
        public Matrix4x4 NormalTransform;
        public Vector4 Tint;
        public Vector4 PbrParams;
        public Vector4 EmissiveBlend;
        public Vector4 NormalParams;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceData
    {
        public Matrix4x4 World;
        public Vector4 Color;
    }

    private const int ShadowMapSize = 1024;
    private readonly IMTLDevice _device;
    private readonly MTLPixelFormat _colorFormat;
    private readonly IMTLRenderPipelineState _pipeline;
    private readonly IMTLRenderPipelineState _blendPipeline;
    private readonly IMTLDepthStencilState _blendDepth;
    private readonly IMTLDepthStencilState _depth;
    private readonly IMTLSamplerState _sampler;

    // Lazy Scene3D pipelines & shadow/normal resources
    private IMTLRenderPipelineState? _sceneMeshPipeline;
    private IMTLRenderPipelineState? _sceneMeshBlendPipeline;
    private IMTLRenderPipelineState? _sceneInstancedPipeline;
    private IMTLRenderPipelineState? _sceneInstancedBlendPipeline;
    private IMTLRenderPipelineState? _linePointPipeline;
    private IMTLRenderPipelineState? _shadowPipeline;
    private IMTLRenderPipelineState? _shadowInstancedPipeline;
    private IMTLDepthStencilState? _noDepth;
    private IMTLDepthStencilState? _reversedDepth;
    private IMTLDepthStencilState? _reversedBlendDepth;
    private IMTLSamplerState? _shadowSampler;
    private IMTLTexture? _shadowTexture;
    private IMTLTexture? _dummyShadowTexture;
    private IMTLTexture? _flatNormalTexture;

    internal MetalTrianglePipeline(IMTLDevice device, MTLPixelFormat color = MTLPixelFormat.BGRA8Unorm)
    {
        _device = device;
        _colorFormat = color;
        _meshes = new(GpuMeshResourceKind.Geometry, Diagnostics);
        _images = new(GpuMeshResourceKind.Texture, Diagnostics);
        _primitives = new(GpuMeshResourceKind.Geometry, Diagnostics);
        try
        {
            using var options = new MTLCompileOptions();
            using var library = device.CreateLibrary(BasicMeshShaders.Metal, options, out var error);
            using (error)
                if (library is null)
                    throw new InvalidOperationException("BasicMesh Metal shader: " + error?.LocalizedDescription);
            using var vs = library!.CreateFunction("meshVertex");
            using var fs = library.CreateFunction("meshFragment");
            using var description = new MTLRenderPipelineDescriptor
            {
                VertexFunction = vs,
                FragmentFunction = fs,
                DepthAttachmentPixelFormat = MTLPixelFormat.Depth32Float
            };
            using var colorAttachment = description.ColorAttachments[0];
            colorAttachment.PixelFormat = color;
            _pipeline = device.CreateRenderPipelineState(description, out var pipelineError)!;
            using (pipelineError)
                if (_pipeline is null)
                    throw new InvalidOperationException("BasicMesh Metal pipeline: " + pipelineError?.LocalizedDescription);
            colorAttachment.BlendingEnabled = true;
            colorAttachment.SourceRgbBlendFactor = MTLBlendFactor.One; colorAttachment.DestinationRgbBlendFactor = MTLBlendFactor.OneMinusSourceAlpha;
            colorAttachment.SourceAlphaBlendFactor = MTLBlendFactor.One; colorAttachment.DestinationAlphaBlendFactor = MTLBlendFactor.OneMinusSourceAlpha;
            _blendPipeline = device.CreateRenderPipelineState(description, out var blendError)!;
            using (blendError) if (_blendPipeline is null) throw new InvalidOperationException("Metal blend pipeline: " + blendError?.LocalizedDescription);
            using var depth = new MTLDepthStencilDescriptor
            {
                DepthCompareFunction = MTLCompareFunction.Less,
                DepthWriteEnabled = true
            };
            _depth = device.CreateDepthStencilState(depth) ?? throw new InvalidOperationException("Metal mesh depth state unavailable.");
            depth.DepthWriteEnabled = false;
            _blendDepth = device.CreateDepthStencilState(depth) ?? throw new InvalidOperationException("Metal blend depth state unavailable.");
            using var sampler = new MTLSamplerDescriptor
            {
                MinFilter = MTLSamplerMinMagFilter.Linear,
                MagFilter = MTLSamplerMinMagFilter.Linear,
                SAddressMode = MTLSamplerAddressMode.ClampToEdge,
                TAddressMode = MTLSamplerAddressMode.ClampToEdge
            };
            _sampler = device.CreateSamplerState(sampler) ?? throw new InvalidOperationException("Metal mesh sampler unavailable.");
        }
        catch { Dispose(); throw; }
    }

    private void EnsureScenePipelines()
    {
        if (_sceneMeshPipeline is not null) return;
        using var options = new MTLCompileOptions();
        using var library = _device.CreateLibrary(MetalScene3DShaders.Source, options, out var error);
        using (error)
            if (library is null)
                throw new InvalidOperationException("Scene3D Metal shader: " + error?.LocalizedDescription);

        IMTLRenderPipelineState CreateState(string vsName, string fsName, bool blend)
        {
            using var vs = library!.CreateFunction(vsName) ?? throw new InvalidOperationException("Missing Metal function: " + vsName);
            using var fs = library.CreateFunction(fsName) ?? throw new InvalidOperationException("Missing Metal function: " + fsName);
            using var desc = new MTLRenderPipelineDescriptor
            {
                VertexFunction = vs,
                FragmentFunction = fs,
                DepthAttachmentPixelFormat = MTLPixelFormat.Depth32Float
            };
            using var att = desc.ColorAttachments[0];
            att.PixelFormat = _colorFormat;
            if (blend)
            {
                att.BlendingEnabled = true;
                att.SourceRgbBlendFactor = MTLBlendFactor.One;
                att.DestinationRgbBlendFactor = MTLBlendFactor.OneMinusSourceAlpha;
                att.SourceAlphaBlendFactor = MTLBlendFactor.One;
                att.DestinationAlphaBlendFactor = MTLBlendFactor.OneMinusSourceAlpha;
            }
            var state = _device.CreateRenderPipelineState(desc, out var pErr);
            using (pErr)
                if (state is null) throw new InvalidOperationException("Scene3D Metal pipeline: " + pErr?.LocalizedDescription);
            return state;
        }

        _sceneMeshPipeline = CreateState("sceneMeshVertex", "sceneMeshFragment", blend: false);
        _sceneMeshBlendPipeline = CreateState("sceneMeshVertex", "sceneMeshFragment", blend: true);
        _sceneInstancedPipeline = CreateState("sceneMeshInstancedVertex", "sceneMeshFragment", blend: false);
        _sceneInstancedBlendPipeline = CreateState("sceneMeshInstancedVertex", "sceneMeshFragment", blend: true);
        _linePointPipeline = CreateState("linePointVertex", "linePointFragment", blend: true);

        IMTLRenderPipelineState CreateShadowState(string vsName)
        {
            using var vs = library!.CreateFunction(vsName) ?? throw new InvalidOperationException("Missing Metal function: " + vsName);
            using var fs = library.CreateFunction("sceneShadowFragment") ?? throw new InvalidOperationException("Missing Metal function: sceneShadowFragment");
            using var desc = new MTLRenderPipelineDescriptor
            {
                VertexFunction = vs,
                FragmentFunction = fs,
                DepthAttachmentPixelFormat = MTLPixelFormat.Depth32Float
            };
            using var att = desc.ColorAttachments[0];
            att.PixelFormat = MTLPixelFormat.Invalid;
            var state = _device.CreateRenderPipelineState(desc, out var pErr);
            using (pErr)
                if (state is null) throw new InvalidOperationException("Scene3D Metal shadow pipeline: " + pErr?.LocalizedDescription);
            return state;
        }

        _shadowPipeline = CreateShadowState("sceneShadowVertex");
        _shadowInstancedPipeline = CreateShadowState("sceneShadowInstancedVertex");

        using var noD = new MTLDepthStencilDescriptor { DepthCompareFunction = MTLCompareFunction.Always, DepthWriteEnabled = false };
        _noDepth = _device.CreateDepthStencilState(noD) ?? throw new InvalidOperationException("Metal no-depth state unavailable.");
        using var revD = new MTLDepthStencilDescriptor { DepthCompareFunction = MTLCompareFunction.Greater, DepthWriteEnabled = true };
        _reversedDepth = _device.CreateDepthStencilState(revD) ?? throw new InvalidOperationException("Metal reversed-Z depth state unavailable.");
        revD.DepthWriteEnabled = false;
        _reversedBlendDepth = _device.CreateDepthStencilState(revD) ?? throw new InvalidOperationException("Metal reversed-Z blend depth state unavailable.");

        using var shSampDesc = new MTLSamplerDescriptor
        {
            MinFilter = MTLSamplerMinMagFilter.Nearest,
            MagFilter = MTLSamplerMinMagFilter.Nearest,
            SAddressMode = MTLSamplerAddressMode.ClampToEdge,
            TAddressMode = MTLSamplerAddressMode.ClampToEdge
        };
        _shadowSampler = _device.CreateSamplerState(shSampDesc) ?? throw new InvalidOperationException("Metal shadow sampler unavailable.");

        using var dummyDesc = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.Depth32Float, 1, 1, false);
        dummyDesc.StorageMode = MTLStorageMode.Private;
        dummyDesc.Usage = MTLTextureUsage.RenderTarget | MTLTextureUsage.ShaderRead;
        _dummyShadowTexture = _device.CreateTexture(dummyDesc) ?? throw new InvalidOperationException("Metal dummy shadow texture unavailable.");

        using var normDesc = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.RGBA8Unorm, 1, 1, false);
        normDesc.Usage = MTLTextureUsage.ShaderRead;
        normDesc.StorageMode = MTLStorageMode.Shared;
        _flatNormalTexture = _device.CreateTexture(normDesc) ?? throw new InvalidOperationException("Metal flat normal texture unavailable.");
        byte[] flatNorm = [128, 128, 255, 255];
        fixed (byte* p = flatNorm) _flatNormalTexture.ReplaceRegion(MTLRegion.Create2D(0, 0, 1, 1), 0, (nint)p, 4);
    }

    private IMTLTexture EnsureShadowTexture()
    {
        if (_shadowTexture is not null) return _shadowTexture;
        using var desc = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.Depth32Float, ShadowMapSize, ShadowMapSize, false);
        desc.StorageMode = MTLStorageMode.Private;
        desc.Usage = MTLTextureUsage.RenderTarget | MTLTextureUsage.ShaderRead;
        _shadowTexture = _device.CreateTexture(desc) ?? throw new InvalidOperationException("Metal shadow map texture unavailable.");
        return _shadowTexture;
    }

    internal void Encode(IMTLCommandBuffer command, MTLRenderPassDescriptor pass, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection)
    {
        batches = GpuTriangleBatch.OrderForRendering(batches, viewProjection);
        Diagnostics.BeginFrame();
        using var encoder = command.CreateRenderCommandEncoder(pass) ?? throw new InvalidOperationException("Metal mesh encoder unavailable.");
        try
        {
            encoder.SetRenderPipelineState(_pipeline);
            encoder.SetDepthStencilState(_depth);
            encoder.SetCullMode(MTLCullMode.None);
            encoder.SetFragmentSamplerState(_sampler, 0);
            foreach (var b in batches)
            {
                var blend = b.AlphaMode == GpuMeshAlphaMode.Blend;
                encoder.SetRenderPipelineState(blend ? _blendPipeline : _pipeline);
                encoder.SetDepthStencilState(blend ? _blendDepth : _depth);
                var geometry = _meshes.GetOrCreate(b.GeometryId,
                    ((long)b.Vertices.Length + b.Indices.Length) * 4, () => CreateGeometry(b));
                var image = _images.GetOrCreate(b.Texture?.ResourceId ?? 0,
                    b.Texture?.Pixels.Length ?? 4, () => CreateImage(b.Texture));
                var u = b.Uniforms(viewProjection);
                encoder.SetVertexBytes((nint)(&u), BasicMeshShaders.UniformBytes, 1);
                encoder.SetFragmentBytes((nint)(&u), BasicMeshShaders.UniformBytes, 1);
                encoder.SetVertexBuffer(geometry.Vertices, 0, 0);
                encoder.SetFragmentTexture(image.Texture, 0);
                encoder.DrawIndexedPrimitives(MTLPrimitiveType.Triangle, (nuint)b.Indices.Length, MTLIndexType.UInt32, geometry.Indices, 0);
            }
        }
        finally
        {
            try { encoder.EndEncoding(); } finally { Diagnostics.EndFrame(); }
        }
    }

    internal void EncodeScene(IMTLCommandBuffer command, MTLRenderPassDescriptor pass, GpuScene3DSubmission submission)
    {
        if (submission is null) throw new ArgumentNullException(nameof(submission));
        submission.Validate();
        EnsureScenePipelines();
        Diagnostics.BeginFrame();
        var frameU = BuildFrameUniforms(submission, pointSize: 3f, useShadows: submission.HasShadows);
        var frameSize = (nuint)sizeof(SceneFrameUniforms);
        var drawSize = (nuint)sizeof(SceneDrawUniforms);

        // Pass 0: Optional directional depth shadow map
        IMTLTexture boundShadowTex = _dummyShadowTexture!;
        if (submission.HasShadows)
        {
            boundShadowTex = EnsureShadowTexture();
            using var shadowPass = new MTLRenderPassDescriptor();
            using var depthAtt = shadowPass.DepthAttachment ?? throw new InvalidOperationException("Metal shadow depth attachment unavailable.");
            depthAtt.Texture = boundShadowTex;
            depthAtt.LoadAction = MTLLoadAction.Clear;
            depthAtt.StoreAction = MTLStoreAction.Store;
            depthAtt.ClearDepth = 1.0;

            using var shEnc = command.CreateRenderCommandEncoder(shadowPass) ?? throw new InvalidOperationException("Metal shadow encoder unavailable.");
            try
            {
                shEnc.SetDepthStencilState(_depth);
                shEnc.SetCullMode(MTLCullMode.None);
                shEnc.SetDepthBias(2.0f, 4.0f, 0f);
                shEnc.SetVertexBytes((nint)(&frameU), frameSize, 1);
                shEnc.SetFragmentBytes((nint)(&frameU), frameSize, 1);

                if (submission.Meshes.Count > 0)
                {
                    shEnc.SetRenderPipelineState(_shadowPipeline!);
                    for (var i = 0; i < submission.Meshes.Count; i++)
                    {
                        var draw = submission.Meshes[i];
                        if (draw.IsOverlay || draw.Batch.AlphaMode == GpuMeshAlphaMode.Blend) continue;
                        var b = draw.Batch;
                        var geometry = _meshes.GetOrCreate(b.GeometryId,
                            ((long)b.Vertices.Length + b.Indices.Length) * 4, () => CreateGeometry(b));
                        var drawU = new SceneDrawUniforms { World = b.World };
                        shEnc.SetVertexBytes((nint)(&drawU), drawSize, 2);
                        shEnc.SetVertexBuffer(geometry.Vertices, 0, 0);
                        shEnc.DrawIndexedPrimitives(MTLPrimitiveType.Triangle, (nuint)b.Indices.Length, MTLIndexType.UInt32, geometry.Indices, 0);
                    }
                }

                if (submission.InstancedMeshes.Count > 0)
                {
                    shEnc.SetRenderPipelineState(_shadowInstancedPipeline!);
                    for (var i = 0; i < submission.InstancedMeshes.Count; i++)
                    {
                        var inst = submission.InstancedMeshes[i];
                        if (inst.Prototype.AlphaMode == GpuMeshAlphaMode.Blend) continue;
                        var proto = inst.Prototype;
                        var geometry = _meshes.GetOrCreate(proto.GeometryId,
                            ((long)proto.Vertices.Length + proto.Indices.Length) * 4, () => CreateGeometry(proto));
                        var count = inst.InstanceCount;
                        var instArray = new InstanceData[count];
                        var worlds = inst.InstanceWorlds.Span;
                        var colors = inst.InstanceColors.Span;
                        for (var k = 0; k < count; k++)
                            instArray[k] = new InstanceData { World = worlds[k], Color = colors[k] };
                        using var instBuf = _device.CreateBuffer(instArray, MTLResourceOptions.StorageModeShared)
                            ?? throw new InvalidOperationException("Metal shadow instance buffer unavailable.");
                        var drawU = new SceneDrawUniforms { World = Matrix4x4.Identity };
                        shEnc.SetVertexBytes((nint)(&drawU), drawSize, 2);
                        shEnc.SetVertexBuffer(geometry.Vertices, 0, 0);
                        shEnc.SetVertexBuffer(instBuf, 0, 3);
                        shEnc.DrawIndexedPrimitives(MTLPrimitiveType.Triangle, (nuint)proto.Indices.Length, MTLIndexType.UInt32, geometry.Indices, 0, (nuint)count);
                    }
                }
            }
            finally { shEnc.EndEncoding(); }
        }

        // Pass 1: Main color + depth pass
        using var encoder = command.CreateRenderCommandEncoder(pass) ?? throw new InvalidOperationException("Metal scene encoder unavailable.");
        try
        {
            encoder.SetFrontFacingWinding(MTLWinding.CounterClockwise);
            encoder.SetFragmentSamplerState(_sampler, 0);
            encoder.SetFragmentSamplerState(_shadowSampler!, 1);
            encoder.SetFragmentTexture(boundShadowTex, 1);
            encoder.SetVertexBytes((nint)(&frameU), frameSize, 1);
            encoder.SetFragmentBytes((nint)(&frameU), frameSize, 1);

            // 1. Standard & Overlay Meshes
            for (var i = 0; i < submission.Meshes.Count; i++)
            {
                var draw = submission.Meshes[i];
                var b = draw.Batch;
                var mat = draw.Material;
                var blend = b.AlphaMode == GpuMeshAlphaMode.Blend;
                encoder.SetRenderPipelineState(blend ? _sceneMeshBlendPipeline! : _sceneMeshPipeline!);
                encoder.SetDepthStencilState(ResolveDepthState(mat.DepthTest, mat.DepthWrite && !blend, submission.ReversedZ));
                encoder.SetCullMode(ConvertCull(mat.CullMode));
                encoder.SetTriangleFillMode(mat.FillMode == GpuFillMode.Wireframe ? MTLTriangleFillMode.Lines : MTLTriangleFillMode.Fill);
                encoder.SetDepthBias(mat.DepthBias, mat.DepthBiasSlope, 0f);

                var geometry = _meshes.GetOrCreate(b.GeometryId,
                    ((long)b.Vertices.Length + b.Indices.Length) * 4, () => CreateGeometry(b));
                var image = _images.GetOrCreate(b.Texture?.ResourceId ?? 0,
                    b.Texture?.Pixels.Length ?? 4, () => CreateImage(b.Texture));
                var normalTex = mat.NormalTexture is { } nt && mat.NormalScale > 0.001f
                    ? _images.GetOrCreate(nt.ResourceId, nt.Pixels.Length, () => CreateImage(nt)).Texture
                    : _flatNormalTexture!;
                var drawU = new SceneDrawUniforms
                {
                    World = b.World,
                    NormalTransform = b.NormalTransform,
                    Tint = b.Tint,
                    PbrParams = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, b.AlphaCutoff),
                    EmissiveBlend = CreateVector4(mat.Emissive, blend ? 1f : 0f),
                    NormalParams = new Vector4(mat.NormalTexture is not null ? mat.NormalScale : 0f, 0f, 0f, 0f)
                };
                encoder.SetVertexBytes((nint)(&drawU), drawSize, 2);
                encoder.SetFragmentBytes((nint)(&drawU), drawSize, 2);
                encoder.SetVertexBuffer(geometry.Vertices, 0, 0);
                encoder.SetFragmentTexture(image.Texture, 0);
                encoder.SetFragmentTexture(normalTex, 2);
                encoder.DrawIndexedPrimitives(MTLPrimitiveType.Triangle, (nuint)b.Indices.Length, MTLIndexType.UInt32, geometry.Indices, 0);
            }

            // 2. Hardware-Instanced Meshes
            for (var i = 0; i < submission.InstancedMeshes.Count; i++)
            {
                var inst = submission.InstancedMeshes[i];
                var proto = inst.Prototype;
                var mat = inst.Material;
                var blend = proto.AlphaMode == GpuMeshAlphaMode.Blend;
                encoder.SetRenderPipelineState(blend ? _sceneInstancedBlendPipeline! : _sceneInstancedPipeline!);
                encoder.SetDepthStencilState(ResolveDepthState(mat.DepthTest, mat.DepthWrite && !blend, submission.ReversedZ));
                encoder.SetCullMode(ConvertCull(mat.CullMode));
                encoder.SetTriangleFillMode(mat.FillMode == GpuFillMode.Wireframe ? MTLTriangleFillMode.Lines : MTLTriangleFillMode.Fill);
                encoder.SetDepthBias(mat.DepthBias, mat.DepthBiasSlope, 0f);

                var geometry = _meshes.GetOrCreate(proto.GeometryId,
                    ((long)proto.Vertices.Length + proto.Indices.Length) * 4, () => CreateGeometry(proto));
                var image = _images.GetOrCreate(proto.Texture?.ResourceId ?? 0,
                    proto.Texture?.Pixels.Length ?? 4, () => CreateImage(proto.Texture));
                var normalTex = mat.NormalTexture is { } nt && mat.NormalScale > 0.001f
                    ? _images.GetOrCreate(nt.ResourceId, nt.Pixels.Length, () => CreateImage(nt)).Texture
                    : _flatNormalTexture!;

                var count = inst.InstanceCount;
                var instArray = new InstanceData[count];
                var worlds = inst.InstanceWorlds.Span;
                var colors = inst.InstanceColors.Span;
                for (var k = 0; k < count; k++)
                    instArray[k] = new InstanceData { World = worlds[k], Color = colors[k] };

                using var instBuf = _device.CreateBuffer(instArray, MTLResourceOptions.StorageModeShared)
                    ?? throw new InvalidOperationException("Metal instance buffer unavailable.");

                var drawU = new SceneDrawUniforms
                {
                    World = Matrix4x4.Identity,
                    NormalTransform = Matrix4x4.Identity,
                    Tint = proto.Tint,
                    PbrParams = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, proto.AlphaCutoff),
                    EmissiveBlend = CreateVector4(mat.Emissive, blend ? 1f : 0f),
                    NormalParams = new Vector4(mat.NormalTexture is not null ? mat.NormalScale : 0f, 0f, 0f, 0f)
                };
                encoder.SetVertexBytes((nint)(&drawU), drawSize, 2);
                encoder.SetFragmentBytes((nint)(&drawU), drawSize, 2);
                encoder.SetVertexBuffer(geometry.Vertices, 0, 0);
                encoder.SetVertexBuffer(instBuf, 0, 3);
                encoder.SetFragmentTexture(image.Texture, 0);
                encoder.SetFragmentTexture(normalTex, 2);
                encoder.DrawIndexedPrimitives(MTLPrimitiveType.Triangle, (nuint)proto.Indices.Length, MTLIndexType.UInt32, geometry.Indices, 0, (nuint)count);
            }

            // 3. Lines & Point Clouds
            if (submission.Lines.Count > 0 || submission.Points.Count > 0)
            {
                encoder.SetRenderPipelineState(_linePointPipeline!);
                encoder.SetCullMode(MTLCullMode.None);
                encoder.SetTriangleFillMode(MTLTriangleFillMode.Fill);
                encoder.SetDepthBias(0f, 0f, 0f);

                for (var i = 0; i < submission.Lines.Count; i++)
                {
                    var line = submission.Lines[i];
                    encoder.SetDepthStencilState(ResolveDepthState(line.DepthTest, depthWrite: true, submission.ReversedZ));
                    var drawU = new SceneDrawUniforms { World = line.World };
                    encoder.SetVertexBytes((nint)(&drawU), drawSize, 2);
                    var buf = _primitives.GetOrCreate(line.ResourceId, (long)line.Vertices.Length * 4, () => CreatePrimitiveBuffer(line.Vertices));
                    encoder.SetVertexBuffer(buf.Vertices, 0, 0);
                    encoder.DrawPrimitives(line.Topology == GpuPrimitiveTopology.LineStrip ? MTLPrimitiveType.LineStrip : MTLPrimitiveType.Line, 0, (nuint)line.VertexCount);
                }

                for (var i = 0; i < submission.Points.Count; i++)
                {
                    var pt = submission.Points[i];
                    encoder.SetDepthStencilState(ResolveDepthState(pt.DepthTest, depthWrite: true, submission.ReversedZ));
                    frameU.Counts = new Vector4(frameU.Counts.X, frameU.Counts.Y, pt.PointSize, 0f);
                    encoder.SetVertexBytes((nint)(&frameU), frameSize, 1);
                    var drawU = new SceneDrawUniforms { World = pt.World };
                    encoder.SetVertexBytes((nint)(&drawU), drawSize, 2);
                    var buf = _primitives.GetOrCreate(pt.ResourceId, (long)pt.Vertices.Length * 4, () => CreatePrimitiveBuffer(pt.Vertices));
                    encoder.SetVertexBuffer(buf.Vertices, 0, 0);
                    encoder.DrawPrimitives(MTLPrimitiveType.Point, 0, (nuint)pt.PointCount);
                }
            }
        }
        finally
        {
            try { encoder.EndEncoding(); } finally { Diagnostics.EndFrame(); }
        }
    }

    private IMTLDepthStencilState ResolveDepthState(bool depthTest, bool depthWrite, bool reversedZ)
    {
        if (!depthTest) return _noDepth!;
        if (reversedZ) return depthWrite ? _reversedDepth! : _reversedBlendDepth!;
        return depthWrite ? _depth : _blendDepth;
    }

    private static MTLCullMode ConvertCull(GpuCullMode cull) => cull switch
    {
        GpuCullMode.Back => MTLCullMode.Back,
        GpuCullMode.Front => MTLCullMode.Front,
        _ => MTLCullMode.None
    };

    // Construct Vector4 from four explicit scalars instead of new Vector4(Vector3, float):
    // under Android Release (Mono AOT arm64), Vector4(Vector3, float) can leave W as 0 (C466).
    private static Vector4 CreateVector4(Vector3 value, float w) => new(value.X, value.Y, value.Z, w);

    private static SceneFrameUniforms BuildFrameUniforms(GpuScene3DSubmission s, float pointSize, bool useShadows)
    {
        var u = new SceneFrameUniforms
        {
            ViewProjection = s.ViewProjection,
            ShadowViewProjection = s.ShadowViewProjection ?? Matrix4x4.Identity,
            CameraPos = CreateVector4(s.CameraPosition, 0f),
            AmbientSky = CreateVector4(s.AmbientSkyColor, s.AmbientIntensity),
            AmbientGround = CreateVector4(s.AmbientGroundColor, 0f),
            Counts = new Vector4(Math.Min(6, s.ClipPlanes.Count), Math.Min(4, s.Lights.Count), pointSize, 0f),
            ShadowParams = new Vector4(useShadows ? 1f : 0f, s.ShadowBias, s.ShadowStrength, 1f / ShadowMapSize)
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

    private Geometry CreateGeometry(GpuTriangleBatch batch)
    {
        IMTLBuffer? vertices = null, indices = null;
        try
        {
            vertices = _device.CreateBuffer(batch.Vertices.ToArray(), MTLResourceOptions.StorageModeShared) ?? throw new InvalidOperationException("Metal mesh vertices unavailable.");
            indices = _device.CreateBuffer(batch.Indices.ToArray(), MTLResourceOptions.StorageModeShared) ?? throw new InvalidOperationException("Metal mesh indices unavailable.");
            return new(vertices, indices);
        }
        catch { indices?.Dispose(); vertices?.Dispose(); throw; }
    }

    private PrimitiveBuffer CreatePrimitiveBuffer(ReadOnlyMemory<float> vertices)
    {
        var buf = _device.CreateBuffer(vertices.ToArray(), MTLResourceOptions.StorageModeShared)
            ?? throw new InvalidOperationException("Metal primitive vertices unavailable.");
        return new(buf);
    }

    private Image CreateImage(GpuTextureData? image)
    {
        var w = image?.Width ?? 1; var h = image?.Height ?? 1;
        using var desc = MTLTextureDescriptor.CreateTexture2DDescriptor(MTLPixelFormat.RGBA8Unorm, (nuint)w, (nuint)h, false);
        desc.Usage = MTLTextureUsage.ShaderRead; desc.StorageMode = MTLStorageMode.Shared;
        var texture = _device.CreateTexture(desc) ?? throw new InvalidOperationException("Metal mesh image unavailable.");
        try
        {
            byte[] white = [255, 255, 255, 255];
            var pixels = image is null ? white.AsSpan() : image.Pixels.Span;
            fixed (byte* p = pixels) texture.ReplaceRegion(MTLRegion.Create2D(0, 0, w, h), 0, (nint)p, (nuint)(w * 4));
            return new(texture);
        }
        catch { texture.Dispose(); throw; }
    }

    public void Dispose()
    {
        _meshes.Dispose(); _images.Dispose(); _primitives.Dispose();
        _flatNormalTexture?.Dispose(); _shadowTexture?.Dispose(); _dummyShadowTexture?.Dispose(); _shadowSampler?.Dispose();
        _shadowInstancedPipeline?.Dispose(); _shadowPipeline?.Dispose();
        _reversedBlendDepth?.Dispose(); _reversedDepth?.Dispose(); _noDepth?.Dispose();
        _linePointPipeline?.Dispose(); _sceneInstancedBlendPipeline?.Dispose(); _sceneInstancedPipeline?.Dispose();
        _sceneMeshBlendPipeline?.Dispose(); _sceneMeshPipeline?.Dispose();
        _blendDepth?.Dispose(); _blendPipeline?.Dispose();
        _sampler?.Dispose();
        _depth?.Dispose();
        _pipeline?.Dispose();
    }
}
