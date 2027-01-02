using System.Numerics;
using MicroSugar.Mxui.Rendering.Shaders;

#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
// Immutable resources belong to this pipeline/context. GL retains queued references
// on eviction; no buffer overwrites, CPU fence wait or shared software-mode cache.
internal sealed unsafe class GlTrianglePipeline : IDisposable
{
    private readonly GlApi _gl;
    private uint _program;
    private readonly int[] _attributes = new int[4];
    internal GpuMeshUploadDiagnostics Diagnostics { get; } = new();
    private readonly GpuMeshResourceCache<Geometry> _meshes;
    private readonly GpuMeshResourceCache<Image> _images;
    private readonly GpuMeshResourceCache<PrimitiveBuffer> _primitives;
    private sealed class Geometry(GlApi gl, uint vao, uint vertices, uint indices) : IDisposable
    {
        internal readonly uint Vao = vao, Vertices = vertices, Indices = indices;
        public void Dispose() { var v = Vao; gl.DeleteVertexArrays(1, &v); v = Vertices; gl.DeleteBuffers(1, &v); v = Indices; gl.DeleteBuffers(1, &v); }
    }
    private sealed class PrimitiveBuffer(GlApi gl, uint vao, uint vertices) : IDisposable
    {
        internal readonly uint Vao = vao, Vertices = vertices;
        public void Dispose() { var v = Vao; gl.DeleteVertexArrays(1, &v); v = Vertices; gl.DeleteBuffers(1, &v); }
    }
    private sealed class Image(GlApi gl, uint texture) : IDisposable
    {
        internal readonly uint Texture = texture;
        public void Dispose() { var t = Texture; gl.DeleteTextures(1, &t); }
    }
    private readonly int _transform, _normal, _tint, _light, _parameters;

    // Lazy scene3D multi-primitive / engineering programs & dynamic instancing resources
    private bool _sceneInitialized;
    private uint _linePointProgram, _sceneMeshProgram, _sceneInstancedProgram, _shadowProgram, _shadowInstancedProgram;
    private uint _instancedVao, _instanceVbo, _shadowVao, _shadowFbo, _shadowTex, _flatNormalTex;
    private bool _shadowFailed;
    private const int ShadowMapSize = 1024;
    private readonly int[] _lineAttribs = new int[2];
    private readonly int[] _sceneMeshAttribs = new int[4];
    private readonly int[] _instMeshAttribs = new int[9];
    private readonly int[] _shadowInstAttribs = new int[5];
    private int _shadowPosAttrib;
    private int _lpWorld, _lpVp, _lpPointSize, _lpClipCount, _lpClipPlanes;
    private int _shWorld, _shVp, _shClipCount, _shClipPlanes;
    private int _shiVp, _shiClipCount, _shiClipPlanes;
    private SceneMeshUniforms _smU, _siU;

    private struct SceneMeshUniforms
    {
        public int World, NormalTransform, ViewProjection, Tint, CameraPos;
        public int AmbientSky, AmbientGround, PbrParams, EmissiveBlend;
        public int ClipCount, ClipPlanes, LightCount;
        public int LightPosDir, LightColorInt, LightSpotRange, LightConeFlags, Image;
        public int ShadowMap, NormalMap, ShadowViewProjection, ShadowParams, NormalScale;
    }

    internal GlTrianglePipeline(GlApi gl)
    {
        _gl = gl;
        _meshes = new(GpuMeshResourceKind.Geometry, Diagnostics);
        _images = new(GpuMeshResourceKind.Texture, Diagnostics);
        _primitives = new(GpuMeshResourceKind.Geometry, Diagnostics);
        try
        {
            _program = gl.Program(BasicMeshShaders.Vertex(gl.IsEs), BasicMeshShaders.Fragment(gl.IsEs));
            // GLSL 150 has no layout locations; query the linked attribute locations.
            var getAttrib = (delegate* unmanaged<uint, byte*, int>)gl.Resolve("glGetAttribLocation");
            if (getAttrib == null)
                throw new EntryPointNotFoundException("glGetAttribLocation");
            string[] names = ["position", "normal", "color", "uv"];
            for (var i = 0; i < names.Length; i++)
            {
                var bytes = System.Text.Encoding.ASCII.GetBytes(names[i] + '\0');
                fixed (byte* name = bytes) _attributes[i] = getAttrib(_program, name);
                if (_attributes[i] < 0) throw new InvalidOperationException("Missing mesh attribute: " + names[i]);
            }

            _transform = gl.Location(_program, "transform");
            _normal = gl.Location(_program, "normalTransform");
            _tint = gl.Location(_program, "tint");
            _light = gl.Location(_program, "light");
            _parameters = gl.Location(_program, "parameters");
            gl.UseProgram(_program);
            gl.Uniform1i(gl.Location(_program, "image"), 0);
            gl.CheckError();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void EnsureScenePrograms()
    {
        if (_sceneInitialized) return;
        var gl = _gl;
        var getAttrib = (delegate* unmanaged<uint, byte*, int>)gl.Resolve("glGetAttribLocation");
        if (getAttrib == null) throw new EntryPointNotFoundException("glGetAttribLocation");

        int Attrib(uint prog, string name)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(name + '\0');
            fixed (byte* ptr = bytes) return getAttrib(prog, ptr);
        }

        _linePointProgram = gl.Program(GlScene3DShaders.LinePointVertex(gl.IsEs), GlScene3DShaders.LinePointFragment(gl.IsEs));
        _lineAttribs[0] = Attrib(_linePointProgram, "position");
        _lineAttribs[1] = Attrib(_linePointProgram, "color");
        _lpWorld = gl.Location(_linePointProgram, "world");
        _lpVp = gl.Location(_linePointProgram, "viewProjection");
        _lpPointSize = gl.Location(_linePointProgram, "pointSize");
        _lpClipCount = gl.Location(_linePointProgram, "clipCount");
        _lpClipPlanes = gl.Location(_linePointProgram, "clipPlanes");

        _sceneMeshProgram = gl.Program(GlScene3DShaders.SceneMeshVertex(gl.IsEs, instanced: false), GlScene3DShaders.SceneMeshFragment(gl.IsEs));
        _sceneMeshAttribs[0] = Attrib(_sceneMeshProgram, "position");
        _sceneMeshAttribs[1] = Attrib(_sceneMeshProgram, "normal");
        _sceneMeshAttribs[2] = Attrib(_sceneMeshProgram, "color");
        _sceneMeshAttribs[3] = Attrib(_sceneMeshProgram, "uv");
        _smU = ResolveSceneMeshUniforms(_sceneMeshProgram);
        gl.UseProgram(_sceneMeshProgram);
        gl.Uniform1i(_smU.Image, 0);
        if (_smU.ShadowMap >= 0) gl.Uniform1i(_smU.ShadowMap, 1);
        if (_smU.NormalMap >= 0) gl.Uniform1i(_smU.NormalMap, 2);

        _sceneInstancedProgram = gl.Program(GlScene3DShaders.SceneMeshVertex(gl.IsEs, instanced: true), GlScene3DShaders.SceneMeshFragment(gl.IsEs));
        string[] instNames = ["position", "normal", "color", "uv", "instCol0", "instCol1", "instCol2", "instCol3", "instColor"];
        for (var i = 0; i < instNames.Length; i++) _instMeshAttribs[i] = Attrib(_sceneInstancedProgram, instNames[i]);
        _siU = ResolveSceneMeshUniforms(_sceneInstancedProgram);
        gl.UseProgram(_sceneInstancedProgram);
        gl.Uniform1i(_siU.Image, 0);
        if (_siU.ShadowMap >= 0) gl.Uniform1i(_siU.ShadowMap, 1);
        if (_siU.NormalMap >= 0) gl.Uniform1i(_siU.NormalMap, 2);

        _shadowProgram = gl.Program(GlScene3DShaders.SceneShadowVertex(gl.IsEs, instanced: false), GlScene3DShaders.SceneShadowFragment(gl.IsEs));
        _shadowPosAttrib = Attrib(_shadowProgram, "position");
        _shWorld = gl.Location(_shadowProgram, "world");
        _shVp = gl.Location(_shadowProgram, "shadowViewProjection");
        _shClipCount = gl.Location(_shadowProgram, "clipCount");
        _shClipPlanes = gl.Location(_shadowProgram, "clipPlanes");

        _shadowInstancedProgram = gl.Program(GlScene3DShaders.SceneShadowVertex(gl.IsEs, instanced: true), GlScene3DShaders.SceneShadowFragment(gl.IsEs));
        string[] shInstNames = ["position", "instCol0", "instCol1", "instCol2", "instCol3"];
        for (var i = 0; i < shInstNames.Length; i++) _shadowInstAttribs[i] = Attrib(_shadowInstancedProgram, shInstNames[i]);
        _shiVp = gl.Location(_shadowInstancedProgram, "shadowViewProjection");
        _shiClipCount = gl.Location(_shadowInstancedProgram, "clipCount");
        _shiClipPlanes = gl.Location(_shadowInstancedProgram, "clipPlanes");

        uint vao = 0, vbo = 0, svao = 0, fnt = 0;
        gl.GenVertexArrays(1, &vao);
        gl.GenBuffers(1, &vbo);
        gl.GenVertexArrays(1, &svao);
        gl.GenTextures(1, &fnt);
        _instancedVao = vao;
        _instanceVbo = vbo;
        _shadowVao = svao;
        _flatNormalTex = fnt;
        gl.ActiveTexture(0x84c2);
        gl.BindTexture(0x0de1, fnt);
        gl.TexParameteri(0x0de1, 0x2801, 0x2600);
        gl.TexParameteri(0x0de1, 0x2800, 0x2600);
        uint flatNormal = 0xFFFF8080u; // RGBA (128, 128, 255, 255)
        gl.TexImage2D(0x0de1, 0, 0x8058, 1, 1, 0, 0x1908, 0x1401, &flatNormal);
        gl.ActiveTexture(0x84c0);
        gl.CheckError();
        _sceneInitialized = true;
    }

    private bool EnsureShadowTarget()
    {
        if (_shadowFbo != 0) return true;
        if (_shadowFailed) return false;
        var gl = _gl;
        uint fbo = 0, tex = 0;
        try
        {
            gl.GenTextures(1, &tex);
            gl.GenFramebuffers(1, &fbo);
            if (tex == 0 || fbo == 0) { _shadowFailed = true; return false; }
            gl.ActiveTexture(0x84c1);
            gl.BindTexture(0x0de1, tex);
            gl.TexParameteri(0x0de1, 0x2801, 0x2600); // GL_NEAREST
            gl.TexParameteri(0x0de1, 0x2800, 0x2600);
            gl.TexParameteri(0x0de1, 0x2802, 0x812f); // GL_CLAMP_TO_EDGE
            gl.TexParameteri(0x0de1, 0x2803, 0x812f);
            gl.TexImage2D(0x0de1, 0, 0x81a6, ShadowMapSize, ShadowMapSize, 0, 0x1902, 0x1405, null); // DEPTH_COMPONENT24 / DEPTH_COMPONENT / UNSIGNED_INT
            gl.BindFramebuffer(0x8d40, fbo);
            gl.FramebufferTexture2D(0x8d40, 0x8d00, 0x0de1, tex, 0); // GL_DEPTH_ATTACHMENT
            if (gl.IsEs)
            {
                if (gl.DrawBuffers != null) { uint none = 0; gl.DrawBuffers(1, &none); }
                if (gl.ReadBuffer != null) gl.ReadBuffer(0);
            }
            else
            {
                if (gl.DrawBuffer != null) gl.DrawBuffer(0);
                if (gl.ReadBuffer != null) gl.ReadBuffer(0);
            }
            if (gl.CheckFramebufferStatus(0x8d40) != 0x8cd5)
            {
                gl.DeleteFramebuffers(1, &fbo);
                gl.DeleteTextures(1, &tex);
                _shadowFailed = true;
                return false;
            }
            gl.ActiveTexture(0x84c0);
            _shadowFbo = fbo;
            _shadowTex = tex;
            return true;
        }
        catch
        {
            if (fbo != 0) gl.DeleteFramebuffers(1, &fbo);
            if (tex != 0) gl.DeleteTextures(1, &tex);
            _shadowFailed = true;
            return false;
        }
    }

    private SceneMeshUniforms ResolveSceneMeshUniforms(uint prog)
    {
        var gl = _gl;
        return new SceneMeshUniforms
        {
            World = gl.Location(prog, "world"),
            NormalTransform = gl.Location(prog, "normalTransform"),
            ViewProjection = gl.Location(prog, "viewProjection"),
            Tint = gl.Location(prog, "tint"),
            CameraPos = gl.Location(prog, "cameraPos"),
            AmbientSky = gl.Location(prog, "ambientSky"),
            AmbientGround = gl.Location(prog, "ambientGround"),
            PbrParams = gl.Location(prog, "pbrParams"),
            EmissiveBlend = gl.Location(prog, "emissiveBlend"),
            ClipCount = gl.Location(prog, "clipCount"),
            ClipPlanes = gl.Location(prog, "clipPlanes"),
            LightCount = gl.Location(prog, "lightCount"),
            LightPosDir = gl.Location(prog, "lightPosDir"),
            LightColorInt = gl.Location(prog, "lightColorInt"),
            LightSpotRange = gl.Location(prog, "lightSpotRange"),
            LightConeFlags = gl.Location(prog, "lightConeFlags"),
            Image = gl.Location(prog, "image"),
            ShadowMap = gl.Location(prog, "shadowMap"),
            NormalMap = gl.Location(prog, "normalMap"),
            ShadowViewProjection = gl.Location(prog, "shadowViewProjection"),
            ShadowParams = gl.Location(prog, "shadowParams"),
            NormalScale = gl.Location(prog, "normalScale")
        };
    }

    internal void Draw(uint framebuffer, int width, int height, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
    {
        batches = GpuTriangleBatch.OrderForRendering(batches, viewProjection);
        Diagnostics.BeginFrame();
        try
        {
            var gl = _gl;
            BeginRenderTarget(framebuffer, width, height, transparent, reversedZ: false);
            gl.UseProgram(_program);
            gl.ActiveTexture(0x84c0);
            gl.BindSampler(0, 0);
            gl.BindBuffer(0x88ec, 0);
            gl.PixelStorei(0x0cf5, 1);
            gl.PixelStorei(0x0cf2, 0);
            gl.PixelStorei(0x0cf3, 0);
            gl.PixelStorei(0x0cf4, 0);
            foreach (var batch in batches)
            {
                var blend = batch.AlphaMode == GpuMeshAlphaMode.Blend;
                if (blend) gl.Enable(0x0be2); else gl.Disable(0x0be2);
                gl.DepthMask((byte)(blend ? 0 : 1));
                gl.BlendFuncSeparate(1, 0x0303, 1, 0x0303);
                gl.BlendEquationSeparate(0x8006, 0x8006);
                var u = batch.Uniforms(viewProjection);
                var transform = u.Transform;
                var normal = u.Normal;
                var tint = u.Tint;
                var light = u.Light;
                var parameters = u.Parameters;
                gl.UniformMatrix4fv(_transform, 1, 0, (float*)&transform);
                gl.UniformMatrix4fv(_normal, 1, 0, (float*)&normal);
                gl.Uniform4fv(_tint, 1, (float*)&tint);
                gl.Uniform4fv(_light, 1, (float*)&light);
                gl.Uniform4fv(_parameters, 1, (float*)&parameters);
                var geometry = _meshes.GetOrCreate(batch.GeometryId,
                    ((long)batch.Vertices.Length + batch.Indices.Length) * 4, () => CreateGeometry(batch));
                var image = _images.GetOrCreate(batch.Texture?.ResourceId ?? 0,
                    batch.Texture?.Pixels.Length ?? 4, () => CreateImage(batch.Texture));
                gl.BindVertexArray(geometry.Vao);
                gl.BindTexture(0x0de1, image.Texture);
                gl.DrawElements(0x0004, batch.Indices.Length, 0x1405, null);
            }

            gl.CheckError();
        }
        finally { Diagnostics.EndFrame(); }
    }

    internal void DrawScene(uint framebuffer, int width, int height, GpuScene3DSubmission submission, bool transparent)
    {
        if (submission is null) throw new ArgumentNullException(nameof(submission));
        submission.Validate();
        EnsureScenePrograms();
        Diagnostics.BeginFrame();
        try
        {
            var gl = _gl;
            gl.ActiveTexture(0x84c0); gl.BindSampler(0, 0);
            gl.ActiveTexture(0x84c1); gl.BindSampler(1, 0);
            gl.ActiveTexture(0x84c2); gl.BindSampler(2, 0);
            gl.ActiveTexture(0x84c0);
            gl.BindBuffer(0x88ec, 0);
            gl.PixelStorei(0x0cf5, 1);
            gl.PixelStorei(0x0cf2, 0);
            gl.PixelStorei(0x0cf3, 0);
            gl.PixelStorei(0x0cf4, 0);

            var vp = submission.ViewProjection;
            var clipCount = Math.Min(6, submission.ClipPlanes.Count);
            Vector4* clips = stackalloc Vector4[6];
            for (var i = 0; i < clipCount; i++) clips[i] = submission.ClipPlanes[i];

            var lightCount = Math.Min(4, submission.Lights.Count);
            Vector4* lPos = stackalloc Vector4[4];
            Vector4* lCol = stackalloc Vector4[4];
            Vector4* lSpot = stackalloc Vector4[4];
            Vector4* lCone = stackalloc Vector4[4];
            for (var i = 0; i < lightCount; i++)
            {
                lPos[i] = submission.Lights[i].PositionOrDirection;
                lCol[i] = submission.Lights[i].ColorIntensity;
                lSpot[i] = submission.Lights[i].SpotDirectionRange;
                lCone[i] = submission.Lights[i].ConeAndFlags;
            }

            var ambSky = CreateVector4(submission.AmbientSkyColor, submission.AmbientIntensity);
            var ambGround = CreateVector4(submission.AmbientGroundColor, 0f);
            var camPos = submission.CameraPosition;

            // Pass 0: Optional directional depth shadow map
            var shadowVp = submission.ShadowViewProjection ?? Matrix4x4.Identity;
            var useShadows = submission.HasShadows && EnsureShadowTarget();
            if (useShadows)
            {
                gl.BindFramebuffer(0x8d40, _shadowFbo);
                gl.Viewport(0, 0, ShadowMapSize, ShadowMapSize);
                gl.Disable(0x0c11); gl.Disable(0x0b90); gl.Disable(0x0be2); gl.Disable(0x0b44); gl.Disable(0x8c89);
                if (!gl.IsEs) gl.PolygonMode(0x0408, 0x1b02);
                gl.ColorMask(0, 0, 0, 0);
                gl.Enable(0x0b71); gl.DepthFunc(0x0201u); gl.DepthMask(1);
                gl.Enable(0x8037);
                if (gl.PolygonOffset != null) gl.PolygonOffset(2.0f, 4.0f);
                if (gl.IsEs) gl.ClearDepthf(1f); else gl.ClearDepth(1.0);
                gl.Clear(0x0100);

                if (submission.Meshes.Count > 0)
                {
                    gl.UseProgram(_shadowProgram);
                    gl.UniformMatrix4fv(_shVp, 1, 0, (float*)&shadowVp);
                    gl.Uniform1i(_shClipCount, clipCount);
                    if (clipCount > 0) gl.Uniform4fv(_shClipPlanes, clipCount, (float*)clips);
                    for (var i = 0; i < submission.Meshes.Count; i++)
                    {
                        var draw = submission.Meshes[i];
                        if (draw.IsOverlay || draw.Batch.AlphaMode == GpuMeshAlphaMode.Blend) continue;
                        var batch = draw.Batch;
                        var geometry = _meshes.GetOrCreate(batch.GeometryId,
                            ((long)batch.Vertices.Length + batch.Indices.Length) * 4, () => CreateGeometry(batch));
                        var w = batch.World;
                        gl.UniformMatrix4fv(_shWorld, 1, 0, (float*)&w);
                        gl.BindVertexArray(_shadowVao);
                        gl.BindBuffer(0x8892, geometry.Vertices);
                        gl.BindBuffer(0x8893, geometry.Indices);
                        if (_shadowPosAttrib >= 0)
                        {
                            gl.EnableVertexAttribArray((uint)_shadowPosAttrib);
                            gl.VertexAttribPointer((uint)_shadowPosAttrib, 3, 0x1406, 0, BasicMeshShaders.VertexStride, (void*)0);
                        }
                        gl.DrawElements(0x0004, batch.Indices.Length, 0x1405, null);
                    }
                }

                if (submission.InstancedMeshes.Count > 0 && gl.DrawElementsInstanced != null && gl.VertexAttribDivisor != null)
                {
                    gl.UseProgram(_shadowInstancedProgram);
                    gl.UniformMatrix4fv(_shiVp, 1, 0, (float*)&shadowVp);
                    gl.Uniform1i(_shiClipCount, clipCount);
                    if (clipCount > 0) gl.Uniform4fv(_shiClipPlanes, clipCount, (float*)clips);
                    for (var i = 0; i < submission.InstancedMeshes.Count; i++)
                    {
                        var inst = submission.InstancedMeshes[i];
                        if (inst.Prototype.AlphaMode == GpuMeshAlphaMode.Blend) continue;
                        var proto = inst.Prototype;
                        var geometry = _meshes.GetOrCreate(proto.GeometryId,
                            ((long)proto.Vertices.Length + proto.Indices.Length) * 4, () => CreateGeometry(proto));
                        var count = inst.InstanceCount;
                        var packed = new float[count * 16];
                        var worlds = inst.InstanceWorlds.Span;
                        for (var k = 0; k < count; k++)
                        {
                            var m = worlds[k];
                            var o = k * 16;
                            packed[o + 0] = m.M11; packed[o + 1] = m.M12; packed[o + 2] = m.M13; packed[o + 3] = m.M14;
                            packed[o + 4] = m.M21; packed[o + 5] = m.M22; packed[o + 6] = m.M23; packed[o + 7] = m.M24;
                            packed[o + 8] = m.M31; packed[o + 9] = m.M32; packed[o + 10] = m.M33; packed[o + 11] = m.M34;
                            packed[o + 12] = m.M41; packed[o + 13] = m.M42; packed[o + 14] = m.M43; packed[o + 15] = m.M44;
                        }
                        gl.BindVertexArray(_instancedVao);
                        gl.BindBuffer(0x8892, geometry.Vertices);
                        gl.BindBuffer(0x8893, geometry.Indices);
                        if (_shadowInstAttribs[0] >= 0)
                        {
                            gl.EnableVertexAttribArray((uint)_shadowInstAttribs[0]);
                            gl.VertexAttribPointer((uint)_shadowInstAttribs[0], 3, 0x1406, 0, BasicMeshShaders.VertexStride, (void*)0);
                            gl.VertexAttribDivisor((uint)_shadowInstAttribs[0], 0);
                        }
                        gl.BindBuffer(0x8892, _instanceVbo);
                        fixed (float* pInst = packed)
                            gl.BufferData(0x8892, packed.Length * sizeof(float), pInst, 0x88e0);
                        for (var a = 0; a < 4; a++)
                        {
                            var loc = _shadowInstAttribs[1 + a];
                            if (loc < 0) continue;
                            gl.EnableVertexAttribArray((uint)loc);
                            gl.VertexAttribPointer((uint)loc, 4, 0x1406, 0, 64, (void*)(a * 16));
                            gl.VertexAttribDivisor((uint)loc, 1);
                        }
                        gl.DrawElementsInstanced(0x0004, proto.Indices.Length, 0x1405, null, count);
                    }
                }
                gl.Disable(0x8037);
            }

            // Pass 1: Main color + depth target
            BeginRenderTarget(framebuffer, width, height, transparent, submission.ReversedZ);
            var defaultWhite = _images.GetOrCreate(0, 4, () => CreateImage(null));
            gl.ActiveTexture(0x84c1); gl.BindTexture(0x0de1, useShadows ? _shadowTex : defaultWhite.Texture);
            gl.ActiveTexture(0x84c2); gl.BindTexture(0x0de1, _flatNormalTex);
            gl.ActiveTexture(0x84c0);
            var shadowParams = new Vector4(useShadows ? 1f : 0f, submission.ShadowBias, submission.ShadowStrength, 1f / ShadowMapSize);

            // 1. Standard & Overlay Meshes
            if (submission.Meshes.Count > 0)
            {
                gl.UseProgram(_sceneMeshProgram);
                UploadSceneCommonUniforms(_smU, ref vp, camPos, ambSky, ambGround, clipCount, clips, lightCount, lPos, lCol, lSpot, lCone, ref shadowVp, shadowParams);
                for (var i = 0; i < submission.Meshes.Count; i++)
                {
                    var draw = submission.Meshes[i];
                    var batch = draw.Batch;
                    var mat = draw.Material;
                    ApplyMaterialState(mat, batch.AlphaMode == GpuMeshAlphaMode.Blend, submission.ReversedZ);

                    var world = batch.World;
                    var normal = batch.NormalTransform;
                    var tint = batch.Tint;
                    var pbr = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, batch.AlphaCutoff);
                    var em = CreateVector4(mat.Emissive, batch.AlphaMode == GpuMeshAlphaMode.Blend ? 1f : 0f);

                    gl.UniformMatrix4fv(_smU.World, 1, 0, (float*)&world);
                    gl.UniformMatrix4fv(_smU.NormalTransform, 1, 0, (float*)&normal);
                    gl.Uniform4fv(_smU.Tint, 1, (float*)&tint);
                    gl.Uniform4fv(_smU.PbrParams, 1, (float*)&pbr);
                    gl.Uniform4fv(_smU.EmissiveBlend, 1, (float*)&em);

                    var geometry = _meshes.GetOrCreate(batch.GeometryId,
                        ((long)batch.Vertices.Length + batch.Indices.Length) * 4, () => CreateGeometry(batch));
                    var image = _images.GetOrCreate(batch.Texture?.ResourceId ?? 0,
                        batch.Texture?.Pixels.Length ?? 4, () => CreateImage(batch.Texture));
                    BindNormalTexture(mat, _smU);
                    gl.BindVertexArray(geometry.Vao);
                    gl.ActiveTexture(0x84c0);
                    gl.BindTexture(0x0de1, image.Texture);
                    gl.DrawElements(0x0004, batch.Indices.Length, 0x1405, null);
                }
            }

            // 2. Hardware-Instanced Meshes
            if (submission.InstancedMeshes.Count > 0)
            {
                var canHardwareInstance = gl.DrawElementsInstanced != null && gl.VertexAttribDivisor != null;
                if (canHardwareInstance)
                {
                    gl.UseProgram(_sceneInstancedProgram);
                    UploadSceneCommonUniforms(_siU, ref vp, camPos, ambSky, ambGround, clipCount, clips, lightCount, lPos, lCol, lSpot, lCone, ref shadowVp, shadowParams);
                }
                else
                {
                    gl.UseProgram(_sceneMeshProgram);
                    UploadSceneCommonUniforms(_smU, ref vp, camPos, ambSky, ambGround, clipCount, clips, lightCount, lPos, lCol, lSpot, lCone, ref shadowVp, shadowParams);
                }

                for (var i = 0; i < submission.InstancedMeshes.Count; i++)
                {
                    var inst = submission.InstancedMeshes[i];
                    var proto = inst.Prototype;
                    var mat = inst.Material;
                    ApplyMaterialState(mat, proto.AlphaMode == GpuMeshAlphaMode.Blend, submission.ReversedZ);

                    var geometry = _meshes.GetOrCreate(proto.GeometryId,
                        ((long)proto.Vertices.Length + proto.Indices.Length) * 4, () => CreateGeometry(proto));
                    var image = _images.GetOrCreate(proto.Texture?.ResourceId ?? 0,
                        proto.Texture?.Pixels.Length ?? 4, () => CreateImage(proto.Texture));
                    BindNormalTexture(mat, canHardwareInstance ? _siU : _smU);
                    gl.ActiveTexture(0x84c0);
                    gl.BindTexture(0x0de1, image.Texture);

                    var tint = proto.Tint;
                    var pbr = new Vector4(mat.Metallic, mat.Roughness, (float)mat.ShadingMode, proto.AlphaCutoff);
                    var em = CreateVector4(mat.Emissive, proto.AlphaMode == GpuMeshAlphaMode.Blend ? 1f : 0f);

                    if (canHardwareInstance)
                    {
                        gl.Uniform4fv(_siU.Tint, 1, (float*)&tint);
                        gl.Uniform4fv(_siU.PbrParams, 1, (float*)&pbr);
                        gl.Uniform4fv(_siU.EmissiveBlend, 1, (float*)&em);

                        var count = inst.InstanceCount;
                        var packed = new float[count * 20];
                        var worlds = inst.InstanceWorlds.Span;
                        var colors = inst.InstanceColors.Span;
                        for (var k = 0; k < count; k++)
                        {
                            var m = worlds[k];
                            var c = colors[k];
                            var o = k * 20;
                            packed[o + 0] = m.M11; packed[o + 1] = m.M12; packed[o + 2] = m.M13; packed[o + 3] = m.M14;
                            packed[o + 4] = m.M21; packed[o + 5] = m.M22; packed[o + 6] = m.M23; packed[o + 7] = m.M24;
                            packed[o + 8] = m.M31; packed[o + 9] = m.M32; packed[o + 10] = m.M33; packed[o + 11] = m.M34;
                            packed[o + 12] = m.M41; packed[o + 13] = m.M42; packed[o + 14] = m.M43; packed[o + 15] = m.M44;
                            packed[o + 16] = c.X; packed[o + 17] = c.Y; packed[o + 18] = c.Z; packed[o + 19] = c.W;
                        }

                        gl.BindVertexArray(_instancedVao);
                        gl.BindBuffer(0x8892, geometry.Vertices);
                        gl.BindBuffer(0x8893, geometry.Indices);
                        int[] sizes = [3, 3, 4, 2], offsets = [0, 12, 24, 40];
                        for (var a = 0; a < 4; a++)
                        {
                            if (_instMeshAttribs[a] < 0) continue;
                            gl.EnableVertexAttribArray((uint)_instMeshAttribs[a]);
                            gl.VertexAttribPointer((uint)_instMeshAttribs[a], sizes[a], 0x1406, 0, BasicMeshShaders.VertexStride, (void*)offsets[a]);
                            gl.VertexAttribDivisor((uint)_instMeshAttribs[a], 0);
                        }

                        gl.BindBuffer(0x8892, _instanceVbo);
                        fixed (float* pInst = packed)
                            gl.BufferData(0x8892, packed.Length * sizeof(float), pInst, 0x88e0); // GL_STREAM_DRAW
                        for (var a = 0; a < 5; a++)
                        {
                            var loc = _instMeshAttribs[4 + a];
                            if (loc < 0) continue;
                            gl.EnableVertexAttribArray((uint)loc);
                            gl.VertexAttribPointer((uint)loc, 4, 0x1406, 0, 80, (void*)(a * 16));
                            gl.VertexAttribDivisor((uint)loc, 1);
                        }

                        gl.DrawElementsInstanced(0x0004, proto.Indices.Length, 0x1405, null, count);
                    }
                    else
                    {
                        gl.BindVertexArray(geometry.Vao);
                        gl.Uniform4fv(_smU.PbrParams, 1, (float*)&pbr);
                        gl.Uniform4fv(_smU.EmissiveBlend, 1, (float*)&em);
                        var worlds = inst.InstanceWorlds.Span;
                        var colors = inst.InstanceColors.Span;
                        for (var k = 0; k < worlds.Length; k++)
                        {
                            var w = worlds[k];
                            Matrix4x4.Invert(w, out var inv);
                            var n = Matrix4x4.Transpose(inv);
                            var t = tint * colors[k];
                            gl.UniformMatrix4fv(_smU.World, 1, 0, (float*)&w);
                            gl.UniformMatrix4fv(_smU.NormalTransform, 1, 0, (float*)&n);
                            gl.Uniform4fv(_smU.Tint, 1, (float*)&t);
                            gl.DrawElements(0x0004, proto.Indices.Length, 0x1405, null);
                        }
                    }
                }
            }

            // Reset polygon fill & offset before lines/points
            gl.Disable(0x8037); // GL_POLYGON_OFFSET_FILL
            gl.Disable(0x0b44); // GL_CULL_FACE
            if (!gl.IsEs) gl.PolygonMode(0x0408, 0x1b02);

            // 3. Lines & Point Clouds
            if (submission.Lines.Count > 0 || submission.Points.Count > 0)
            {
                gl.UseProgram(_linePointProgram);
                gl.UniformMatrix4fv(_lpVp, 1, 0, (float*)&vp);
                gl.Uniform1i(_lpClipCount, clipCount);
                if (clipCount > 0) gl.Uniform4fv(_lpClipPlanes, clipCount, (float*)clips);
                gl.Enable(0x0be2);
                gl.BlendFuncSeparate(1, 0x0303, 1, 0x0303);
                gl.BlendEquationSeparate(0x8006, 0x8006);

                for (var i = 0; i < submission.Lines.Count; i++)
                {
                    var line = submission.Lines[i];
                    if (line.DepthTest) gl.Enable(0x0b71); else gl.Disable(0x0b71);
                    gl.DepthMask(1);
                    if (!gl.IsEs && gl.LineWidth != null) gl.LineWidth(Math.Max(1f, Math.Min(line.LineWidth, 8f)));
                    var w = line.World;
                    gl.UniformMatrix4fv(_lpWorld, 1, 0, (float*)&w);
                    gl.Uniform1f(_lpPointSize, 1f);
                    var buf = _primitives.GetOrCreate(line.ResourceId, (long)line.Vertices.Length * 4, () => CreatePrimitiveBuffer(line.Vertices.Span));
                    gl.BindVertexArray(buf.Vao);
                    gl.DrawArrays(line.Topology == GpuPrimitiveTopology.LineStrip ? 0x0003u : 0x0001u, 0, line.VertexCount);
                }

                if (submission.Points.Count > 0)
                {
                    if (!gl.IsEs) gl.Enable(0x8642); // GL_PROGRAM_POINT_SIZE
                    try
                    {
                        for (var i = 0; i < submission.Points.Count; i++)
                        {
                            var pt = submission.Points[i];
                            if (pt.DepthTest) gl.Enable(0x0b71); else gl.Disable(0x0b71);
                            gl.DepthMask(1);
                            var w = pt.World;
                            gl.UniformMatrix4fv(_lpWorld, 1, 0, (float*)&w);
                            gl.Uniform1f(_lpPointSize, pt.PointSize);
                            var buf = _primitives.GetOrCreate(pt.ResourceId, (long)pt.Vertices.Length * 4, () => CreatePrimitiveBuffer(pt.Vertices.Span));
                            gl.BindVertexArray(buf.Vao);
                            gl.DrawArrays(0x0000u, 0, pt.PointCount); // GL_POINTS
                        }
                    }
                    finally
                    {
                        if (!gl.IsEs) gl.Disable(0x8642);
                    }
                }
            }

            gl.CheckError();
        }
        finally
        {
            _gl.Disable(0x8037);
            Diagnostics.EndFrame();
        }
    }

    // Construct Vector4 from four explicit scalars instead of new Vector4(Vector3, float):
    // under Android Release (Mono AOT arm64), Vector4(Vector3, float) can leave W as 0 (C466).
    private static Vector4 CreateVector4(Vector3 value, float w) => new(value.X, value.Y, value.Z, w);

    private void BeginRenderTarget(uint framebuffer, int width, int height, bool transparent, bool reversedZ)
    {
        var gl = _gl;
        gl.BindFramebuffer(0x8d40, framebuffer);
        gl.Viewport(0, 0, width, height);
        gl.Disable(0x0c11);
        gl.Disable(0x0b90);
        gl.Disable(0x0be2);
        gl.Disable(0x0b44);
        gl.Disable(0x8c89);
        gl.Disable(0x8037);
        if (!gl.IsEs)
        {
            gl.Disable(0x8db9);
            gl.Disable(0x0bf2);
            gl.PolygonMode(0x0408, 0x1b02);
        }

        gl.ColorMask(1, 1, 1, 1);
        gl.Enable(0x0b71);
        gl.DepthFunc(reversedZ ? 0x0204u : 0x0201u); // GL_GREATER vs GL_LESS
        gl.DepthMask(1);
        var clearZ = reversedZ ? 0f : 1f;
        if (gl.IsEs) gl.ClearDepthf(clearZ);
        else gl.ClearDepth(clearZ);
        gl.ClearColor(0, 0, 0, transparent ? 0 : 1);
        gl.Clear(0x4000 | 0x0100);
    }

    private void UploadSceneCommonUniforms(
        SceneMeshUniforms u, ref Matrix4x4 vp, Vector3 camPos, Vector4 ambSky, Vector4 ambGround,
        int clipCount, Vector4* clips, int lightCount, Vector4* lPos, Vector4* lCol, Vector4* lSpot, Vector4* lCone,
        ref Matrix4x4 shadowVp, Vector4 shadowParams)
    {
        var gl = _gl;
        fixed (Matrix4x4* pVp = &vp) gl.UniformMatrix4fv(u.ViewProjection, 1, 0, (float*)pVp);
        var cp = CreateVector4(camPos, 0f);
        if (u.CameraPos >= 0) gl.Uniform4f(u.CameraPos, cp.X, cp.Y, cp.Z, 0f);
        gl.Uniform4fv(u.AmbientSky, 1, (float*)&ambSky);
        gl.Uniform4fv(u.AmbientGround, 1, (float*)&ambGround);
        gl.Uniform1i(u.ClipCount, clipCount);
        if (clipCount > 0) gl.Uniform4fv(u.ClipPlanes, clipCount, (float*)clips);
        gl.Uniform1i(u.LightCount, lightCount);
        if (lightCount > 0)
        {
            gl.Uniform4fv(u.LightPosDir, lightCount, (float*)lPos);
            gl.Uniform4fv(u.LightColorInt, lightCount, (float*)lCol);
            gl.Uniform4fv(u.LightSpotRange, lightCount, (float*)lSpot);
            gl.Uniform4fv(u.LightConeFlags, lightCount, (float*)lCone);
        }
        if (u.ShadowViewProjection >= 0) fixed (Matrix4x4* pSv = &shadowVp) gl.UniformMatrix4fv(u.ShadowViewProjection, 1, 0, (float*)pSv);
        if (u.ShadowParams >= 0) gl.Uniform4fv(u.ShadowParams, 1, (float*)&shadowParams);
    }

    private void BindNormalTexture(GpuEngineeringMaterial mat, SceneMeshUniforms u)
    {
        var gl = _gl;
        gl.ActiveTexture(0x84c2);
        if (mat.NormalTexture is { } nt && mat.NormalScale > 0.001f)
        {
            var img = _images.GetOrCreate(nt.ResourceId, nt.Pixels.Length, () => CreateImage(nt));
            gl.BindTexture(0x0de1, img.Texture);
            if (u.NormalScale >= 0) gl.Uniform1f(u.NormalScale, mat.NormalScale);
        }
        else
        {
            gl.BindTexture(0x0de1, _flatNormalTex);
            if (u.NormalScale >= 0) gl.Uniform1f(u.NormalScale, 0f);
        }
        gl.ActiveTexture(0x84c0);
    }

    private void ApplyMaterialState(GpuEngineeringMaterial mat, bool blend, bool reversedZ)
    {
        var gl = _gl;
        if (blend) gl.Enable(0x0be2); else gl.Disable(0x0be2);
        gl.BlendFuncSeparate(1, 0x0303, 1, 0x0303);
        gl.BlendEquationSeparate(0x8006, 0x8006);

        if (mat.DepthTest) gl.Enable(0x0b71); else gl.Disable(0x0b71);
        gl.DepthFunc(reversedZ ? 0x0204u : 0x0201u);
        gl.DepthMask((byte)(blend || !mat.DepthWrite ? 0 : 1));

        if (mat.CullMode == GpuCullMode.None)
        {
            gl.Disable(0x0b44);
        }
        else
        {
            gl.Enable(0x0b44);
            if (gl.CullFace != null) gl.CullFace(mat.CullMode == GpuCullMode.Back ? 0x0405u : 0x0404u);
        }

        if (!gl.IsEs)
            gl.PolygonMode(0x0408, mat.FillMode == GpuFillMode.Wireframe ? 0x1b01u : 0x1b02u);

        if (mat.DepthBias != 0f || mat.DepthBiasSlope != 0f)
        {
            gl.Enable(0x8037);
            if (gl.PolygonOffset != null) gl.PolygonOffset(mat.DepthBiasSlope, mat.DepthBias);
        }
        else
        {
            gl.Disable(0x8037);
        }
    }

    private Geometry CreateGeometry(GpuTriangleBatch batch)
    {
        var gl = _gl; uint vao = 0, vertices = 0, indices = 0;
        try
        {
            gl.GenVertexArrays(1, &vao); gl.GenBuffers(1, &vertices); gl.GenBuffers(1, &indices);
            if (vao == 0 || vertices == 0 || indices == 0) throw new InvalidOperationException("Mesh allocation failed.");
            gl.BindVertexArray(vao); gl.BindBuffer(0x8892, vertices); gl.BindBuffer(0x8893, indices);
            fixed (float* p = batch.Vertices.Span) gl.BufferData(0x8892, batch.Vertices.Length * sizeof(float), p, 0x88e4);
            fixed (uint* p = batch.Indices.Span) gl.BufferData(0x8893, batch.Indices.Length * sizeof(uint), p, 0x88e4);
            int[] sizes = [3, 3, 4, 2], offsets = [0, 12, 24, 40];
            for (var i = 0; i < _attributes.Length; i++)
            {
                gl.EnableVertexAttribArray((uint)_attributes[i]);
                gl.VertexAttribPointer((uint)_attributes[i], sizes[i], 0x1406, 0, BasicMeshShaders.VertexStride, (void*)offsets[i]);
            }
            gl.CheckError(); return new(gl, vao, vertices, indices);
        }
        catch { new Geometry(gl, vao, vertices, indices).Dispose(); throw; }
    }

    private PrimitiveBuffer CreatePrimitiveBuffer(ReadOnlySpan<float> vertices)
    {
        var gl = _gl; uint vao = 0, vbo = 0;
        try
        {
            gl.GenVertexArrays(1, &vao); gl.GenBuffers(1, &vbo);
            if (vao == 0 || vbo == 0) throw new InvalidOperationException("Primitive allocation failed.");
            gl.BindVertexArray(vao); gl.BindBuffer(0x8892, vbo);
            fixed (float* p = vertices) gl.BufferData(0x8892, vertices.Length * sizeof(float), p, 0x88e4);
            if (_lineAttribs[0] >= 0)
            {
                gl.EnableVertexAttribArray((uint)_lineAttribs[0]);
                gl.VertexAttribPointer((uint)_lineAttribs[0], 3, 0x1406, 0, GpuLineDraw.VertexStride, (void*)0);
            }
            if (_lineAttribs[1] >= 0)
            {
                gl.EnableVertexAttribArray((uint)_lineAttribs[1]);
                gl.VertexAttribPointer((uint)_lineAttribs[1], 4, 0x1406, 0, GpuLineDraw.VertexStride, (void*)12);
            }
            gl.CheckError(); return new(gl, vao, vbo);
        }
        catch { new PrimitiveBuffer(gl, vao, vbo).Dispose(); throw; }
    }

    private Image CreateImage(GpuTextureData? image)
    {
        var gl = _gl; uint texture = 0;
        try
        {
            gl.GenTextures(1, &texture);
            if (texture == 0) throw new InvalidOperationException("Mesh texture allocation failed.");
            gl.BindTexture(0x0de1, texture);
            gl.TexParameteri(0x0de1, 0x2801, 0x2601); gl.TexParameteri(0x0de1, 0x2800, 0x2601);
            gl.TexParameteri(0x0de1, 0x2802, 0x812f); gl.TexParameteri(0x0de1, 0x2803, 0x812f);
            if (image is not null)
            { fixed (byte* p = image.Pixels.Span) gl.TexImage2D(0x0de1, 0, 0x8058, image.Width, image.Height, 0, 0x1908, 0x1401, p); }
            else { uint white = uint.MaxValue; gl.TexImage2D(0x0de1, 0, 0x8058, 1, 1, 0, 0x1908, 0x1401, &white); }
            gl.CheckError(); return new(gl, texture);
        }
        catch { if (texture != 0) gl.DeleteTextures(1, &texture); throw; }
    }

    internal void Abandon()
    {
        _meshes.Clear(false); _images.Clear(false); _primitives.Clear(false);
        _program = _linePointProgram = _sceneMeshProgram = _sceneInstancedProgram = _shadowProgram = _shadowInstancedProgram = 0;
        _instancedVao = _instanceVbo = _shadowVao = _shadowFbo = _shadowTex = _flatNormalTex = 0;
        _sceneInitialized = false; _shadowFailed = false;
    }

    internal Action DetachCleanup()
    {
        var meshes = _meshes.DetachResources(); var images = _images.DetachResources(); var primitives = _primitives.DetachResources();
        var program = _program; var lp = _linePointProgram; var sm = _sceneMeshProgram; var si = _sceneInstancedProgram;
        var sh = _shadowProgram; var shi = _shadowInstancedProgram;
        var ivao = _instancedVao; var ivbo = _instanceVbo; var svao = _shadowVao; var sfbo = _shadowFbo; var stex = _shadowTex; var fnt = _flatNormalTex;
        _program = _linePointProgram = _sceneMeshProgram = _sceneInstancedProgram = _shadowProgram = _shadowInstancedProgram = 0;
        _instancedVao = _instanceVbo = _shadowVao = _shadowFbo = _shadowTex = _flatNormalTex = 0;
        _sceneInitialized = false; _shadowFailed = false;
        _meshes.Dispose(); _images.Dispose(); _primitives.Dispose();
        return () =>
        {
            foreach (var mesh in meshes) mesh.Dispose();
            foreach (var image in images) image.Dispose();
            foreach (var prim in primitives) prim.Dispose();
            if (program != 0) _gl.DeleteProgram(program);
            if (lp != 0) _gl.DeleteProgram(lp);
            if (sm != 0) _gl.DeleteProgram(sm);
            if (si != 0) _gl.DeleteProgram(si);
            if (sh != 0) _gl.DeleteProgram(sh);
            if (shi != 0) _gl.DeleteProgram(shi);
            if (ivao != 0) { var v = ivao; _gl.DeleteVertexArrays(1, &v); }
            if (ivbo != 0) { var b = ivbo; _gl.DeleteBuffers(1, &b); }
            if (svao != 0) { var v = svao; _gl.DeleteVertexArrays(1, &v); }
            if (sfbo != 0) { var f = sfbo; _gl.DeleteFramebuffers(1, &f); }
            if (stex != 0) { var t = stex; _gl.DeleteTextures(1, &t); }
            if (fnt != 0) { var t = fnt; _gl.DeleteTextures(1, &t); }
        };
    }

    public void Dispose()
    {
        _meshes.Dispose(); _images.Dispose(); _primitives.Dispose();
        if (_program != 0) _gl.DeleteProgram(_program);
        if (_linePointProgram != 0) _gl.DeleteProgram(_linePointProgram);
        if (_sceneMeshProgram != 0) _gl.DeleteProgram(_sceneMeshProgram);
        if (_sceneInstancedProgram != 0) _gl.DeleteProgram(_sceneInstancedProgram);
        if (_shadowProgram != 0) _gl.DeleteProgram(_shadowProgram);
        if (_shadowInstancedProgram != 0) _gl.DeleteProgram(_shadowInstancedProgram);
        if (_instancedVao != 0) { var v = _instancedVao; _gl.DeleteVertexArrays(1, &v); }
        if (_instanceVbo != 0) { var b = _instanceVbo; _gl.DeleteBuffers(1, &b); }
        if (_shadowVao != 0) { var v = _shadowVao; _gl.DeleteVertexArrays(1, &v); }
        if (_shadowFbo != 0) { var f = _shadowFbo; _gl.DeleteFramebuffers(1, &f); }
        if (_shadowTex != 0) { var t = _shadowTex; _gl.DeleteTextures(1, &t); }
        if (_flatNormalTex != 0) { var t = _flatNormalTex; _gl.DeleteTextures(1, &t); }
        _program = _linePointProgram = _sceneMeshProgram = _sceneInstancedProgram = _shadowProgram = _shadowInstancedProgram = 0;
        _instancedVao = _instanceVbo = _shadowVao = _shadowFbo = _shadowTex = _flatNormalTex = 0;
        _sceneInitialized = false; _shadowFailed = false;
    }
}
