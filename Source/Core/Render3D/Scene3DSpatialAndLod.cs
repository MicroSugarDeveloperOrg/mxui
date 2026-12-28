using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Scene-level binary AABB Bounding Volume Hierarchy (BVH) accelerating frustum culling and ray picking
/// across large industrial assemblies (10,000+ nodes) from O(N) down to O(log N).</summary>
public sealed class Scene3DSpatialIndex
{
    private readonly struct BvhNode
    {
        public readonly Bounds3Dd Bounds;
        public readonly int Left;
        public readonly int Right;
        public readonly int EntryStart;
        public readonly int EntryCount;

        public bool IsLeaf => EntryCount > 0;

        public BvhNode(Bounds3Dd bounds, int left, int right, int entryStart, int entryCount)
        {
            Bounds = bounds;
            Left = left;
            Right = right;
            EntryStart = entryStart;
            EntryCount = entryCount;
        }
    }

    private readonly struct Entry(Scene3DNode node, Bounds3Dd bounds)
    {
        public readonly Scene3DNode Node = node;
        public readonly Bounds3Dd Bounds = bounds;
        public readonly Vector3d Center = bounds.Center;
    }

    private BvhNode[] _nodes = Array.Empty<BvhNode>();
    private Entry[] _entries = Array.Empty<Entry>();

    public long BuiltGraphVersion { get; private set; } = -1;
    public int IndexedNodeCount => _entries.Length;
    public int BvhNodeCount => _nodes.Length;
    public bool IsEmpty => _nodes.Length == 0;

    public static Scene3DSpatialIndex Build(Scene3DGraph graph)
    {
        var index = new Scene3DSpatialIndex();
        index.Rebuild(graph);
        return index;
    }

    public void Rebuild(Scene3DGraph graph)
    {
        if (graph is null) throw new ArgumentNullException(nameof(graph));
        graph.UpdateWorldTransforms();

        var list = new List<Entry>();
        var stack = new Stack<Scene3DNode>();
        stack.Push(graph.Root);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            n.EnsureVisibility();
            if (!n.IsEffectivelyVisible) continue;
            for (var i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
            if ((n.Mesh is not null || n.Geometry is not null || n.InstancedMesh is not null || n.Lines is not null || n.Points is not null) &&
                n.TryGetWorldBounds(out var bounds))
            {
                list.Add(new Entry(n, bounds));
            }
        }

        _entries = list.ToArray();
        BuiltGraphVersion = graph.Version;
        if (_entries.Length == 0)
        {
            _nodes = Array.Empty<BvhNode>();
            return;
        }

        var bvh = new List<BvhNode>(_entries.Length * 2);
        BuildRecursive(bvh, 0, _entries.Length);
        _nodes = bvh.ToArray();
    }

    /// <summary>Queries all indexed nodes intersecting <paramref name="frustum"/> (camera-relative).
    /// Returns the number of BVH nodes visited for profiling.</summary>
    public int QueryFrustum(Frustum3D frustum, Vector3d cameraWorldPos, List<Scene3DNode> output, uint layerMask = uint.MaxValue)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        if (_nodes.Length == 0) return 0;

        var visited = 0;
        var stack = new Stack<int>(64);
        stack.Push(0);
        while (stack.Count > 0)
        {
            var idx = stack.Pop();
            visited++;
            var node = _nodes[idx];
            if (!frustum.IntersectsCameraRelative(node.Bounds, cameraWorldPos))
                continue;

            if (node.IsLeaf)
            {
                var end = node.EntryStart + node.EntryCount;
                for (var i = node.EntryStart; i < end; i++)
                {
                    var e = _entries[i];
                    if ((e.Node.LayerMask & layerMask) != 0 &&
                        frustum.IntersectsCameraRelative(e.Bounds, cameraWorldPos))
                        output.Add(e.Node);
                }
            }
            else
            {
                if (node.Right >= 0) stack.Push(node.Right);
                if (node.Left >= 0) stack.Push(node.Left);
            }
        }
        return visited;
    }

    /// <summary>Queries candidate nodes whose world AABB intersects <paramref name="ray"/>.
    /// Returns the number of BVH nodes visited.</summary>
    public int QueryRay(Ray3Dd ray, List<Scene3DNode> candidates, double maxDistance = double.PositiveInfinity, uint layerMask = uint.MaxValue)
    {
        if (candidates is null) throw new ArgumentNullException(nameof(candidates));
        if (_nodes.Length == 0) return 0;

        var visited = 0;
        var stack = new Stack<int>(64);
        stack.Push(0);
        while (stack.Count > 0)
        {
            var idx = stack.Pop();
            visited++;
            var node = _nodes[idx];
            if (!node.Bounds.IntersectsRay(ray.Origin, ray.Direction, maxDistance, out _))
                continue;

            if (node.IsLeaf)
            {
                var end = node.EntryStart + node.EntryCount;
                for (var i = node.EntryStart; i < end; i++)
                {
                    var e = _entries[i];
                    if (e.Node.IsPickable && (e.Node.LayerMask & layerMask) != 0 &&
                        e.Bounds.IntersectsRay(ray.Origin, ray.Direction, maxDistance, out _))
                        candidates.Add(e.Node);
                }
            }
            else
            {
                if (node.Right >= 0) stack.Push(node.Right);
                if (node.Left >= 0) stack.Push(node.Left);
            }
        }
        return visited;
    }

    private int BuildRecursive(List<BvhNode> bvh, int start, int count)
    {
        var bounds = _entries[start].Bounds;
        var cMin = _entries[start].Center;
        var cMax = cMin;
        for (var i = start + 1; i < start + count; i++)
        {
            bounds = bounds.Union(_entries[i].Bounds);
            cMin = Vector3d.Min(cMin, _entries[i].Center);
            cMax = Vector3d.Max(cMax, _entries[i].Center);
        }

        var nodeIndex = bvh.Count;
        bvh.Add(default);

        if (count <= 4)
        {
            bvh[nodeIndex] = new BvhNode(bounds, -1, -1, start, count);
            return nodeIndex;
        }

        var extent = cMax - cMin;
        var axis = extent.X >= extent.Y && extent.X >= extent.Z ? 0 : (extent.Y >= extent.Z ? 1 : 2);
        var splitPos = axis == 0 ? (cMin.X + cMax.X) * 0.5 : (axis == 1 ? (cMin.Y + cMax.Y) * 0.5 : (cMin.Z + cMax.Z) * 0.5);

        var mid = start;
        var end = start + count;
        for (var i = start; i < end; i++)
        {
            var c = axis == 0 ? _entries[i].Center.X : (axis == 1 ? _entries[i].Center.Y : _entries[i].Center.Z);
            if (c < splitPos)
            {
                (_entries[mid], _entries[i]) = (_entries[i], _entries[mid]);
                mid++;
            }
        }

        var leftCount = mid - start;
        if (leftCount == 0 || leftCount == count)
            leftCount = count / 2;

        var leftIdx = BuildRecursive(bvh, start, leftCount);
        var rightIdx = BuildRecursive(bvh, start + leftCount, count - leftCount);
        bvh[nodeIndex] = new BvhNode(bounds, leftIdx, rightIdx, 0, 0);
        return nodeIndex;
    }
}

/// <summary>Multi-level point cloud Level-of-Detail pyramid built by deterministic voxel spatial downsampling.</summary>
public sealed class PointCloudLodSet3D
{
    public IReadOnlyList<PointPrimitive3D> Levels { get; }
    public IReadOnlyList<float> VoxelSizes { get; }

    public PointCloudLodSet3D(IReadOnlyList<PointPrimitive3D> levels, IReadOnlyList<float> voxelSizes)
    {
        if (levels is null || levels.Count == 0) throw new ArgumentException("At least one LOD level is required.", nameof(levels));
        if (voxelSizes is null || voxelSizes.Count != levels.Count) throw new ArgumentException("Voxel size count must match level count.", nameof(voxelSizes));
        Levels = levels;
        VoxelSizes = voxelSizes;
    }

    /// <summary>Selects the finest appropriate LOD level for a given camera distance (level 0 is highest detail).</summary>
    public PointPrimitive3D SelectForDistance(double cameraDistance, double baseSwitchDistance = 5.0)
    {
        if (Levels.Count == 1 || cameraDistance <= baseSwitchDistance) return Levels[0];
        var ratio = cameraDistance / Math.Max(0.1, baseSwitchDistance);
        var level = (int)Math.Floor(Math.Log(ratio, 2.0));
        level = Math.Max(0, Math.Min(Levels.Count - 1, level));
        return Levels[level];
    }
}

/// <summary>Voxel-grid spatial downsampler for dense industrial LiDAR / photogrammetry point clouds.</summary>
public static class PointCloudLodBuilder3D
{
    private readonly struct VoxelKey(int x, int y, int z) : IEquatable<VoxelKey>
    {
        public readonly int X = x, Y = y, Z = z;
        public bool Equals(VoxelKey other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object? obj) => obj is VoxelKey other && Equals(other);
        public override int GetHashCode() => unchecked(((X * 73856093) ^ (Y * 19349663)) ^ (Z * 83492791));
    }

    private struct Accumulator
    {
        public double Px, Py, Pz;
        public double R, G, B, A;
        public double Scalar;
        public int Count;
    }

    /// <summary>Downsamples <paramref name="source"/> by averaging points falling into each cubic cell of size <paramref name="voxelSize"/>.</summary>
    public static PointPrimitive3D BuildVoxelLod(PointPrimitive3D source, float voxelSize, float? overridePointSize = null)
    {
        if (source is null) throw new ArgumentNullException(nameof(source));
        if (float.IsNaN(voxelSize) || float.IsInfinity(voxelSize) || voxelSize <= 0f)
            throw new ArgumentOutOfRangeException(nameof(voxelSize));

        var pos = source.Positions.Span;
        var col = source.Colors.Span;
        var sca = source.Scalars.Span;
        var hasColors = col.Length == source.Count;
        var hasScalars = sca.Length == source.Count;
        var inv = 1.0 / voxelSize;

        var buckets = new Dictionary<VoxelKey, int>(Math.Min(source.Count, 65536));
        var accs = new List<Accumulator>(Math.Min(source.Count, 65536));

        for (var i = 0; i < pos.Length; i++)
        {
            var p = pos[i];
            var key = new VoxelKey((int)Math.Floor(p.X * inv), (int)Math.Floor(p.Y * inv), (int)Math.Floor(p.Z * inv));
            if (!buckets.TryGetValue(key, out var idx))
            {
                idx = accs.Count;
                buckets[key] = idx;
                accs.Add(default);
            }
            var a = accs[idx];
            a.Px += p.X; a.Py += p.Y; a.Pz += p.Z;
            if (hasColors) { a.R += col[i].X; a.G += col[i].Y; a.B += col[i].Z; a.A += col[i].W; }
            if (hasScalars) a.Scalar += sca[i];
            a.Count++;
            accs[idx] = a;
        }

        var count = accs.Count;
        var outPos = new Vector3[count];
        var outCol = hasColors ? new Vector4[count] : Array.Empty<Vector4>();
        var outSca = hasScalars ? new float[count] : Array.Empty<float>();
        for (var i = 0; i < count; i++)
        {
            var a = accs[i];
            var invN = 1.0 / a.Count;
            outPos[i] = new Vector3((float)(a.Px * invN), (float)(a.Py * invN), (float)(a.Pz * invN));
            if (hasColors) outCol[i] = new Vector4((float)(a.R * invN), (float)(a.G * invN), (float)(a.B * invN), (float)(a.A * invN));
            if (hasScalars) outSca[i] = (float)(a.Scalar * invN);
        }

        var ptSize = overridePointSize ?? Math.Min(16f, source.PointSize * 1.25f);
        return new PointPrimitive3D(outPos, outCol, outSca, ptSize);
    }

    public static PointCloudLodSet3D BuildPyramid(PointPrimitive3D fullCloud, params float[] voxelSizes)
    {
        if (fullCloud is null) throw new ArgumentNullException(nameof(fullCloud));
        var levels = new List<PointPrimitive3D>(1 + (voxelSizes?.Length ?? 0)) { fullCloud };
        var sizes = new List<float>(1 + (voxelSizes?.Length ?? 0)) { 0f };
        if (voxelSizes is not null)
        {
            var scale = 1.25f;
            for (var i = 0; i < voxelSizes.Length; i++)
            {
                levels.Add(BuildVoxelLod(fullCloud, voxelSizes[i], Math.Min(16f, fullCloud.PointSize * scale)));
                sizes.Add(voxelSizes[i]);
                scale *= 1.25f;
            }
        }
        return new PointCloudLodSet3D(levels, sizes);
    }
}
