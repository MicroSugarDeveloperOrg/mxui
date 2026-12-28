using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering;

/// <summary>Compact little-endian binary packet for <see cref="GpuScene3DSubmission"/>.
/// Eliminates JSON float formatting and Base64 texture expansion across Wasm/IPC boundaries while
/// keeping strict bounds, budget, and immutability checks.</summary>
public static class GpuScene3DBinaryPacket
{
    public const uint Magic = 0x4433584Du; // "MX3D" in little-endian
    public const uint Version = 2u;

    public static byte[] Serialize(GpuScene3DSubmission submission, bool transparent, int maximumBatches = 16384, long maximumStagingBytes = 256L * 1024 * 1024)
    {
        if (submission is null) throw new ArgumentNullException(nameof(submission));
        submission.Validate(maximumBatches, maximumStagingBytes);

        // Deduplicate geometry & texture blobs within the packet by ResourceId / GeometryId so repeated
        // meshes or instanced prototypes never transmit duplicate vertex/index/pixel payloads.
        var geometries = new Dictionary<long, GpuTriangleBatch>();
        var geometryOrder = new List<GpuTriangleBatch>();
        var textures = new Dictionary<long, GpuTextureData>();
        var textureOrder = new List<GpuTextureData>();

        void RegisterTexture(GpuTextureData? tex)
        {
            if (tex is not null && !textures.ContainsKey(tex.ResourceId))
            {
                textures.Add(tex.ResourceId, tex);
                textureOrder.Add(tex);
            }
        }

        void RegisterBatch(GpuTriangleBatch batch, GpuEngineeringMaterial mat)
        {
            if (!geometries.ContainsKey(batch.GeometryId))
            {
                geometries.Add(batch.GeometryId, batch);
                geometryOrder.Add(batch);
            }
            RegisterTexture(batch.Texture);
            RegisterTexture(mat.NormalTexture);
        }

        for (var i = 0; i < submission.Meshes.Count; i++) RegisterBatch(submission.Meshes[i].Batch, submission.Meshes[i].Material);
        for (var i = 0; i < submission.InstancedMeshes.Count; i++) RegisterBatch(submission.InstancedMeshes[i].Prototype, submission.InstancedMeshes[i].Material);

        using var stream = new MemoryStream(EstimateCapacity(submission, geometryOrder, textureOrder));
        var w = new Writer(stream);

        // Header
        w.WriteU32(Magic);
        w.WriteU32(Version);
        var flags = (transparent ? 1u : 0u) | (submission.ReversedZ ? 2u : 0u) | (submission.HasShadows ? 4u : 0u);
        w.WriteU32(flags);
        w.WriteU32(0u); // reserved

        // Camera & environment
        w.WriteMatrix(submission.ViewProjection);
        w.WriteVec3(submission.CameraPosition);
        w.WriteF32(submission.AmbientIntensity);
        w.WriteVec3(submission.AmbientSkyColor);
        w.WriteF32(0f);
        w.WriteVec3(submission.AmbientGroundColor);
        w.WriteF32(0f);

        // Optional directional shadow map parameters (v2+)
        if (submission.ShadowViewProjection is { } shadowVp)
        {
            w.WriteMatrix(shadowVp);
            w.WriteF32(submission.ShadowBias);
            w.WriteF32(submission.ShadowStrength);
        }

        // Clip planes
        w.WriteU32((uint)submission.ClipPlanes.Count);
        for (var i = 0; i < submission.ClipPlanes.Count; i++)
            w.WriteVec4(submission.ClipPlanes[i]);

        // Lights
        w.WriteU32((uint)submission.Lights.Count);
        for (var i = 0; i < submission.Lights.Count; i++)
        {
            var l = submission.Lights[i];
            w.WriteVec4(l.PositionOrDirection);
            w.WriteVec4(l.ColorIntensity);
            w.WriteVec4(l.SpotDirectionRange);
            w.WriteVec4(l.ConeAndFlags);
        }

        // Geometry table
        w.WriteU32((uint)geometryOrder.Count);
        for (var i = 0; i < geometryOrder.Count; i++)
        {
            var b = geometryOrder[i];
            w.WriteI64(b.GeometryId);
            w.WriteU32((uint)b.Vertices.Length);
            w.WriteU32((uint)b.Indices.Length);
            w.WriteFloats(b.Vertices.Span);
            w.WriteUInts(b.Indices.Span);
        }

        // Texture table
        w.WriteU32((uint)textureOrder.Count);
        for (var i = 0; i < textureOrder.Count; i++)
        {
            var t = textureOrder[i];
            w.WriteI64(t.ResourceId);
            w.WriteU32((uint)t.Width);
            w.WriteU32((uint)t.Height);
            w.WriteBytes(t.Pixels.Span);
        }

        // Mesh draws
        w.WriteU32((uint)submission.Meshes.Count);
        for (var i = 0; i < submission.Meshes.Count; i++)
        {
            var draw = submission.Meshes[i];
            WriteMeshDrawHeader(ref w, draw.Batch, draw.Material, draw.IsOverlay);
        }

        // Instanced draws
        w.WriteU32((uint)submission.InstancedMeshes.Count);
        for (var i = 0; i < submission.InstancedMeshes.Count; i++)
        {
            var inst = submission.InstancedMeshes[i];
            WriteMeshDrawHeader(ref w, inst.Prototype, inst.Material, false);
            var worlds = inst.InstanceWorlds.Span;
            var colors = inst.InstanceColors.Span;
            w.WriteU32((uint)worlds.Length);
            for (var j = 0; j < worlds.Length; j++)
            {
                w.WriteMatrix(worlds[j]);
                w.WriteVec4(colors[j]);
            }
        }

        // Line draws
        w.WriteU32((uint)submission.Lines.Count);
        for (var i = 0; i < submission.Lines.Count; i++)
        {
            var line = submission.Lines[i];
            w.WriteI64(line.ResourceId);
            w.WriteU32((uint)line.Topology);
            w.WriteU32(line.DepthTest ? 1u : 0u);
            w.WriteF32(line.LineWidth);
            w.WriteMatrix(line.World);
            w.WriteU32((uint)line.Vertices.Length);
            w.WriteFloats(line.Vertices.Span);
        }

        // Point draws
        w.WriteU32((uint)submission.Points.Count);
        for (var i = 0; i < submission.Points.Count; i++)
        {
            var pt = submission.Points[i];
            w.WriteI64(pt.ResourceId);
            w.WriteU32(pt.DepthTest ? 1u : 0u);
            w.WriteF32(pt.PointSize);
            w.WriteMatrix(pt.World);
            w.WriteU32((uint)pt.Vertices.Length);
            w.WriteFloats(pt.Vertices.Span);
        }

        return stream.ToArray();
    }

    public static GpuScene3DSubmission Deserialize(ReadOnlySpan<byte> packet, out bool transparent, int maximumBatches = 16384, long maximumStagingBytes = 256L * 1024 * 1024)
    {
        if (packet.Length < 128) throw new InvalidDataException("Scene3D binary packet truncated.");
        var r = new Reader(packet);

        var magic = r.ReadU32();
        if (magic != Magic) throw new InvalidDataException("Invalid Scene3D binary packet magic.");
        var version = r.ReadU32();
        if (version != 1u && version != Version) throw new InvalidDataException($"Unsupported Scene3D binary packet version {version}.");
        var flags = r.ReadU32();
        _ = r.ReadU32();
        transparent = (flags & 1u) != 0;
        var reversedZ = (flags & 2u) != 0;
        var hasShadows = version >= 2u && (flags & 4u) != 0;

        var vp = r.ReadMatrix();
        var camPos = r.ReadVec3();
        var ambientIntensity = r.ReadF32();
        var ambientSky = r.ReadVec3();
        _ = r.ReadF32();
        var ambientGround = r.ReadVec3();
        _ = r.ReadF32();

        Matrix4x4? shadowVp = null;
        var shadowBias = 0.0025f;
        var shadowStrength = 0.65f;
        if (hasShadows)
        {
            shadowVp = r.ReadMatrix();
            shadowBias = r.ReadF32();
            shadowStrength = r.ReadF32();
        }

        var clipCount = r.ReadU32();
        if (clipCount > GpuScene3DSubmission.MaxClipPlanes) throw new InvalidDataException("Clip plane count exceeded.");
        var clips = new Vector4[clipCount];
        for (var i = 0; i < clips.Length; i++) clips[i] = r.ReadVec4();

        var lightCount = r.ReadU32();
        if (lightCount > GpuScene3DSubmission.MaxLights) throw new InvalidDataException("Light count exceeded.");
        var lights = new GpuLightParameters[lightCount];
        for (var i = 0; i < lights.Length; i++)
            lights[i] = new(r.ReadVec4(), r.ReadVec4(), r.ReadVec4(), r.ReadVec4());

        long staging = 0;
        var geoCount = r.ReadU32();
        if (geoCount > maximumBatches) throw new InvalidDataException("Geometry table exceeds batch budget.");
        var geometries = new Dictionary<long, (float[] Vertices, uint[] Indices)>((int)geoCount);
        for (var i = 0; i < geoCount; i++)
        {
            var id = r.ReadI64();
            var vLen = r.ReadU32();
            var iLen = r.ReadU32();
            if (vLen == 0 || vLen % GpuTriangleBatch.VertexFloats != 0 || vLen > 12u * 250000u || iLen == 0 || iLen % 3 != 0 || iLen > 1500000u)
                throw new InvalidDataException("Invalid geometry array lengths.");
            staging = checked(staging + (long)vLen * 4 + (long)iLen * 4);
            if (staging > maximumStagingBytes) throw new InvalidOperationException("Scene3D binary staging budget exceeded.");
            var verts = r.ReadFloats((int)vLen);
            var idxs = r.ReadUInts((int)iLen);
            geometries[id] = (verts, idxs);
        }

        var texCount = r.ReadU32();
        if (texCount > maximumBatches) throw new InvalidDataException("Texture table exceeds batch budget.");
        var textures = new Dictionary<long, GpuTextureData>((int)texCount);
        for (var i = 0; i < texCount; i++)
        {
            var id = r.ReadI64();
            var tw = r.ReadU32();
            var th = r.ReadU32();
            if (tw == 0 || th == 0 || tw > 4096 || th > 4096) throw new InvalidDataException("Invalid texture dimensions.");
            var byteLen = checked((int)(tw * th * 4));
            staging = checked(staging + byteLen);
            if (staging > maximumStagingBytes) throw new InvalidOperationException("Scene3D binary staging budget exceeded.");
            var pixels = r.ReadBytes(byteLen);
            textures[id] = new((int)tw, (int)th, pixels);
        }

        var meshCount = r.ReadU32();
        if (meshCount > maximumBatches) throw new InvalidDataException("Mesh draw count exceeds budget.");
        var meshes = new GpuSceneMeshDraw[meshCount];
        for (var i = 0; i < meshes.Length; i++)
        {
            ReadMeshDrawHeader(ref r, version, geometries, textures, out var batch, out var mat, out var isOverlay);
            meshes[i] = new(batch, mat, isOverlay);
        }

        var instCount = r.ReadU32();
        if (instCount > maximumBatches) throw new InvalidDataException("Instanced draw count exceeds budget.");
        var instanced = new GpuInstancedMeshDraw[instCount];
        for (var i = 0; i < instanced.Length; i++)
        {
            ReadMeshDrawHeader(ref r, version, geometries, textures, out var proto, out var mat, out _);
            var count = r.ReadU32();
            if (count == 0 || count > 200000) throw new InvalidDataException("Invalid instance count.");
            staging = checked(staging + (long)count * 80);
            if (staging > maximumStagingBytes) throw new InvalidOperationException("Scene3D binary staging budget exceeded.");
            var worlds = new Matrix4x4[count];
            var colors = new Vector4[count];
            for (var j = 0; j < count; j++)
            {
                worlds[j] = r.ReadMatrix();
                colors[j] = r.ReadVec4();
            }
            instanced[i] = new(proto, mat, worlds, colors);
        }

        var lineCount = r.ReadU32();
        if (lineCount > maximumBatches) throw new InvalidDataException("Line draw count exceeds budget.");
        var lines = new GpuLineDraw[lineCount];
        for (var i = 0; i < lines.Length; i++)
        {
            var id = r.ReadI64();
            var topo = (GpuPrimitiveTopology)r.ReadU32();
            var depthTest = r.ReadU32() != 0;
            var width = r.ReadF32();
            var world = r.ReadMatrix();
            var vLen = r.ReadU32();
            if (vLen == 0 || vLen % GpuLineDraw.VertexFloats != 0) throw new InvalidDataException("Invalid line vertex count.");
            staging = checked(staging + (long)vLen * 4);
            if (staging > maximumStagingBytes) throw new InvalidOperationException("Scene3D binary staging budget exceeded.");
            var verts = r.ReadFloats((int)vLen);
            lines[i] = new(id, verts, world, topo, width, depthTest);
        }

        var pointCount = r.ReadU32();
        if (pointCount > maximumBatches) throw new InvalidDataException("Point draw count exceeds budget.");
        var points = new GpuPointDraw[pointCount];
        for (var i = 0; i < points.Length; i++)
        {
            var id = r.ReadI64();
            var depthTest = r.ReadU32() != 0;
            var size = r.ReadF32();
            var world = r.ReadMatrix();
            var vLen = r.ReadU32();
            if (vLen == 0 || vLen % GpuPointDraw.VertexFloats != 0) throw new InvalidDataException("Invalid point vertex count.");
            staging = checked(staging + (long)vLen * 4);
            if (staging > maximumStagingBytes) throw new InvalidOperationException("Scene3D binary staging budget exceeded.");
            var verts = r.ReadFloats((int)vLen);
            points[i] = new(id, verts, world, size, depthTest);
        }

        if (r.Remaining != 0) throw new InvalidDataException("Trailing bytes in Scene3D binary packet.");

        var submission = new GpuScene3DSubmission(
            vp, camPos, reversedZ, ambientSky, ambientGround, ambientIntensity,
            clips, lights, meshes, instanced, lines, points,
            shadowVp, shadowBias, shadowStrength);
        submission.Validate(maximumBatches, maximumStagingBytes);
        return submission;
    }

    private static void WriteMeshDrawHeader(ref Writer w, GpuTriangleBatch batch, GpuEngineeringMaterial mat, bool isOverlay)
    {
        w.WriteI64(batch.GeometryId);
        w.WriteI64(batch.Texture?.ResourceId ?? 0L);
        w.WriteMatrix(batch.World);
        w.WriteVec4(batch.Tint);
        w.WriteVec4(batch.Light);
        w.WriteF32(batch.Ambient);
        w.WriteF32(batch.AlphaCutoff);
        w.WriteU32((uint)batch.AlphaMode);

        var matFlags = (uint)mat.ShadingMode
            | ((uint)mat.CullMode << 4)
            | ((uint)mat.FillMode << 8)
            | (mat.DepthTest ? (1u << 12) : 0u)
            | (mat.DepthWrite ? (1u << 13) : 0u)
            | (isOverlay ? (1u << 14) : 0u)
            | (mat.OutlineColor.HasValue ? (1u << 15) : 0u);
        w.WriteU32(matFlags);
        w.WriteF32(mat.Metallic);
        w.WriteF32(mat.Roughness);
        w.WriteF32(mat.OcclusionStrength);
        w.WriteF32(mat.DepthBias);
        w.WriteF32(mat.DepthBiasSlope);
        w.WriteVec3(mat.Emissive);
        w.WriteVec4(mat.OutlineColor ?? Vector4.Zero);
        w.WriteI64(mat.NormalTexture?.ResourceId ?? 0L);
        w.WriteF32(mat.NormalScale);
    }

    private static void ReadMeshDrawHeader(
        ref Reader r,
        uint version,
        Dictionary<long, (float[] Vertices, uint[] Indices)> geometries,
        Dictionary<long, GpuTextureData> textures,
        out GpuTriangleBatch batch,
        out GpuEngineeringMaterial material,
        out bool isOverlay)
    {
        var geoId = r.ReadI64();
        var texId = r.ReadI64();
        if (!geometries.TryGetValue(geoId, out var geo)) throw new InvalidDataException($"Unknown geometry id {geoId}.");
        GpuTextureData? tex = null;
        if (texId != 0 && !textures.TryGetValue(texId, out tex)) throw new InvalidDataException($"Unknown texture id {texId}.");

        var world = r.ReadMatrix();
        var tint = r.ReadVec4();
        var light = r.ReadVec4();
        var ambient = r.ReadF32();
        var alphaCutoff = r.ReadF32();
        var alphaMode = (GpuMeshAlphaMode)r.ReadU32();
        var matFlags = r.ReadU32();
        var metallic = r.ReadF32();
        var roughness = r.ReadF32();
        var occlusion = r.ReadF32();
        var depthBias = r.ReadF32();
        var depthBiasSlope = r.ReadF32();
        var emissive = r.ReadVec3();
        var outline = r.ReadVec4();
        GpuTextureData? normalTex = null;
        var normalScale = 0f;
        if (version >= 2u)
        {
            var normalTexId = r.ReadI64();
            if (normalTexId != 0 && !textures.TryGetValue(normalTexId, out normalTex))
                throw new InvalidDataException($"Unknown normal texture id {normalTexId}.");
            normalScale = r.ReadF32();
        }

        batch = new GpuTriangleBatch(
            geo.Vertices, geo.Indices, world, tint, tex,
            new Vector3(light.X, light.Y, light.Z), light.W, ambient, alphaCutoff, alphaMode);

        var shading = (GpuShadingMode)(matFlags & 0xFu);
        var cull = (GpuCullMode)((matFlags >> 4) & 0xFu);
        var fill = (GpuFillMode)((matFlags >> 8) & 0xFu);
        var depthTest = (matFlags & (1u << 12)) != 0;
        var depthWrite = (matFlags & (1u << 13)) != 0;
        isOverlay = (matFlags & (1u << 14)) != 0;
        var hasOutline = (matFlags & (1u << 15)) != 0;

        material = new GpuEngineeringMaterial(
            shading, cull, fill, metallic, roughness, occlusion, emissive,
            depthBias, depthBiasSlope, depthTest, depthWrite, hasOutline ? outline : (Vector4?)null,
            normalTex, normalScale);
    }

    private static int EstimateCapacity(GpuScene3DSubmission s, List<GpuTriangleBatch> geos, List<GpuTextureData> texs)
    {
        long size = 512 + s.Meshes.Count * 192 + s.InstancedMeshes.Count * 256 + s.Lines.Count * 96 + s.Points.Count * 96;
        for (var i = 0; i < geos.Count; i++) size += (long)(geos[i].Vertices.Length + geos[i].Indices.Length) * 4 + 16;
        for (var i = 0; i < texs.Count; i++) size += texs[i].Pixels.Length + 16;
        for (var i = 0; i < s.Lines.Count; i++) size += (long)s.Lines[i].Vertices.Length * 4;
        for (var i = 0; i < s.Points.Count; i++) size += (long)s.Points[i].Vertices.Length * 4;
        for (var i = 0; i < s.InstancedMeshes.Count; i++) size += (long)s.InstancedMeshes[i].InstanceCount * 80;
        return size > int.MaxValue / 2 ? int.MaxValue / 2 : (int)size;
    }

    private ref struct Writer
    {
        private readonly MemoryStream _stream;
        private readonly byte[] _scratch;

        public Writer(MemoryStream stream)
        {
            _stream = stream;
            _scratch = new byte[64];
        }

        public void WriteU32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_scratch, value);
            _stream.Write(_scratch, 0, 4);
        }

        public void WriteI64(long value)
        {
            BinaryPrimitives.WriteInt64LittleEndian(_scratch, value);
            _stream.Write(_scratch, 0, 8);
        }

        public void WriteF32(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var bits = SingleToInt32Bits(value);
            BinaryPrimitives.WriteInt32LittleEndian(_scratch, bits);
            _stream.Write(_scratch, 0, 4);
        }

        public void WriteVec3(Vector3 v) { WriteF32(v.X); WriteF32(v.Y); WriteF32(v.Z); }
        public void WriteVec4(Vector4 v) { WriteF32(v.X); WriteF32(v.Y); WriteF32(v.Z); WriteF32(v.W); }

        public void WriteMatrix(Matrix4x4 m)
        {
            WriteF32(m.M11); WriteF32(m.M12); WriteF32(m.M13); WriteF32(m.M14);
            WriteF32(m.M21); WriteF32(m.M22); WriteF32(m.M23); WriteF32(m.M24);
            WriteF32(m.M31); WriteF32(m.M32); WriteF32(m.M33); WriteF32(m.M34);
            WriteF32(m.M41); WriteF32(m.M42); WriteF32(m.M43); WriteF32(m.M44);
        }

        public void WriteFloats(ReadOnlySpan<float> values)
        {
            for (var i = 0; i < values.Length; i++) WriteF32(values[i]);
        }

        public void WriteUInts(ReadOnlySpan<uint> values)
        {
            for (var i = 0; i < values.Length; i++) WriteU32(values[i]);
        }

        public void WriteBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length == 0) return;
            var arr = bytes.ToArray();
            _stream.Write(arr, 0, arr.Length);
        }
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _offset;

        public Reader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _offset = 0;
        }

        public int Remaining => _data.Length - _offset;

        private ReadOnlySpan<byte> Take(int count)
        {
            if (count < 0 || _offset + count > _data.Length) throw new InvalidDataException("Scene3D binary packet truncated.");
            var slice = _data.Slice(_offset, count);
            _offset += count;
            return slice;
        }

        public uint ReadU32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
        public long ReadI64() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));
        public float ReadF32()
        {
            var v = Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(Take(4)));
            if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("Scene3D binary packet contains non-finite float.");
            return v;
        }

        public Vector3 ReadVec3() => new(ReadF32(), ReadF32(), ReadF32());
        public Vector4 ReadVec4() => new(ReadF32(), ReadF32(), ReadF32(), ReadF32());

        public Matrix4x4 ReadMatrix() => new(
            ReadF32(), ReadF32(), ReadF32(), ReadF32(),
            ReadF32(), ReadF32(), ReadF32(), ReadF32(),
            ReadF32(), ReadF32(), ReadF32(), ReadF32(),
            ReadF32(), ReadF32(), ReadF32(), ReadF32());

        public float[] ReadFloats(int count)
        {
            var result = new float[count];
            for (var i = 0; i < count; i++) result[i] = ReadF32();
            return result;
        }

        public uint[] ReadUInts(int count)
        {
            var result = new uint[count];
            for (var i = 0; i < count; i++) result[i] = ReadU32();
            return result;
        }

        public byte[] ReadBytes(int count) => Take(count).ToArray();
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct FloatIntUnion
    {
        [FieldOffset(0)] public float F;
        [FieldOffset(0)] public int I;
    }

    private static int SingleToInt32Bits(float value) => new FloatIntUnion { F = value }.I;
    private static float Int32BitsToSingle(int bits) => new FloatIntUnion { I = bits }.F;
}
