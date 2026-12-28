using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;
// Immutable geometry-space BVH. Poses/materials share it; replacement geometry gets
// a fresh ID. Strong cache is bounded to 32 MiB including retained source payload,
// and 32 entries. Oversized trees can be used for a single query without residency.
internal sealed class MeshBvh
{
    private readonly struct Node(Vector3 minimum, Vector3 maximum, int start, int count, int left, int right)
    {
        internal readonly Vector3 Min = minimum, Max = maximum;
        internal readonly int Start = start, Count = count, Left = left, Right = right;
    }

    private readonly Node[] _nodes;
    private readonly int[] _triangles;
    internal readonly ReadOnlyMemory<float> Vertices;
    internal readonly ReadOnlyMemory<uint> Indices;
    private long Bytes => (long)_nodes.Length * 40 + _triangles.Length * 4L + Vertices.Length * 4L + Indices.Length * 4L;

    private static readonly object Gate = new();
    private static readonly Dictionary<long, LinkedListNode<(long Id, MeshBvh Bvh)>> Cache = new();
    private static readonly LinkedList<(long Id, MeshBvh Bvh)> Lru = new();
    private static long _bytes;
    internal static MeshBvh Get(GpuTriangleBatch geometry)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(geometry.GeometryId, out var node))
            {
                Lru.Remove(node);
                Lru.AddLast(node);
                return node.Value.Bvh;
            }

            var tree = new MeshBvh(geometry);
            if (tree.Bytes > 32L * 1024 * 1024)
                return tree;
            while (Cache.Count >= 32 || _bytes + tree.Bytes > 32L * 1024 * 1024)
            {
                var old = Lru.First!;
                Lru.RemoveFirst();
                Cache.Remove(old.Value.Id);
                _bytes -= old.Value.Bvh.Bytes;
            }

            var added = Lru.AddLast((geometry.GeometryId, tree));
            Cache.Add(geometry.GeometryId, added);
            _bytes += tree.Bytes;
            return tree;
        }
    }

    private MeshBvh(GpuTriangleBatch geometry)
    {
        Vertices = geometry.Vertices;
        Indices = geometry.Indices;
        _triangles = Enumerable.Range(0, Indices.Length / 3).ToArray();
        var nodes = new List<Node>();
        var centers = new Vector3[_triangles.Length];
        for (var t = 0; t < centers.Length; t++)
            centers[t] = Position(t, 0) / 3 + Position(t, 1) / 3 + Position(t, 2) / 3;
        Build(0, _triangles.Length);
        _nodes = nodes.ToArray();
        int Build(int start, int count)
        {
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            var cmin = min;
            var cmax = max;
            for (var j = start; j < start + count; j++)
            {
                var t = _triangles[j];
                cmin = Vector3.Min(cmin, centers[t]);
                cmax = Vector3.Max(cmax, centers[t]);
                for (var k = 0; k < 3; k++)
                {
                    var p = Position(t, k);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }

            var index = nodes.Count;
            nodes.Add(default);
            if (count <= 8)
            {
                nodes[index] = new(min, max, start, count, -1, -1);
                return index;
            }

            var extent = cmax - cmin;
            var axis = extent.X >= extent.Y && extent.X >= extent.Z ? 0 : extent.Y >= extent.Z ? 1 : 2;
            Array.Sort(_triangles, start, count, Comparer<int>.Create((a, b) => Component(centers[a], axis).CompareTo(Component(centers[b], axis))));
            var half = count / 2;
            var left = Build(start, half);
            var right = Build(start + half, count - half);
            nodes[index] = new(min, max, 0, 0, left, right);
            return index;
        }
    }

    private Vector3 Position(int t, int corner)
    {
        var i = (int)Indices.Span[t * 3 + corner] * 12;
        var v = Vertices.Span;
        return new(v[i], v[i + 1], v[i + 2]);
    }

    private static float Component(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    internal void Query(Vector3 origin, Vector3 direction, Func<float> closest, Action<int> test)
    {
        Visit(0);
        void Visit(int index)
        {
            var node = _nodes[index];
            if (!Intersects(node.Min, node.Max, origin, direction, closest()))
                return;
            if (node.Count != 0)
            {
                for (var j = node.Start; j < node.Start + node.Count; j++)
                    test(_triangles[j]);
                return;
            }

            Visit(node.Left);
            Visit(node.Right);
        }
    }

    private static bool Intersects(Vector3 min, Vector3 max, Vector3 origin, Vector3 direction, float closest)
    {
        double near = 0, far = closest;
        for (var axis = 0; axis < 3; axis++)
        {
            var o = Component(origin, axis);
            var d = Component(direction, axis);
            var lo = Component(min, axis);
            var hi = Component(max, axis);
            if (d == 0)
            {
                if (o < lo || o > hi)
                    return false;
                continue;
            }

            var a = ((double)lo - o) / d;
            var b = ((double)hi - o) / d;
            if (a > b)
                (a, b) = (b, a);
            near = Math.Max(near, a);
            far = Math.Min(far, b);
            if (near > far)
                return false;
        }

        return true;
    }
}
