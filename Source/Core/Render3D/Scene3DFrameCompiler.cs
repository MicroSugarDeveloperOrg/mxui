using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

public sealed class Scene3DCompileOptions
{
    public static Scene3DCompileOptions Default { get; } = new();

    public uint LayerMask { get; }
    public bool EnableFrustumCulling { get; }
    public bool CameraRelative { get; }
    public bool ReversedZ { get; }

    public Scene3DCompileOptions(uint layerMask = uint.MaxValue, bool enableFrustumCulling = true, bool cameraRelative = true, bool reversedZ = false)
    {
        LayerMask = layerMask;
        EnableFrustumCulling = enableFrustumCulling;
        CameraRelative = cameraRelative;
        ReversedZ = reversedZ;
    }
}

public sealed class Scene3DCompileDiagnostics
{
    public int NodesVisited { get; internal set; }
    public int CulledNodes { get; internal set; }
    public int VisibleMeshes { get; internal set; }
    public int VisibleInstances { get; internal set; }
    public int VisibleLinePrimitives { get; internal set; }
    public int VisiblePointPrimitives { get; internal set; }
    public long EstimatedStagingBytes { get; internal set; }
    public string? LegacyFallbackWarning { get; set; }
}

public sealed class Scene3DCompiledMesh
{
    public SceneNodeId NodeId { get; }
    public Matrix4x4d WorldMatrix { get; }
    public Matrix4x4 CameraRelativeWorld { get; }
    public Material3D Material { get; }
    public Mesh3DContent? Mesh { get; }
    public Geometry3D? Geometry { get; }
    public Bounds3Dd WorldBounds { get; }
    public bool IsSelected { get; }
    public bool IsHighlighted { get; }
    internal int RenderOrder { get; }

    internal Scene3DCompiledMesh(
        SceneNodeId nodeId, Matrix4x4d worldMatrix, Matrix4x4 cameraRelativeWorld, Material3D material,
        Mesh3DContent? mesh, Geometry3D? geometry, Bounds3Dd worldBounds, bool isSelected, bool isHighlighted,
        int renderOrder = 0)
    {
        NodeId = nodeId;
        WorldMatrix = worldMatrix;
        CameraRelativeWorld = cameraRelativeWorld;
        Material = material;
        Mesh = mesh;
        Geometry = geometry;
        WorldBounds = worldBounds;
        IsSelected = isSelected;
        IsHighlighted = isHighlighted;
        RenderOrder = renderOrder;
    }
}

public sealed class Scene3DCompiledInstancedMesh
{
    public SceneNodeId NodeId { get; }
    public InstancedMesh3D Source { get; }
    public Material3D Material { get; }
    public Matrix4x4d NodeWorldMatrix { get; }
    public IReadOnlyList<int> VisibleInstanceIndices { get; }
    public IReadOnlyList<Matrix4x4> CameraRelativeTransforms { get; }
    public IReadOnlyList<Vector4> InstanceColors { get; }
    internal int RenderOrder { get; }

    internal Scene3DCompiledInstancedMesh(
        SceneNodeId nodeId, InstancedMesh3D source, Material3D material, Matrix4x4d nodeWorldMatrix,
        IReadOnlyList<int> visibleInstanceIndices, IReadOnlyList<Matrix4x4> cameraRelativeTransforms, IReadOnlyList<Vector4> instanceColors,
        int renderOrder = 0)
    {
        NodeId = nodeId;
        Source = source;
        Material = material;
        NodeWorldMatrix = nodeWorldMatrix;
        VisibleInstanceIndices = visibleInstanceIndices;
        CameraRelativeTransforms = cameraRelativeTransforms;
        InstanceColors = instanceColors;
        RenderOrder = renderOrder;
    }
}

public sealed class Scene3DCompiledLines(SceneNodeId nodeId, LinePrimitive3D lines, Matrix4x4d worldMatrix, Matrix4x4 cameraRelativeWorld)
{
    public SceneNodeId NodeId { get; } = nodeId;
    public LinePrimitive3D Lines { get; } = lines;
    public Matrix4x4d WorldMatrix { get; } = worldMatrix;
    public Matrix4x4 CameraRelativeWorld { get; } = cameraRelativeWorld;
}

public sealed class Scene3DCompiledPoints(SceneNodeId nodeId, PointPrimitive3D points, Material3D? material, Matrix4x4d worldMatrix, Matrix4x4 cameraRelativeWorld)
{
    public SceneNodeId NodeId { get; } = nodeId;
    public PointPrimitive3D Points { get; } = points;
    public Material3D? Material { get; } = material;
    public Matrix4x4d WorldMatrix { get; } = worldMatrix;
    public Matrix4x4 CameraRelativeWorld { get; } = cameraRelativeWorld;
}

/// <summary>Compiled multi-pass, camera-relative frame snapshot produced from a Scene3DGraph.</summary>
public sealed class Scene3DCompiledFrame
{
    public Vector3d CameraWorldPosition { get; }
    public Matrix4x4 ViewProjection { get; }
    public bool CameraRelative { get; }
    public bool ReversedZ { get; }
    public IReadOnlyList<Scene3DCompiledMesh> OpaqueMeshes { get; }
    public IReadOnlyList<Scene3DCompiledMesh> TransparentMeshes { get; }
    public IReadOnlyList<Scene3DCompiledMesh> OverlayMeshes { get; }
    public IReadOnlyList<Scene3DCompiledInstancedMesh> InstancedMeshes { get; }
    public IReadOnlyList<Scene3DCompiledLines> Lines { get; }
    public IReadOnlyList<Scene3DCompiledPoints> Points { get; }
    public IReadOnlyList<Light3D> Lights { get; }
    public IReadOnlyList<ClipPlane3D> ClipPlanes { get; }
    public Vector3 AmbientSkyColor { get; }
    public Vector3 AmbientGroundColor { get; }
    public float AmbientIntensity { get; }
    public Scene3DCompileDiagnostics Diagnostics { get; }

    internal Scene3DCompiledFrame(
        Vector3d cameraWorldPosition, Matrix4x4 viewProjection, bool cameraRelative, bool reversedZ,
        IReadOnlyList<Scene3DCompiledMesh> opaque, IReadOnlyList<Scene3DCompiledMesh> transparent,
        IReadOnlyList<Scene3DCompiledMesh> overlay, IReadOnlyList<Scene3DCompiledInstancedMesh> instanced,
        IReadOnlyList<Scene3DCompiledLines> lines, IReadOnlyList<Scene3DCompiledPoints> points,
        IReadOnlyList<Light3D> lights, IReadOnlyList<ClipPlane3D> clipPlanes,
        Vector3 ambientSky, Vector3 ambientGround, float ambientIntensity, Scene3DCompileDiagnostics diagnostics)
    {
        CameraWorldPosition = cameraWorldPosition;
        ViewProjection = viewProjection;
        CameraRelative = cameraRelative;
        ReversedZ = reversedZ;
        OpaqueMeshes = opaque;
        TransparentMeshes = transparent;
        OverlayMeshes = overlay;
        InstancedMeshes = instanced;
        Lines = lines;
        Points = points;
        Lights = lights;
        ClipPlanes = clipPlanes;
        AmbientSkyColor = ambientSky;
        AmbientGroundColor = ambientGround;
        AmbientIntensity = ambientIntensity;
        Diagnostics = diagnostics;
    }

    /// <summary>Converts compiled meshes into legacy BasicMesh GpuTriangleBatches for existing backends.
    /// Reports explicit degradation if Lines, Points, ClipPlanes, or excess instances cannot be represented.</summary>
    public IReadOnlyList<GpuTriangleBatch> ToLegacyTriangleBatches(int maxBatches = 1024, long maxStagingBytes = 32L * 1024 * 1024)
    {
        try
        {
            return ToLegacyTriangleBatchesCore(maxBatches, maxStagingBytes);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    private IReadOnlyList<GpuTriangleBatch> ToLegacyTriangleBatchesCore(int maxBatches, long maxStagingBytes)
    {
        var batches = new List<GpuTriangleBatch>(OpaqueMeshes.Count + TransparentMeshes.Count);
        var degraded = new List<string>();
        long staging = 0;

        if (Lines.Count > 0) degraded.Add($"lines({Lines.Count})");
        if (Points.Count > 0) degraded.Add($"points({Points.Count})");
        if (ClipPlanes.Any(p => p.Enabled)) degraded.Add("clip-planes");

        var primaryDirLight = Lights.FirstOrDefault(l => l.Enabled && l.Kind == LightKind3D.Directional);

        AppendMeshes(OpaqueMeshes);
        AppendMeshes(TransparentMeshes);
        AppendInstanced();

        if (degraded.Count > 0)
            Diagnostics.LegacyFallbackWarning = "Legacy BasicMesh backend omitted/approximated: " + string.Join(", ", degraded);

        return batches;

        void AppendMeshes(IReadOnlyList<Scene3DCompiledMesh> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (batches.Count >= maxBatches) { degraded.Add("batch-cap"); return; }
                var item = list[i];
                var world = CameraRelative ? item.CameraRelativeWorld : item.WorldMatrix.ToMatrix4x4();
                GpuTriangleBatch? batch = null;
                if (item.Mesh is not null)
                {
                    batch = Scene3DSubmissionBuilder.ResolveMeshContentBatch(item.Mesh.Batch, world, item.Material);
                }
                else if (item.Geometry is not null && item.Geometry.TryCreateBasicMeshArrays(out var v, out var idx))
                {
                    var m = item.Material;
                    var alphaMode = m.IsTransparent || m.BaseColor.W < 0.999f ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque;
                    var tint = m.BaseColor;
                    if (alphaMode == GpuMeshAlphaMode.Opaque) tint = new(tint.X, tint.Y, tint.Z, 1f);
                    else tint = new(tint.X, tint.Y, tint.Z, tint.W * m.XRayOpacity);
                    var lightDir = primaryDirLight?.Direction ?? m.LightDirection;
                    var lightInt = primaryDirLight?.Intensity ?? m.LightIntensity;
                    batch = new(v, idx, world, tint, m.BaseColorTexture, lightDir, Math.Min(16f, lightInt), m.Ambient, m.AlphaCutoff, alphaMode);
                }
                if (batch is null) continue;
                var bytes = (long)batch.Vertices.Length * 4 + (long)batch.Indices.Length * 4 + (batch.Texture?.Pixels.Length ?? 0);
                if (staging + bytes > maxStagingBytes) { degraded.Add("staging-cap"); return; }
                staging += bytes;
                batches.Add(batch);
            }
        }

        void AppendInstanced()
        {
            for (var i = 0; i < InstancedMeshes.Count; i++)
            {
                var inst = InstancedMeshes[i];
                var proto = inst.Source.PrototypeMesh.Batch;
                var protoBytes = (long)proto.Vertices.Length * 4 + (long)proto.Indices.Length * 4 + (proto.Texture?.Pixels.Length ?? 0);
                for (var j = 0; j < inst.VisibleInstanceIndices.Count; j++)
                {
                    if (batches.Count >= maxBatches) { degraded.Add("instanced-batch-cap"); return; }
                    if (staging + protoBytes > maxStagingBytes) { degraded.Add("instanced-staging-cap"); return; }
                    var world = CameraRelative ? inst.CameraRelativeTransforms[j] : (inst.Source[inst.VisibleInstanceIndices[j]].Transform * inst.NodeWorldMatrix).ToMatrix4x4();
                    batches.Add(proto.WithWorld(proto.World * world));
                    staging += protoBytes;
                }
            }
        }
    }
}

/// <summary>Compiles a Scene3DGraph into a frustum-culled, camera-relative, budget-checked multi-pass frame.</summary>
public static class Scene3DFrameCompiler
{
    public static Scene3DCompiledFrame Compile(Scene3DGraph graph, Camera3D camera, float aspect, Scene3DCompileOptions? options = null)
    {
        try
        {
            return CompileCore(graph, camera, aspect, options);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    private static Scene3DCompiledFrame CompileCore(Scene3DGraph graph, Camera3D camera, float aspect, Scene3DCompileOptions? options)
    {
        if (graph is null) throw new ArgumentNullException(nameof(graph));
        if (camera is null) throw new ArgumentNullException(nameof(camera));
        options ??= Scene3DCompileOptions.Default;

        graph.UpdateWorldTransforms();
        var camPos = options.CameraRelative ? camera.WorldPosition : Vector3d.Zero;
        var vp = options.CameraRelative
            ? camera.CameraRelativeViewProjection(aspect, options.ReversedZ)
            : camera.ViewProjection(aspect, options.ReversedZ);
        var frustum = Frustum3D.FromViewProjection(vp);

        var opaque = new List<Scene3DCompiledMesh>();
        var transparent = new List<Scene3DCompiledMesh>();
        var overlay = new List<Scene3DCompiledMesh>();
        var instanced = new List<Scene3DCompiledInstancedMesh>();
        var lines = new List<Scene3DCompiledLines>();
        var points = new List<Scene3DCompiledPoints>();
        var diagnostics = new Scene3DCompileDiagnostics();
        var budgets = graph.Budgets;
        var totalBatches = 0;
        var totalInstances = 0;
        long stagingBytes = 0;

        var stack = new Stack<Scene3DNode>();
        stack.Push(graph.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            diagnostics.NodesVisited++;
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible) continue;

            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);

            if ((node.LayerMask & options.LayerMask) == 0 || !node.HasRenderablePayload)
                continue;

            var hasBounds = node.TryGetWorldBounds(out var worldBounds);
            if (options.EnableFrustumCulling && hasBounds && !frustum.IntersectsCameraRelative(worldBounds, camPos))
            {
                diagnostics.CulledNodes++;
                continue;
            }

            var world = node.WorldMatrix;
            var relWorld = options.CameraRelative ? world.ToCameraRelativeMatrix4x4(camPos) : world.ToMatrix4x4();
            var material = node.Material ?? Material3D.Default;

            if (node.Mesh is not null || node.Geometry is not null)
            {
                totalBatches++;
                if (totalBatches > budgets.MaximumBatches)
                    throw new InvalidOperationException($"Scene render batch budget exceeded ({budgets.MaximumBatches}).");
                var bytes = EstimateMeshBytes(node.Mesh, node.Geometry, material);
                stagingBytes = checked(stagingBytes + bytes);
                if (stagingBytes > budgets.MaximumStagingBytes)
                    throw new InvalidOperationException($"Scene staging budget exceeded ({budgets.MaximumStagingBytes} bytes).");

                var item = new Scene3DCompiledMesh(
                    node.Id, world, relWorld, material, node.Mesh, node.Geometry,
                    hasBounds ? worldBounds : new(world.Translation, world.Translation),
                    node.IsSelected, node.IsHighlighted, node.RenderOrder);

                var isTransparent = material.IsTransparent
                    || material.BaseColor.W < 0.999f
                    || (node.Mesh is not null && node.Mesh.Batch.AlphaMode == GpuMeshAlphaMode.Blend);
                if (isTransparent) transparent.Add(item);
                else opaque.Add(item);

                if (node.IsSelected || node.IsHighlighted || material.OutlineColor is not null || material.PolygonMode != PolygonFillMode3D.Fill)
                    overlay.Add(item);

                diagnostics.VisibleMeshes++;
            }

            if (node.InstancedMesh is { } inst && inst.Count > 0)
            {
                totalBatches++;
                if (totalBatches > budgets.MaximumBatches)
                    throw new InvalidOperationException($"Scene render batch budget exceeded ({budgets.MaximumBatches}).");

                var protoBounds = inst.PrototypeGeometry is not null
                    ? inst.PrototypeGeometry.LocalBounds
                    : (ModelGeometry3D.TryGetBounds(inst.PrototypeMesh, out var b) ? Bounds3Dd.FromBounds3D(b) : new Bounds3Dd(Vector3d.Zero, Vector3d.Zero));

                var indices = new List<int>();
                var transforms = new List<Matrix4x4>();
                var colors = new List<Vector4>();
                var span = inst.Instances;
                for (var i = 0; i < span.Length; i++)
                {
                    if (!span[i].Visible) continue;
                    var instWorld = span[i].Transform * world;
                    if (options.EnableFrustumCulling && !frustum.IntersectsCameraRelative(protoBounds.Transform(instWorld), camPos))
                        continue;
                    totalInstances++;
                    if (totalInstances > budgets.MaximumInstances)
                        throw new InvalidOperationException($"Scene instance budget exceeded ({budgets.MaximumInstances}).");
                    indices.Add(i);
                    transforms.Add(options.CameraRelative ? instWorld.ToCameraRelativeMatrix4x4(camPos) : instWorld.ToMatrix4x4());
                    colors.Add(span[i].Color);
                }

                if (indices.Count > 0)
                {
                    var instBytes = EstimateMeshBytes(inst.PrototypeMesh, inst.PrototypeGeometry, inst.Material ?? material) + indices.Count * 80L;
                    stagingBytes = checked(stagingBytes + instBytes);
                    if (stagingBytes > budgets.MaximumStagingBytes)
                        throw new InvalidOperationException($"Scene staging budget exceeded ({budgets.MaximumStagingBytes} bytes).");
                    instanced.Add(new(node.Id, inst, inst.Material ?? material, world, indices, transforms, colors, node.RenderOrder));
                    diagnostics.VisibleInstances += indices.Count;
                }
            }

            if (node.Lines is { } lp)
            {
                totalBatches++;
                if (totalBatches > budgets.MaximumBatches)
                    throw new InvalidOperationException($"Scene render batch budget exceeded ({budgets.MaximumBatches}).");
                stagingBytes = checked(stagingBytes + lp.Positions.Length * 28L);
                if (stagingBytes > budgets.MaximumStagingBytes)
                    throw new InvalidOperationException($"Scene staging budget exceeded ({budgets.MaximumStagingBytes} bytes).");
                lines.Add(new(node.Id, lp, world, relWorld));
                diagnostics.VisibleLinePrimitives++;
            }

            if (node.Points is { } pp)
            {
                totalBatches++;
                if (totalBatches > budgets.MaximumBatches)
                    throw new InvalidOperationException($"Scene render batch budget exceeded ({budgets.MaximumBatches}).");
                stagingBytes = checked(stagingBytes + pp.Count * (12L + (pp.Colors.Length > 0 ? 16L : 0L) + (pp.Scalars.Length > 0 ? 4L : 0L)));
                if (stagingBytes > budgets.MaximumStagingBytes)
                    throw new InvalidOperationException($"Scene staging budget exceeded ({budgets.MaximumStagingBytes} bytes).");
                points.Add(new(node.Id, pp, node.Material, world, relWorld));
                diagnostics.VisiblePointPrimitives++;
            }
        }

        // Sort transparent meshes by explicit RenderOrder ascending, then back-to-front by projected center depth.
        if (transparent.Count > 1)
        {
            var keyed = new (Scene3DCompiledMesh Mesh, float Depth, int Order)[transparent.Count];
            for (var i = 0; i < transparent.Count; i++)
                keyed[i] = (transparent[i], ProjectedDepth(transparent[i].WorldBounds.Center, camPos, vp), i);
            Array.Sort(keyed, (a, b) =>
            {
                var orderCmp = a.Mesh.RenderOrder.CompareTo(b.Mesh.RenderOrder);
                if (orderCmp != 0) return orderCmp;
                var depthCmp = options.ReversedZ ? a.Depth.CompareTo(b.Depth) : b.Depth.CompareTo(a.Depth);
                return depthCmp != 0 ? depthCmp : a.Order.CompareTo(b.Order);
            });
            for (var i = 0; i < keyed.Length; i++)
                transparent[i] = keyed[i].Mesh;
        }

        // Stable-sort instanced batches by RenderOrder ascending only (preserve traversal order on ties; never sort per-instance).
        if (instanced.Count > 1)
        {
            var keyedInst = new (Scene3DCompiledInstancedMesh Batch, int Order)[instanced.Count];
            for (var i = 0; i < instanced.Count; i++)
                keyedInst[i] = (instanced[i], i);
            Array.Sort(keyedInst, static (a, b) =>
            {
                var orderCmp = a.Batch.RenderOrder.CompareTo(b.Batch.RenderOrder);
                return orderCmp != 0 ? orderCmp : a.Order.CompareTo(b.Order);
            });
            for (var i = 0; i < keyedInst.Length; i++)
                instanced[i] = keyedInst[i].Batch;
        }

        diagnostics.EstimatedStagingBytes = stagingBytes;
        return new(
            camPos, vp, options.CameraRelative, options.ReversedZ,
            opaque, transparent, overlay, instanced, lines, points,
            graph.Lights.ToArray(), graph.ClipPlanes.ToArray(),
            graph.AmbientSkyColor, graph.AmbientGroundColor, graph.AmbientIntensity,
            diagnostics);

        static float ProjectedDepth(Vector3d center, Vector3d cameraPos, Matrix4x4 matrix)
        {
            var p = Vector4.Transform(Vector4Factory.Create((center - cameraPos).ToVector3(), 1f), matrix);
            return p.W > 0 ? p.Z / p.W : float.PositiveInfinity;
        }

        static long EstimateMeshBytes(Mesh3DContent? mesh, Geometry3D? geometry, Material3D mat)
        {
            long bytes = 0;
            if (mesh is not null)
                bytes += (long)mesh.Batch.Vertices.Length * 4 + (long)mesh.Batch.Indices.Length * 4 + (mesh.Batch.Texture?.Pixels.Length ?? 0);
            else if (geometry is not null)
                bytes += geometry.ByteSize;
            bytes += mat.BaseColorTexture?.Pixels.Length ?? 0;
            bytes += mat.NormalTexture?.Pixels.Length ?? 0;
            bytes += mat.MetallicRoughnessTexture?.Pixels.Length ?? 0;
            bytes += mat.OcclusionTexture?.Pixels.Length ?? 0;
            bytes += mat.EmissiveTexture?.Pixels.Length ?? 0;
            return bytes;
        }
    }

    /// <summary>Produces legacy world-space GpuTriangleBatches directly from a Scene3DGraph without camera culling.</summary>
    internal static IReadOnlyList<GpuTriangleBatch> CompileLegacyUnfiltered(Scene3DGraph graph)
    {
        try
        {
            return CompileLegacyUnfilteredCore(graph);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    private static IReadOnlyList<GpuTriangleBatch> CompileLegacyUnfilteredCore(Scene3DGraph graph)
    {
        graph.UpdateWorldTransforms();
        var opaqueBatches = new List<GpuTriangleBatch>();
        var transparentBatches = new List<(GpuTriangleBatch Batch, int RenderOrder, int Order)>();
        var instancedBatches = new List<(List<GpuTriangleBatch> Items, int RenderOrder, int Order)>();
        var totalBatches = 0;
        long staging = 0;
        var primaryDirLight = graph.Lights.FirstOrDefault(l => l.Enabled && l.Kind == LightKind3D.Directional);
        var stack = new Stack<Scene3DNode>();
        stack.Push(graph.Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible) continue;
            for (var i = node.Children.Count - 1; i >= 0; i--)
                stack.Push(node.Children[i]);

            var world = node.WorldMatrix.ToMatrix4x4();
            if (node.Mesh is not null)
            {
                var b = Scene3DSubmissionBuilder.ResolveMeshContentBatch(node.Mesh.Batch, world, node.Material ?? Material3D.Default);
                AccountBatch(b);
                if (b.AlphaMode == GpuMeshAlphaMode.Blend) transparentBatches.Add((b, node.RenderOrder, transparentBatches.Count));
                else opaqueBatches.Add(b);
            }
            else if (node.Geometry is not null && node.Geometry.TryCreateBasicMeshArrays(out var v, out var idx))
            {
                var m = node.Material ?? Material3D.Default;
                var alphaMode = m.IsTransparent || m.BaseColor.W < 0.999f ? GpuMeshAlphaMode.Blend : GpuMeshAlphaMode.Opaque;
                var tint = alphaMode == GpuMeshAlphaMode.Opaque ? new Vector4(m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z, 1f) : new Vector4(m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z, m.BaseColor.W * m.XRayOpacity);
                var b = new GpuTriangleBatch(v, idx, world, tint, m.BaseColorTexture, primaryDirLight?.Direction ?? m.LightDirection, Math.Min(16f, primaryDirLight?.Intensity ?? m.LightIntensity), m.Ambient, m.AlphaCutoff, alphaMode);
                AccountBatch(b);
                if (alphaMode == GpuMeshAlphaMode.Blend) transparentBatches.Add((b, node.RenderOrder, transparentBatches.Count));
                else opaqueBatches.Add(b);
            }

            if (node.InstancedMesh is { } inst)
            {
                var proto = inst.PrototypeMesh.Batch;
                var span = inst.Instances;
                List<GpuTriangleBatch>? group = null;
                for (var i = 0; i < span.Length; i++)
                {
                    if (!span[i].Visible) continue;
                    var instWorld = (span[i].Transform * node.WorldMatrix).ToMatrix4x4();
                    var b = proto.WithWorld(proto.World * instWorld);
                    AccountBatch(b);
                    (group ??= new List<GpuTriangleBatch>()).Add(b);
                }
                if (group is not null)
                    instancedBatches.Add((group, node.RenderOrder, instancedBatches.Count));
            }
        }

        if (transparentBatches.Count > 1)
        {
            transparentBatches.Sort(static (a, b) =>
            {
                var cmp = a.RenderOrder.CompareTo(b.RenderOrder);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });
        }

        if (instancedBatches.Count > 1)
        {
            instancedBatches.Sort(static (a, b) =>
            {
                var cmp = a.RenderOrder.CompareTo(b.RenderOrder);
                return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
            });
        }

        var batches = new List<GpuTriangleBatch>(totalBatches);
        batches.AddRange(opaqueBatches);
        for (var i = 0; i < transparentBatches.Count; i++) batches.Add(transparentBatches[i].Batch);
        for (var i = 0; i < instancedBatches.Count; i++) batches.AddRange(instancedBatches[i].Items);
        return batches;

        void AccountBatch(GpuTriangleBatch b)
        {
            if (totalBatches >= graph.Budgets.MaximumBatches)
                throw new InvalidOperationException($"Scene render batch budget exceeded ({graph.Budgets.MaximumBatches}).");
            var bytes = (long)b.Vertices.Length * 4 + (long)b.Indices.Length * 4 + (b.Texture?.Pixels.Length ?? 0);
            staging = checked(staging + bytes);
            if (staging > graph.Budgets.MaximumStagingBytes)
                throw new InvalidOperationException($"Scene staging budget exceeded ({graph.Budgets.MaximumStagingBytes} bytes).");
            totalBatches++;
        }
    }
}

/// <summary>Options controlling node-level scene picking (layer mask, clip planes, material alpha, distance).</summary>
public sealed class Scene3DPickOptions
{
    public static Scene3DPickOptions Default { get; } = new();

    public uint LayerMask { get; }
    public bool RespectClipPlanes { get; }
    public MeshPickOptions MeshOptions { get; }

    public Scene3DPickOptions(uint layerMask = uint.MaxValue, bool respectClipPlanes = true, MeshPickOptions? meshOptions = null)
    {
        LayerMask = layerMask;
        RespectClipPlanes = respectClipPlanes;
        MeshOptions = meshOptions ?? MeshPickOptions.Default;
    }
}

/// <summary>Node-level picking hit including stable node identity, hierarchy path, instance index, and double-precision hit coordinates.</summary>
public sealed class Scene3DPickResult
{
    public SceneNodeId NodeId { get; }
    public Scene3DNode Node { get; }
    public int InstanceIndex { get; }
    public long InstanceUserId { get; }
    public int TriangleIndex { get; }
    public double Distance { get; }
    public Vector3d WorldPosition { get; }
    public Vector3 WorldNormal { get; }
    public Vector3 Barycentric { get; }
    public Vector2 TextureCoordinate { get; }

    internal Scene3DPickResult(
        Scene3DNode node, int instanceIndex, long instanceUserId, int triangleIndex,
        double distance, Vector3d worldPosition, Vector3 worldNormal, Vector3 barycentric, Vector2 uv)
    {
        NodeId = node.Id;
        Node = node;
        InstanceIndex = instanceIndex;
        InstanceUserId = instanceUserId;
        TriangleIndex = triangleIndex;
        Distance = distance;
        WorldPosition = worldPosition;
        WorldNormal = worldNormal;
        Barycentric = barycentric;
        TextureCoordinate = uv;
    }
}
