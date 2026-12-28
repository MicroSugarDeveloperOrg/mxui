using System.Numerics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.ThreeD;

public enum VertexAttributeSemantic
{
    Position,
    Normal,
    Tangent,
    Color,
    TexCoord0,
    TexCoord1,
    Joints0,
    Weights0,
    Scalar
}

public enum VertexAttributeFormat
{
    Float1,
    Float2,
    Float3,
    Float4,
    UInt16x4,
    UInt8x4Normalized
}

public enum PrimitiveTopology3D
{
    TriangleList,
    LineList,
    LineStrip,
    PointList
}

public enum IndexFormat3D
{
    None,
    UInt16,
    UInt32
}

/// <summary>Describes one vertex attribute within an extensible vertex buffer layout.</summary>
public readonly struct VertexAttribute3D : IEquatable<VertexAttribute3D>
{
    public VertexAttributeSemantic Semantic { get; }
    public VertexAttributeFormat Format { get; }
    public int ByteOffset { get; }
    public int StreamIndex { get; }

    public VertexAttribute3D(VertexAttributeSemantic semantic, VertexAttributeFormat format, int byteOffset, int streamIndex = 0)
    {
        if (!Enum.IsDefined(typeof(VertexAttributeSemantic), semantic)) throw new ArgumentOutOfRangeException(nameof(semantic));
        if (!Enum.IsDefined(typeof(VertexAttributeFormat), format)) throw new ArgumentOutOfRangeException(nameof(format));
        if (byteOffset < 0 || streamIndex < 0 || streamIndex > 7) throw new ArgumentOutOfRangeException(nameof(byteOffset));
        Semantic = semantic;
        Format = format;
        ByteOffset = byteOffset;
        StreamIndex = streamIndex;
    }

    public int ByteSize => Format switch
    {
        VertexAttributeFormat.Float1 => 4,
        VertexAttributeFormat.Float2 => 8,
        VertexAttributeFormat.Float3 => 12,
        VertexAttributeFormat.Float4 => 16,
        VertexAttributeFormat.UInt16x4 => 8,
        VertexAttributeFormat.UInt8x4Normalized => 4,
        _ => throw new InvalidOperationException()
    };

    public bool Equals(VertexAttribute3D other) =>
        Semantic == other.Semantic && Format == other.Format && ByteOffset == other.ByteOffset && StreamIndex == other.StreamIndex;
    public override bool Equals(object? obj) => obj is VertexAttribute3D other && Equals(other);
    public override int GetHashCode() => unchecked((((((int)Semantic * 397) ^ (int)Format) * 397) ^ ByteOffset) * 397 ^ StreamIndex);
}

/// <summary>Validated immutable vertex layout supporting BasicMesh, PBR (with Tangent), Skinning (Joints/Weights),
/// CAE scalar fields, and lightweight Line/Point streams.</summary>
public sealed class VertexLayout3D
{
    public int Stride { get; }
    public IReadOnlyList<VertexAttribute3D> Attributes { get; }

    public static VertexLayout3D BasicMesh { get; } = new(48,
        new VertexAttribute3D(VertexAttributeSemantic.Position, VertexAttributeFormat.Float3, 0),
        new VertexAttribute3D(VertexAttributeSemantic.Normal, VertexAttributeFormat.Float3, 12),
        new VertexAttribute3D(VertexAttributeSemantic.Color, VertexAttributeFormat.Float4, 24),
        new VertexAttribute3D(VertexAttributeSemantic.TexCoord0, VertexAttributeFormat.Float2, 40));

    public static VertexLayout3D PbrMesh { get; } = new(64,
        new VertexAttribute3D(VertexAttributeSemantic.Position, VertexAttributeFormat.Float3, 0),
        new VertexAttribute3D(VertexAttributeSemantic.Normal, VertexAttributeFormat.Float3, 12),
        new VertexAttribute3D(VertexAttributeSemantic.Tangent, VertexAttributeFormat.Float4, 24),
        new VertexAttribute3D(VertexAttributeSemantic.Color, VertexAttributeFormat.Float4, 40),
        new VertexAttribute3D(VertexAttributeSemantic.TexCoord0, VertexAttributeFormat.Float2, 56));

    public static VertexLayout3D SkinnedPbrMesh { get; } = new(88,
        new VertexAttribute3D(VertexAttributeSemantic.Position, VertexAttributeFormat.Float3, 0),
        new VertexAttribute3D(VertexAttributeSemantic.Normal, VertexAttributeFormat.Float3, 12),
        new VertexAttribute3D(VertexAttributeSemantic.Tangent, VertexAttributeFormat.Float4, 24),
        new VertexAttribute3D(VertexAttributeSemantic.Color, VertexAttributeFormat.Float4, 40),
        new VertexAttribute3D(VertexAttributeSemantic.TexCoord0, VertexAttributeFormat.Float2, 56),
        new VertexAttribute3D(VertexAttributeSemantic.Joints0, VertexAttributeFormat.UInt16x4, 64),
        new VertexAttribute3D(VertexAttributeSemantic.Weights0, VertexAttributeFormat.Float4, 72));

    public static VertexLayout3D PositionColor { get; } = new(28,
        new VertexAttribute3D(VertexAttributeSemantic.Position, VertexAttributeFormat.Float3, 0),
        new VertexAttribute3D(VertexAttributeSemantic.Color, VertexAttributeFormat.Float4, 12));

    public static VertexLayout3D PositionColorScalar { get; } = new(32,
        new VertexAttribute3D(VertexAttributeSemantic.Position, VertexAttributeFormat.Float3, 0),
        new VertexAttribute3D(VertexAttributeSemantic.Color, VertexAttributeFormat.Float4, 12),
        new VertexAttribute3D(VertexAttributeSemantic.Scalar, VertexAttributeFormat.Float1, 28));

    public VertexLayout3D(int stride, params VertexAttribute3D[] attributes)
    {
        if (stride <= 0 || stride > 256 || stride % 4 != 0)
            throw new ArgumentOutOfRangeException(nameof(stride));
        if (attributes is null || attributes.Length == 0 || attributes.Length > 16)
            throw new ArgumentOutOfRangeException(nameof(attributes));
        var seen = new HashSet<VertexAttributeSemantic>();
        var hasPosition = false;
        foreach (var attr in attributes)
        {
            if (!seen.Add(attr.Semantic))
                throw new ArgumentException("Duplicate vertex semantic: " + attr.Semantic, nameof(attributes));
            if (attr.ByteOffset + attr.ByteSize > stride)
                throw new ArgumentOutOfRangeException(nameof(attributes), "Vertex attribute exceeds stride.");
            if (attr.Semantic == VertexAttributeSemantic.Position)
            {
                if (attr.Format != VertexAttributeFormat.Float3)
                    throw new ArgumentException("Position attribute must be Float3.", nameof(attributes));
                hasPosition = true;
            }
        }
        if (!hasPosition)
            throw new ArgumentException("Vertex layout requires a Position attribute.", nameof(attributes));
        Stride = stride;
        Attributes = Array.AsReadOnly((VertexAttribute3D[])attributes.Clone());
    }

    public bool TryGetAttribute(VertexAttributeSemantic semantic, out VertexAttribute3D attribute)
    {
        for (var i = 0; i < Attributes.Count; i++)
        {
            if (Attributes[i].Semantic == semantic)
            {
                attribute = Attributes[i];
                return true;
            }
        }
        attribute = default;
        return false;
    }
}

/// <summary>Immutable extensible CPU geometry asset with unique residency ID, local bounds,
/// and optional CAD sharp-edge indices for crisp wireframe overlays.</summary>
public sealed class Geometry3D
{
    private static long _nextId;
    public long GeometryId { get; } = System.Threading.Interlocked.Increment(ref _nextId);
    public VertexLayout3D Layout { get; }
    public PrimitiveTopology3D Topology { get; }
    public ReadOnlyMemory<byte> VertexData { get; }
    public IndexFormat3D IndexFormat { get; }
    public ReadOnlyMemory<byte> IndexData { get; }
    public ReadOnlyMemory<uint> EdgeIndices { get; }
    public int VertexCount { get; }
    public int IndexCount { get; }
    public Bounds3Dd LocalBounds { get; }
    public long ByteSize => VertexData.Length + IndexData.Length + EdgeIndices.Length * 4L;

    public Geometry3D(
        VertexLayout3D layout,
        PrimitiveTopology3D topology,
        ReadOnlySpan<byte> vertexData,
        IndexFormat3D indexFormat = IndexFormat3D.None,
        ReadOnlySpan<byte> indexData = default,
        ReadOnlySpan<uint> edgeIndices = default)
    {
        Layout = layout ?? throw new ArgumentNullException(nameof(layout));
        if (!Enum.IsDefined(typeof(PrimitiveTopology3D), topology)) throw new ArgumentOutOfRangeException(nameof(topology));
        if (!Enum.IsDefined(typeof(IndexFormat3D), indexFormat)) throw new ArgumentOutOfRangeException(nameof(indexFormat));
        if (vertexData.Length == 0 || vertexData.Length % layout.Stride != 0)
            throw new ArgumentOutOfRangeException(nameof(vertexData));

        VertexCount = vertexData.Length / layout.Stride;
        if (VertexCount > 2_000_000)
            throw new ArgumentOutOfRangeException(nameof(vertexData), "Geometry exceeds maximum 2,000,000 vertices.");

        if (indexFormat == IndexFormat3D.None)
        {
            if (indexData.Length != 0) throw new ArgumentException("Index data must be empty when IndexFormat is None.", nameof(indexData));
            IndexCount = 0;
        }
        else
        {
            var indexBytes = indexFormat == IndexFormat3D.UInt16 ? 2 : 4;
            if (indexData.Length == 0 || indexData.Length % indexBytes != 0)
                throw new ArgumentOutOfRangeException(nameof(indexData));
            IndexCount = indexData.Length / indexBytes;
            if (IndexCount > 12_000_000)
                throw new ArgumentOutOfRangeException(nameof(indexData), "Geometry exceeds maximum 12,000,000 indices.");
            ValidateTopologyCount(topology, IndexCount);
            if (indexFormat == IndexFormat3D.UInt16)
            {
                var u16 = MemoryMarshal.Cast<byte, ushort>(indexData);
                for (var i = 0; i < u16.Length; i++)
                    if (u16[i] >= VertexCount) throw new ArgumentOutOfRangeException(nameof(indexData));
            }
            else
            {
                var u32 = MemoryMarshal.Cast<byte, uint>(indexData);
                for (var i = 0; i < u32.Length; i++)
                    if (u32[i] >= (uint)VertexCount) throw new ArgumentOutOfRangeException(nameof(indexData));
            }
        }

        if (indexFormat == IndexFormat3D.None)
            ValidateTopologyCount(topology, VertexCount);

        if (edgeIndices.Length % 2 != 0)
            throw new ArgumentOutOfRangeException(nameof(edgeIndices), "Edge indices must be pairs of vertex indices.");
        for (var i = 0; i < edgeIndices.Length; i++)
            if (edgeIndices[i] >= (uint)VertexCount) throw new ArgumentOutOfRangeException(nameof(edgeIndices));

        layout.TryGetAttribute(VertexAttributeSemantic.Position, out var posAttr);
        var min = new Vector3d(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new Vector3d(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (var v = 0; v < VertexCount; v++)
        {
            var offset = v * layout.Stride + posAttr.ByteOffset;
            var pos = MemoryMarshal.Read<Vector3>(vertexData.Slice(offset, 12));
            if (float.IsNaN(pos.X) || float.IsInfinity(pos.X) || float.IsNaN(pos.Y) || float.IsInfinity(pos.Y) || float.IsNaN(pos.Z) || float.IsInfinity(pos.Z))
                throw new ArgumentOutOfRangeException(nameof(vertexData), "Vertex positions must be finite.");
            var pd = new Vector3d(pos.X, pos.Y, pos.Z);
            min = Vector3d.Min(min, pd);
            max = Vector3d.Max(max, pd);
        }

        Topology = topology;
        IndexFormat = indexFormat;
        VertexData = vertexData.ToArray();
        IndexData = indexData.Length == 0 ? ReadOnlyMemory<byte>.Empty : indexData.ToArray();
        EdgeIndices = edgeIndices.Length == 0 ? ReadOnlyMemory<uint>.Empty : edgeIndices.ToArray();
        LocalBounds = new(min, max);
    }

    public static Geometry3D FromBasicMesh(ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices, ReadOnlySpan<uint> edgeIndices = default) =>
        new(VertexLayout3D.BasicMesh, PrimitiveTopology3D.TriangleList,
            MemoryMarshal.AsBytes(vertices), IndexFormat3D.UInt32, MemoryMarshal.AsBytes(indices), edgeIndices);

    /// <summary>Extracts BasicMesh-compatible 48-byte float vertex and uint32 index spans when possible.</summary>
    public bool TryCreateBasicMeshArrays(out float[] vertices, out uint[] indices)
    {
        vertices = Array.Empty<float>();
        indices = Array.Empty<uint>();
        if (Topology != PrimitiveTopology3D.TriangleList) return false;
        if (VertexCount > 250_000) return false;

        if (ReferenceEquals(Layout, VertexLayout3D.BasicMesh) && IndexFormat == IndexFormat3D.UInt32)
        {
            if (IndexCount > 1_500_000) return false;
            vertices = MemoryMarshal.Cast<byte, float>(VertexData.Span).ToArray();
            indices = MemoryMarshal.Cast<byte, uint>(IndexData.Span).ToArray();
            return true;
        }

        var idxCount = IndexFormat == IndexFormat3D.None ? VertexCount : IndexCount;
        if (idxCount == 0 || idxCount % 3 != 0 || idxCount > 1_500_000) return false;

        Layout.TryGetAttribute(VertexAttributeSemantic.Position, out var posAttr);
        var hasNormal = Layout.TryGetAttribute(VertexAttributeSemantic.Normal, out var normAttr) && normAttr.Format == VertexAttributeFormat.Float3;
        var hasColor = Layout.TryGetAttribute(VertexAttributeSemantic.Color, out var colorAttr) && colorAttr.Format == VertexAttributeFormat.Float4;
        var hasUv = Layout.TryGetAttribute(VertexAttributeSemantic.TexCoord0, out var uvAttr) && uvAttr.Format == VertexAttributeFormat.Float2;

        var vOut = new float[VertexCount * 12];
        var vSpan = VertexData.Span;
        for (var i = 0; i < VertexCount; i++)
        {
            var srcBase = i * Layout.Stride;
            var dst = i * 12;
            var p = MemoryMarshal.Read<Vector3>(vSpan.Slice(srcBase + posAttr.ByteOffset, 12));
            var n = hasNormal ? MemoryMarshal.Read<Vector3>(vSpan.Slice(srcBase + normAttr.ByteOffset, 12)) : Vector3.UnitY;
            var c = hasColor ? MemoryMarshal.Read<Vector4>(vSpan.Slice(srcBase + colorAttr.ByteOffset, 16)) : Vector4.One;
            var uv = hasUv ? MemoryMarshal.Read<Vector2>(vSpan.Slice(srcBase + uvAttr.ByteOffset, 8)) : Vector2.Zero;
            vOut[dst] = p.X; vOut[dst + 1] = p.Y; vOut[dst + 2] = p.Z;
            vOut[dst + 3] = n.X; vOut[dst + 4] = n.Y; vOut[dst + 5] = n.Z;
            vOut[dst + 6] = c.X; vOut[dst + 7] = c.Y; vOut[dst + 8] = c.Z; vOut[dst + 9] = c.W;
            vOut[dst + 10] = uv.X; vOut[dst + 11] = uv.Y;
        }

        var iOut = new uint[idxCount];
        if (IndexFormat == IndexFormat3D.None)
        {
            for (var i = 0; i < idxCount; i++) iOut[i] = (uint)i;
        }
        else if (IndexFormat == IndexFormat3D.UInt16)
        {
            var src = MemoryMarshal.Cast<byte, ushort>(IndexData.Span);
            for (var i = 0; i < idxCount; i++) iOut[i] = src[i];
        }
        else
        {
            MemoryMarshal.Cast<byte, uint>(IndexData.Span).CopyTo(iOut);
        }

        vertices = vOut;
        indices = iOut;
        return true;
    }

    private static void ValidateTopologyCount(PrimitiveTopology3D topology, int count)
    {
        var valid = topology switch
        {
            PrimitiveTopology3D.TriangleList => count >= 3 && count % 3 == 0,
            PrimitiveTopology3D.LineList => count >= 2 && count % 2 == 0,
            PrimitiveTopology3D.LineStrip => count >= 2,
            PrimitiveTopology3D.PointList => count >= 1,
            _ => false
        };
        if (!valid)
            throw new ArgumentOutOfRangeException(nameof(count), $"Vertex/index count {count} is invalid for topology {topology}.");
    }
}

/// <summary>Immutable line list or polyline primitive for CAD edges, grids, axes, trajectories, and callouts.</summary>
public sealed class LinePrimitive3D
{
    private static long _nextId;
    public long ResourceId { get; } = System.Threading.Interlocked.Increment(ref _nextId);
    public bool IsStrip { get; }
    public float LineWidth { get; }
    public float DepthBias { get; }
    public ReadOnlyMemory<Vector3> Positions { get; }
    public ReadOnlyMemory<Vector4> Colors { get; }
    public Bounds3Dd LocalBounds { get; }
    public int SegmentCount => IsStrip ? Math.Max(0, Positions.Length - 1) : Positions.Length / 2;

    public LinePrimitive3D(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector4> colors, bool isStrip = false, float lineWidth = 1f, float depthBias = 0f)
    {
        if (positions.Length < 2 || (!isStrip && positions.Length % 2 != 0) || positions.Length > 2_000_000)
            throw new ArgumentOutOfRangeException(nameof(positions));
        if (colors.Length != positions.Length)
            throw new ArgumentException("Color count must match position count.", nameof(colors));
        if (float.IsNaN(lineWidth) || float.IsInfinity(lineWidth) || lineWidth <= 0 || lineWidth > 64)
            throw new ArgumentOutOfRangeException(nameof(lineWidth));
        if (float.IsNaN(depthBias) || float.IsInfinity(depthBias))
            throw new ArgumentOutOfRangeException(nameof(depthBias));

        var min = new Vector3d(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new Vector3d(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (var i = 0; i < positions.Length; i++)
        {
            var p = positions[i];
            if (!Bounds3D.Valid(p)) throw new ArgumentOutOfRangeException(nameof(positions));
            var c = colors[i];
            if (float.IsNaN(c.X) || float.IsNaN(c.Y) || float.IsNaN(c.Z) || float.IsNaN(c.W) ||
                c.X < 0 || c.X > 1 || c.Y < 0 || c.Y > 1 || c.Z < 0 || c.Z > 1 || c.W < 0 || c.W > 1)
                throw new ArgumentOutOfRangeException(nameof(colors));
            var pd = new Vector3d(p.X, p.Y, p.Z);
            min = Vector3d.Min(min, pd);
            max = Vector3d.Max(max, pd);
        }

        IsStrip = isStrip;
        LineWidth = lineWidth;
        DepthBias = depthBias;
        Positions = positions.ToArray();
        Colors = colors.ToArray();
        LocalBounds = new(min, max);
    }

    public static LinePrimitive3D CreateUniform(ReadOnlySpan<Vector3> positions, Vector4 color, bool isStrip = false, float lineWidth = 1f, float depthBias = 0f)
    {
        var colors = new Vector4[positions.Length];
        for (var i = 0; i < colors.Length; i++) colors[i] = color;
        return new(positions, colors, isStrip, lineWidth, depthBias);
    }

    public static LinePrimitive3D CreateGrid(int halfLineCount, float spacing, Vector4? majorColor = null, Vector4? minorColor = null, int majorEvery = 5)
    {
        if (halfLineCount < 1 || halfLineCount > 500) throw new ArgumentOutOfRangeException(nameof(halfLineCount));
        if (float.IsNaN(spacing) || float.IsInfinity(spacing) || spacing <= 0) throw new ArgumentOutOfRangeException(nameof(spacing));
        if (majorEvery < 1) throw new ArgumentOutOfRangeException(nameof(majorEvery));
        var major = majorColor ?? new Vector4(0.42f, 0.46f, 0.52f, 1f);
        var minor = minorColor ?? new Vector4(0.24f, 0.27f, 0.31f, 1f);
        var count = (halfLineCount * 2 + 1) * 4;
        var pos = new Vector3[count];
        var col = new Vector4[count];
        var extent = halfLineCount * spacing;
        var k = 0;
        for (var i = -halfLineCount; i <= halfLineCount; i++)
        {
            var coord = i * spacing;
            var c = i % majorEvery == 0 ? major : minor;
            pos[k] = new(coord, 0, -extent); col[k++] = c;
            pos[k] = new(coord, 0, extent); col[k++] = c;
            pos[k] = new(-extent, 0, coord); col[k++] = c;
            pos[k] = new(extent, 0, coord); col[k++] = c;
        }
        return new(pos, col, isStrip: false, lineWidth: 1f);
    }

    public static LinePrimitive3D CreateAxes(float length = 1f, float lineWidth = 2f)
    {
        if (float.IsNaN(length) || float.IsInfinity(length) || length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
        Vector3[] pos = [Vector3.Zero, new(length, 0, 0), Vector3.Zero, new(0, length, 0), Vector3.Zero, new(0, 0, length)];
        Vector4[] col = [new(0.95f, 0.22f, 0.22f, 1), new(0.95f, 0.22f, 0.22f, 1), new(0.22f, 0.85f, 0.32f, 1), new(0.22f, 0.85f, 0.32f, 1), new(0.22f, 0.52f, 0.98f, 1), new(0.22f, 0.52f, 0.98f, 1)];
        return new(pos, col, isStrip: false, lineWidth: lineWidth);
    }

    public static LinePrimitive3D CreateBoxWireframe(Bounds3Dd bounds, Vector4 color, float lineWidth = 1f)
    {
        var min = bounds.Minimum.ToVector3();
        var max = bounds.Maximum.ToVector3();
        Vector3 p000 = new(min.X, min.Y, min.Z), p100 = new(max.X, min.Y, min.Z), p110 = new(max.X, max.Y, min.Z), p010 = new(min.X, max.Y, min.Z);
        Vector3 p001 = new(min.X, min.Y, max.Z), p101 = new(max.X, min.Y, max.Z), p111 = new(max.X, max.Y, max.Z), p011 = new(min.X, max.Y, max.Z);
        Vector3[] pos =
        [
            p000, p100, p100, p110, p110, p010, p010, p000,
            p001, p101, p101, p111, p111, p011, p011, p001,
            p000, p001, p100, p101, p110, p111, p010, p011
        ];
        return CreateUniform(pos, color, isStrip: false, lineWidth: lineWidth);
    }
}

/// <summary>Immutable point cloud primitive with optional per-point RGBA color and CAE scalar attributes.</summary>
public sealed class PointPrimitive3D
{
    private static long _nextId;
    public long ResourceId { get; } = System.Threading.Interlocked.Increment(ref _nextId);
    public float PointSize { get; }
    public ReadOnlyMemory<Vector3> Positions { get; }
    public ReadOnlyMemory<Vector4> Colors { get; }
    public ReadOnlyMemory<float> Scalars { get; }
    public Bounds3Dd LocalBounds { get; }
    public int Count => Positions.Length;

    public PointPrimitive3D(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector4> colors = default, ReadOnlySpan<float> scalars = default, float pointSize = 3f)
    {
        if (positions.Length == 0 || positions.Length > 4_000_000)
            throw new ArgumentOutOfRangeException(nameof(positions));
        if (colors.Length != 0 && colors.Length != positions.Length)
            throw new ArgumentException("Colors length must be empty or match positions.", nameof(colors));
        if (scalars.Length != 0 && scalars.Length != positions.Length)
            throw new ArgumentException("Scalars length must be empty or match positions.", nameof(scalars));
        if (float.IsNaN(pointSize) || float.IsInfinity(pointSize) || pointSize <= 0 || pointSize > 64)
            throw new ArgumentOutOfRangeException(nameof(pointSize));

        var min = new Vector3d(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        var max = new Vector3d(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        for (var i = 0; i < positions.Length; i++)
        {
            var p = positions[i];
            if (!Bounds3D.Valid(p)) throw new ArgumentOutOfRangeException(nameof(positions));
            var pd = new Vector3d(p.X, p.Y, p.Z);
            min = Vector3d.Min(min, pd);
            max = Vector3d.Max(max, pd);
        }
        for (var i = 0; i < scalars.Length; i++)
            if (float.IsNaN(scalars[i]) || float.IsInfinity(scalars[i])) throw new ArgumentOutOfRangeException(nameof(scalars));

        PointSize = pointSize;
        Positions = positions.ToArray();
        Colors = colors.Length == 0 ? ReadOnlyMemory<Vector4>.Empty : colors.ToArray();
        Scalars = scalars.Length == 0 ? ReadOnlyMemory<float>.Empty : scalars.ToArray();
        LocalBounds = new(min, max);
    }
}

/// <summary>Per-instance transform, tint/status color, user identity, and visibility flag.</summary>
public readonly struct MeshInstance3D
{
    public Matrix4x4d Transform { get; }
    public Vector4 Color { get; }
    public long UserId { get; }
    public bool Visible { get; }

    public MeshInstance3D(Matrix4x4d transform, Vector4? color = null, long userId = 0, bool visible = true)
    {
        if (!transform.IsAffine || !Matrix4x4d.TryInvert(transform, out _))
            throw new ArgumentOutOfRangeException(nameof(transform), "Instance transform must be a finite invertible affine matrix.");
        var c = color ?? Vector4.One;
        if (float.IsNaN(c.X) || float.IsNaN(c.Y) || float.IsNaN(c.Z) || float.IsNaN(c.W) ||
            c.X < 0 || c.X > 1 || c.Y < 0 || c.Y > 1 || c.Z < 0 || c.Z > 1 || c.W < 0 || c.W > 1)
            throw new ArgumentOutOfRangeException(nameof(color));
        Transform = transform;
        Color = c;
        UserId = userId;
        Visible = visible;
    }
}

/// <summary>Instanced mesh attachment for large repetitive industrial parts (bolts, pallets, rollers)
/// and game assets (foliage, crowds). Tracks dirty ranges for incremental GPU buffer uploads.</summary>
public sealed class InstancedMesh3D
{
    private MeshInstance3D[] _instances;
    private Bounds3Dd? _cachedLocalBounds;
    private int _dirtyStart = int.MaxValue;
    private int _dirtyEnd = -1;

    public Mesh3DContent PrototypeMesh { get; }
    public Geometry3D? PrototypeGeometry { get; }
    public Material3D? Material { get; set; }
    public long Version { get; private set; } = 1;
    public int Count => _instances.Length;
    public ReadOnlySpan<MeshInstance3D> Instances => _instances;
    public bool HasDirtyRange => _dirtyEnd >= _dirtyStart;
    public int DirtyStart => HasDirtyRange ? _dirtyStart : 0;
    public int DirtyCount => HasDirtyRange ? _dirtyEnd - _dirtyStart + 1 : 0;

    public InstancedMesh3D(Mesh3DContent prototypeMesh, ReadOnlySpan<MeshInstance3D> instances, Material3D? material = null)
    {
        PrototypeMesh = prototypeMesh ?? throw new ArgumentNullException(nameof(prototypeMesh));
        Material = material;
        if (instances.Length > 262_144) throw new ArgumentOutOfRangeException(nameof(instances));
        _instances = instances.ToArray();
        if (_instances.Length > 0) { _dirtyStart = 0; _dirtyEnd = _instances.Length - 1; }
    }

    public InstancedMesh3D(Geometry3D prototypeGeometry, Material3D material, ReadOnlySpan<MeshInstance3D> instances)
    {
        PrototypeGeometry = prototypeGeometry ?? throw new ArgumentNullException(nameof(prototypeGeometry));
        Material = material ?? throw new ArgumentNullException(nameof(material));
        if (!prototypeGeometry.TryCreateBasicMeshArrays(out var verts, out var idx))
            throw new NotSupportedException("Instanced prototype geometry must have TriangleList topology within basic mesh limits for fallback compatibility.");
        PrototypeMesh = new(verts, idx, color: material.BaseColor, texture: material.BaseColorTexture,
            lightDirection: material.LightDirection, lightIntensity: material.LightIntensity, ambient: material.Ambient,
            alphaCutoff: material.AlphaCutoff, alphaMode: material.AlphaMode == MaterialAlphaMode.Blend ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque);
        if (instances.Length > 262_144) throw new ArgumentOutOfRangeException(nameof(instances));
        _instances = instances.ToArray();
        if (_instances.Length > 0) { _dirtyStart = 0; _dirtyEnd = _instances.Length - 1; }
    }

    public MeshInstance3D this[int index] => _instances[index];

    /// <summary>Updates a single instance in-place with zero array reallocation.</summary>
    public void SetInstance(int index, MeshInstance3D instance)
    {
        if ((uint)index >= (uint)_instances.Length) throw new ArgumentOutOfRangeException(nameof(index));
        _instances[index] = instance;
        if (index < _dirtyStart) _dirtyStart = index;
        if (index > _dirtyEnd) _dirtyEnd = index;
        _cachedLocalBounds = null;
        Version++;
    }

    public void ReplaceInstances(ReadOnlySpan<MeshInstance3D> instances)
    {
        if (instances.Length > 262_144) throw new ArgumentOutOfRangeException(nameof(instances));
        _instances = instances.ToArray();
        _dirtyStart = _instances.Length > 0 ? 0 : int.MaxValue;
        _dirtyEnd = _instances.Length - 1;
        _cachedLocalBounds = null;
        Version++;
    }

    public void ClearDirtyRange()
    {
        _dirtyStart = int.MaxValue;
        _dirtyEnd = -1;
    }

    public bool TryGetLocalBounds(out Bounds3Dd bounds)
    {
        if (_cachedLocalBounds is { } cached)
        {
            bounds = cached;
            return true;
        }
        bounds = default;
        if (_instances.Length == 0) return false;
        Bounds3Dd protoBounds;
        if (PrototypeGeometry is not null)
        {
            protoBounds = PrototypeGeometry.LocalBounds;
        }
        else if (ModelGeometry3D.TryGetBounds(PrototypeMesh, out var b3))
        {
            protoBounds = Bounds3Dd.FromBounds3D(b3);
        }
        else return false;

        var any = false;
        Bounds3Dd acc = default;
        for (var i = 0; i < _instances.Length; i++)
        {
            if (!_instances[i].Visible) continue;
            var transformed = protoBounds.Transform(_instances[i].Transform);
            acc = any ? acc.Union(transformed) : transformed;
            any = true;
        }
        if (!any) return false;
        _cachedLocalBounds = acc;
        bounds = acc;
        return true;
    }
}
