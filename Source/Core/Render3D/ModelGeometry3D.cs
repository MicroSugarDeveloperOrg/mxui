using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;
public readonly struct Bounds3D
{
    public Vector3 Minimum { get; }
    public Vector3 Maximum { get; }
    public Vector3 Center => (Minimum + Maximum) * .5f;
    public Vector3 Size => Maximum - Minimum;

    public Bounds3D(Vector3 minimum, Vector3 maximum)
    {
        if (!Valid(minimum) || !Valid(maximum) || minimum.X > maximum.X || minimum.Y > maximum.Y || minimum.Z > maximum.Z)
            throw new ArgumentOutOfRangeException(nameof(minimum));
        Minimum = minimum;
        Maximum = maximum;
    }

    internal static bool Valid(Vector3 v) => !float.IsNaN(v.X) && !float.IsInfinity(v.X) && !float.IsNaN(v.Y) && !float.IsInfinity(v.Y) && !float.IsNaN(v.Z) && !float.IsInfinity(v.Z);
}

/// <summary>Nearest two-sided triangle hit, optionally filtered by the basic material and clip volume.</summary>
public sealed class MeshPickResult(Mesh3DContent mesh, int objectIndex, int triangleIndex, float distance, Vector3 position, Vector3 normal, Vector3 barycentric, Vector2 uv)
{
    public Mesh3DContent Mesh { get; } = mesh;
    public int ObjectIndex { get; } = objectIndex;
    public int TriangleIndex { get; } = triangleIndex;
    public float Distance { get; } = distance;
    public Vector3 Position { get; } = position;
    public Vector3 Normal { get; } = normal;
    public Vector3 Barycentric { get; } = barycentric;
    public Vector2 TextureCoordinate { get; } = uv;
}

public static class ModelGeometry3D
{
    public static bool TryGetBounds(IRender3DContent? content, out Bounds3D bounds)
    {
        bounds = default;
        if (content is Scene3DGraph graph)
        {
            if (!graph.TryGetWorldBounds(out var doubleBounds)) return false;
            bounds = doubleBounds.ToBounds3D();
            return true;
        }
        var batches = Render3DContent.GetBatches(content);
        if (batches.Count == 0)
            return false;
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var b in batches)
        {
            var v = b.Vertices.Span;
            for (var i = 0; i < v.Length; i += 12)
            {
                var p = Vector3.Transform(new(v[i], v[i + 1], v[i + 2]), b.World);
                if (!Bounds3D.Valid(p))
                    throw new InvalidOperationException("Transformed model bounds are not finite.");
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
        }

        bounds = new(min, max);
        return true;
    }

    public static bool TryPick(IRender3DContent? content, Ray3D ray, out MeshPickResult? hit) => TryPick(content, ray, MeshPickOptions.Default, out hit);
    public static bool TryPick(IRender3DContent? content, Ray3D ray, MeshPickOptions options, out MeshPickResult? hit)
    {
        if(options is null)throw new ArgumentNullException(nameof(options));
        MeshPickResult? result = null; hit=null;
        if (!Bounds3D.Valid(ray.Origin) || !Bounds3D.Valid(ray.Direction) || ray.Direction.LengthSquared() < 1e-12f || float.IsInfinity(ray.Direction.LengthSquared()))
            throw new ArgumentOutOfRangeException(nameof(ray));
        var direction = Vector3.Normalize(ray.Direction);
        IReadOnlyList<Mesh3DContent> meshes = content switch
        {
            null => Array.Empty<Mesh3DContent>(),
            Mesh3DContent m => new[]
            {
                m
            },
            Scene3DContent s => s.Meshes,
            Scene3DGraph g => Scene3DFrameCompiler.CompileLegacyUnfiltered(g).Select(b => new Mesh3DContent(b)).ToArray(),
            Cube3DContent c => new[]
            {
                new Mesh3DContent(c.Batches[0])
            },
            _ => throw new NotSupportedException("Engine adapter must supply its picking API.")};
        var closest = options.MaximumDistance;
        for (var objectIndex = 0; objectIndex < meshes.Count; objectIndex++)
        {
            var mesh = meshes[objectIndex];
            var b = mesh.Batch;
            Matrix4x4.Invert(b.World, out var inverse);
            var origin = Vector3.Transform(ray.Origin, inverse);
            var d = Vector3.TransformNormal(direction, inverse);
            var pickedObject=objectIndex;
            MeshBvh.Get(b).Query(origin,d,()=>closest,triangle =>
            {
                var i=triangle*3;var indices=b.Indices.Span;var v=b.Vertices.Span;
                int ia = (int)indices[i] * 12, ib = (int)indices[i + 1] * 12, ic = (int)indices[i + 2] * 12;
                var a = new Vector3(v[ia], v[ia + 1], v[ia + 2]);
                var ab = new Vector3(v[ib], v[ib + 1], v[ib + 2]) - a;
                var ac = new Vector3(v[ic], v[ic + 1], v[ic + 2]) - a;
                var p = Vector3.Cross(d, ac);
                var determinant = Vector3.Dot(ab, p);
                var scale = (double)ab.Length() * ac.Length() * d.Length();
                if (scale == 0 || Math.Abs(determinant) <= scale * 1e-7)
                    return;
                var inv = 1 / determinant;
                var t = origin - a;
                var u = Vector3.Dot(t, p) * inv;
                if (u < 0 || u > 1)
                    return;
                var q = Vector3.Cross(t, ab);
                var w = Vector3.Dot(d, q) * inv;
                if (w < 0 || u + w > 1)
                    return;
                var distance = Vector3.Dot(ac, q) * inv;
                if (distance < 0 || distance > closest || distance == closest && result is not null || float.IsNaN(distance) || float.IsInfinity(distance))
                    return;
                var barycentric = new Vector3(1 - u - w, u, w);
                var position = ray.Origin + direction * distance;
                var n0 = new Vector3(v[ia + 3], v[ia + 4], v[ia + 5]);
                var n1 = new Vector3(v[ib + 3], v[ib + 4], v[ib + 5]);
                var n2 = new Vector3(v[ic + 3], v[ic + 4], v[ic + 5]);
                var normal = n0 * barycentric.X + n1 * barycentric.Y + n2 * barycentric.Z;
                if (normal.LengthSquared() < 1e-12f)
                    normal = Vector3.Cross(ab, ac);
                normal = Vector3.Normalize(Vector3.TransformNormal(normal, b.NormalTransform));
                var uv = new Vector2(v[ia + 10], v[ia + 11]) * barycentric.X + new Vector2(v[ib + 10], v[ib + 11]) * u + new Vector2(v[ic + 10], v[ic + 11]) * w;
                if(!options.Visible(b,barycentric,uv,ia,ib,ic,position))return;
                closest = distance;
                result = new(mesh, pickedObject, i / 3, distance, position, normal, barycentric, uv);
            });
        }

        hit=result; return hit is not null;
    }

    public static bool TryPickNode(Scene3DGraph graph, Ray3D ray, out Scene3DPickResult? hit) =>
        TryPickNode(graph, Ray3Dd.FromRay3D(ray), Scene3DPickOptions.Default, out hit);

    public static bool TryPickNode(Scene3DGraph graph, Ray3D ray, Scene3DPickOptions options, out Scene3DPickResult? hit) =>
        TryPickNode(graph, Ray3Dd.FromRay3D(ray), options, out hit);

    public static bool TryPickNode(Scene3DGraph graph, Ray3Dd ray, Scene3DPickOptions? options, out Scene3DPickResult? hit)
    {
        if (graph is null) throw new ArgumentNullException(nameof(graph));
        options ??= Scene3DPickOptions.Default;
        hit = null;
        if (!ray.Origin.IsFinite || !ray.Direction.IsFinite || ray.Direction.LengthSquared < 1e-24 || double.IsInfinity(ray.Direction.LengthSquared))
            throw new ArgumentOutOfRangeException(nameof(ray));

        graph.UpdateWorldTransforms();
        var direction = Vector3d.Normalize(ray.Direction);
        var meshOptions = options.MeshOptions;
        double closest = meshOptions.MaximumDistance;
        Scene3DPickResult? best = null;

        var clipPlanes = options.RespectClipPlanes ? graph.ClipPlanes : Array.Empty<ClipPlane3D>();
        var stack = new Stack<Scene3DNode>();
        stack.Push(graph.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible) continue;
            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);

            if (!node.IsPickable || (node.LayerMask & options.LayerMask) == 0) continue;
            if (!node.TryGetWorldBounds(out var worldBounds)) continue;
            if (!worldBounds.IntersectsRay(ray.Origin, direction, closest, out _)) continue;

            if (node.Mesh is { } mesh)
            {
                var combinedWorld = Matrix4x4d.FromMatrix4x4(mesh.Batch.World) * node.WorldMatrix;
                PickBatch(node, -1, 0, mesh.Batch, combinedWorld);
            }
            else if (node.Geometry is { } geom && geom.TryCreateBasicMeshArrays(out var v, out var idx))
            {
                var mat = node.Material ?? Material3D.Default;
                var alphaMode = mat.IsTransparent ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque;
                var tint = alphaMode == GpuMeshAlphaMode.Opaque ? new Vector4(mat.BaseColor.X, mat.BaseColor.Y, mat.BaseColor.Z, 1f) : mat.BaseColor;
                var tempBatch = new GpuTriangleBatch(v, idx, Matrix4x4.Identity, tint, mat.BaseColorTexture, mat.LightDirection, mat.LightIntensity, mat.Ambient, mat.AlphaCutoff, alphaMode);
                PickBatch(node, -1, 0, tempBatch, node.WorldMatrix);
            }

            if (node.InstancedMesh is { } inst && inst.Count > 0)
            {
                var protoBatch = inst.PrototypeMesh.Batch;
                var protoLocal = inst.PrototypeGeometry is not null
                    ? inst.PrototypeGeometry.LocalBounds
                    : (TryGetBounds(inst.PrototypeMesh, out var pb) ? Bounds3Dd.FromBounds3D(pb) : new Bounds3Dd(Vector3d.Zero, Vector3d.Zero));
                var span = inst.Instances;
                var protoWorld = Matrix4x4d.FromMatrix4x4(protoBatch.World);
                for (var i = 0; i < span.Length; i++)
                {
                    if (!span[i].Visible) continue;
                    var instWorld = span[i].Transform * node.WorldMatrix;
                    var instBounds = protoLocal.Transform(instWorld);
                    if (!instBounds.IntersectsRay(ray.Origin, direction, closest, out _)) continue;
                    PickBatch(node, i, span[i].UserId, protoBatch, protoWorld * instWorld);
                }
            }
        }

        hit = best;
        return hit is not null;

        void PickBatch(Scene3DNode node, int instanceIndex, long instanceUserId, GpuTriangleBatch b, Matrix4x4d worldMatrix)
        {
            if (!Matrix4x4d.TryInvert(worldMatrix, out var inverse)) return;
            var originD = inverse.TransformPoint(ray.Origin);
            var dirD = inverse.TransformNormal(direction);
            var originF = originD.ToVector3();
            var dirF = dirD.ToVector3();
            var normalMatrix = Matrix4x4d.Transpose(inverse);

            MeshBvh.Get(b).Query(originF, dirF, () => (float)Math.Min(closest, float.MaxValue), triangle =>
            {
                var i = triangle * 3;
                var indices = b.Indices.Span;
                var v = b.Vertices.Span;
                int ia = (int)indices[i] * 12, ib = (int)indices[i + 1] * 12, ic = (int)indices[i + 2] * 12;
                var a = new Vector3d(v[ia], v[ia + 1], v[ia + 2]);
                var ab = new Vector3d(v[ib], v[ib + 1], v[ib + 2]) - a;
                var ac = new Vector3d(v[ic], v[ic + 1], v[ic + 2]) - a;
                var p = Vector3d.Cross(dirD, ac);
                var determinant = Vector3d.Dot(ab, p);
                var scale = ab.Length * ac.Length * dirD.Length;
                if (scale == 0 || Math.Abs(determinant) <= scale * 1e-10) return;
                var inv = 1.0 / determinant;
                var t = originD - a;
                var u = Vector3d.Dot(t, p) * inv;
                if (u < 0 || u > 1) return;
                var q = Vector3d.Cross(t, ab);
                var w = Vector3d.Dot(dirD, q) * inv;
                if (w < 0 || u + w > 1) return;
                var distance = Vector3d.Dot(ac, q) * inv;
                if (distance < 0 || distance > closest || (distance == closest && best is not null) || double.IsNaN(distance) || double.IsInfinity(distance))
                    return;

                var worldPos = ray.Origin + direction * distance;
                for (var c = 0; c < clipPlanes.Count; c++)
                    if (!clipPlanes[c].IsVisible(worldPos)) return;

                var barycentric = new Vector3((float)(1.0 - u - w), (float)u, (float)w);
                var uv = new Vector2(v[ia + 10], v[ia + 11]) * barycentric.X + new Vector2(v[ib + 10], v[ib + 11]) * barycentric.Y + new Vector2(v[ic + 10], v[ic + 11]) * barycentric.Z;
                if (!meshOptions.Visible(b, barycentric, uv, ia, ib, ic, worldPos.ToVector3())) return;

                var n0 = new Vector3d(v[ia + 3], v[ia + 4], v[ia + 5]);
                var n1 = new Vector3d(v[ib + 3], v[ib + 4], v[ib + 5]);
                var n2 = new Vector3d(v[ic + 3], v[ic + 4], v[ic + 5]);
                var localNormal = n0 * barycentric.X + n1 * barycentric.Y + n2 * barycentric.Z;
                if (localNormal.LengthSquared < 1e-20) localNormal = Vector3d.Cross(ab, ac);
                var worldNormalD = normalMatrix.TransformNormal(localNormal);
                var worldNormal = Vector3d.TryNormalize(worldNormalD, out var wn) ? wn.ToVector3() : Vector3.UnitY;

                closest = distance;
                best = new(node, instanceIndex, instanceUserId, triangle, distance, worldPos, worldNormal, barycentric, uv);
            });
        }
    }
}
