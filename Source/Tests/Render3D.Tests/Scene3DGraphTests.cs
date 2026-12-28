using System.Diagnostics;
using System.Numerics;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class Scene3DGraphTests
{
    [TestMethod]
    public void DoublePrecisionCameraRelativePreservesMillimeterAccuracyAtLargeWorldScale()
    {
        var origin = new Vector3d(100_000.0, 250.0, -75_000.0);
        var partOffset = new Vector3d(0.0025, -0.00125, 0.004);
        var partWorld = Matrix4x4d.CreateTranslation(origin + partOffset);

        var rel = partWorld.ToCameraRelativeMatrix4x4(origin);
        Assert.AreEqual(0.0025f, rel.M41, 1e-6f);
        Assert.AreEqual(-0.00125f, rel.M42, 1e-6f);
        Assert.AreEqual(0.004f, rel.M43, 1e-6f);

        Assert.IsTrue(Matrix4x4d.TryInvert(partWorld, out var inv));
        var roundTrip = partWorld * inv;
        Assert.AreEqual(1.0, roundTrip.M11, 1e-12);
        Assert.AreEqual(0.0, roundTrip.M41, 1e-9);

        var cam = new Camera3D(origin + new Vector3d(0, 0, 5), origin, Vector3.UnitY);
        var vpStd = cam.CameraRelativeViewProjection(16f / 9f, reversedZ: false);
        var vpRev = cam.CameraRelativeViewProjection(16f / 9f, reversedZ: true);

        var nearPoint = new Vector4(0, 0, -cam.NearPlane, 1f);
        var farPoint = new Vector4(0, 0, -cam.FarPlane, 1f);
        var cStdNear = Vector4.Transform(nearPoint, vpStd);
        var cStdFar = Vector4.Transform(farPoint, vpStd);
        var cRevNear = Vector4.Transform(nearPoint, vpRev);
        var cRevFar = Vector4.Transform(farPoint, vpRev);

        Assert.AreEqual(0f, cStdNear.Z / cStdNear.W, 1e-4f);
        Assert.AreEqual(1f, cStdFar.Z / cStdFar.W, 1e-4f);
        Assert.AreEqual(1f, cRevNear.Z / cRevNear.W, 1e-4f);
        Assert.AreEqual(0f, cRevFar.Z / cRevFar.W, 1e-4f);

        Assert.IsTrue(cam.TryProjectToScreen(origin, new Size(800, 600), out var center, out var depth));
        Assert.AreEqual(400.0, center.X, 1e-2);
        Assert.AreEqual(300.0, center.Y, 1e-2);
        Assert.IsTrue(depth > 0 && depth < 1);
        Assert.IsFalse(cam.TryProjectToScreen(origin + new Vector3d(0, 0, 10), new Size(800, 600), out _, out _));
    }

    [TestMethod]
    public void SceneGraphHierarchyTransformsDirtyPropagationAndCycleProtection()
    {
        var graph = new Scene3DGraph(Render3DSceneBudgets.Industrial);
        var baseNode = graph.CreateNode("RobotBase");
        baseNode.Position = new Vector3d(10, 0, 0);

        var arm = graph.CreateNode("Arm1", baseNode);
        arm.Position = new Vector3d(0, 2, 0);
        arm.Rotation = Quaterniond.CreateFromAxisAngle(Vector3d.UnitY, Math.PI * 0.5);

        var wrist = graph.CreateNode("Wrist", arm);
        wrist.Position = new Vector3d(1, 0, 0);

        var initialUpdated = graph.UpdateWorldTransforms();
        Assert.IsTrue(initialUpdated >= 3);
        Assert.AreEqual(0, graph.UpdateWorldTransforms());

        var wristWorld = wrist.WorldMatrix.Translation;
        Assert.AreEqual(10.0, wristWorld.X, 1e-9);
        Assert.AreEqual(2.0, wristWorld.Y, 1e-9);
        Assert.AreEqual(-1.0, wristWorld.Z, 1e-9);
        Assert.AreEqual("Root/RobotBase/Arm1/Wrist", wrist.GetHierarchyPath());

        // Mutating only the leaf recalculates only that leaf.
        wrist.Position = new Vector3d(2, 0, 0);
        Assert.AreEqual(1, graph.UpdateWorldTransforms());
        Assert.AreEqual(-2.0, wrist.WorldMatrix.Translation.Z, 1e-9);

        // Visibility inheritance
        baseNode.IsVisible = false;
        Assert.IsFalse(wrist.IsEffectivelyVisible);
        baseNode.IsVisible = true;
        Assert.IsTrue(wrist.IsEffectivelyVisible);

        // Cycle protection and cross-graph protection
        Assert.ThrowsExactly<InvalidOperationException>(() => graph.Reparent(baseNode, wrist));
        var otherGraph = new Scene3DGraph();
        Assert.ThrowsExactly<InvalidOperationException>(() => otherGraph.CreateNode("Bad", baseNode));

        // Removing parent removes descendants from registry
        Assert.IsTrue(graph.RemoveNode(arm.Id));
        Assert.IsFalse(graph.TryGetNode(arm.Id, out _));
        Assert.IsFalse(graph.TryGetNode(wrist.Id, out _));
        Assert.IsTrue(graph.TryGetNode(baseNode.Id, out _));
    }

    [TestMethod]
    public void IndustrialAssemblyIncrementalDirtyUpdateMeetsPerformanceBudget()
    {
        var graph = new Scene3DGraph(Render3DSceneBudgets.Industrial);
        var nodes = new Scene3DNode[10_000];
        var group = graph.CreateNode("ConveyorLine");
        for (var i = 0; i < nodes.Length; i++)
        {
            var n = graph.CreateNode("Part-" + i, group);
            n.Position = new Vector3d(i * 0.1, 0, 0);
            nodes[i] = n;
        }
        graph.UpdateWorldTransforms();

        var sw = Stopwatch.StartNew();
        for (var frame = 0; frame < 500; frame++)
        {
            nodes[frame % nodes.Length].Position = new Vector3d(frame * 0.01, 1.0, 0);
            var recalculated = graph.UpdateWorldTransforms();
            Assert.AreEqual(1, recalculated);
        }
        sw.Stop();
        Assert.IsTrue(sw.Elapsed < TimeSpan.FromSeconds(2), $"Incremental 10k-node updates took {sw.Elapsed.TotalMilliseconds:F2} ms.");
    }

    [TestMethod]
    public void FrameCompilerAppliesFrustumCullingMultiPassBudgetsAndLegacyFallback()
    {
        var graph = new Scene3DGraph(Render3DSceneBudgets.Industrial);
        graph.AddLight(Light3D.CreateDirectional(new Vector3(0.4f, 0.8f, 0.4f), intensity: 1.5f, castsShadows: true));
        graph.AddClipPlane(ClipPlane3D.FromPointAndNormal(new Vector3d(0, 0, 0), Vector3d.UnitY));

        var visibleOpaque = graph.CreateNode("VisibleCube");
        visibleOpaque.Mesh = Mesh3DContent.CreateCube();
        visibleOpaque.IsSelected = true;

        var visibleTransparent = graph.CreateNode("GlassGuard");
        visibleTransparent.Position = new Vector3d(0.5, 0, 0);
        visibleTransparent.Geometry = Geometry3D.FromBasicMesh(
            Mesh3DContent.CreateCube().Batch.Vertices.Span,
            Mesh3DContent.CreateCube().Batch.Indices.Span);
        visibleTransparent.Material = new Material3D(
            shadingModel: MaterialShadingModel.PbrMetallicRoughness,
            baseColor: new Vector4(0.2f, 0.6f, 1f, 0.5f),
            metallicFactor: 0.1f,
            roughnessFactor: 0.2f,
            alphaMode: MaterialAlphaMode.Blend);

        var behindCamera = graph.CreateNode("BehindCamera");
        behindCamera.Position = new Vector3d(0, 0, 50);
        behindCamera.Mesh = Mesh3DContent.CreateCube();

        var gridNode = graph.CreateNode("FloorGrid");
        gridNode.Lines = LinePrimitive3D.CreateGrid(4, 1f);

        var cloudNode = graph.CreateNode("LidarScan");
        cloudNode.Points = new PointPrimitive3D(
            [new Vector3(0, 0, 0), new Vector3(0.2f, 0.2f, 0)],
            scalars: [0.1f, 0.9f]);

        var instNode = graph.CreateNode("Bolts");
        var instances = new MeshInstance3D[12];
        for (var i = 0; i < instances.Length; i++)
            instances[i] = new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(-2 + i * 0.35, 0, 0)), userId: 1000 + i);
        instNode.InstancedMesh = new InstancedMesh3D(Mesh3DContent.CreateCube(), instances);

        var camera = new Camera3D(new Vector3d(0, 1, 6), Vector3d.Zero, Vector3.UnitY);
        var frame = Scene3DFrameCompiler.Compile(graph, camera, 16f / 9f);

        Assert.AreEqual(1, frame.OpaqueMeshes.Count);
        Assert.AreEqual(1, frame.TransparentMeshes.Count);
        Assert.AreEqual(1, frame.OverlayMeshes.Count);
        Assert.AreEqual(1, frame.Lines.Count);
        Assert.AreEqual(1, frame.Points.Count);
        Assert.AreEqual(1, frame.InstancedMeshes.Count);
        Assert.AreEqual(12, frame.Diagnostics.VisibleInstances);
        Assert.AreEqual(1, frame.Diagnostics.CulledNodes);
        Assert.AreEqual(1, frame.Lights.Count);
        Assert.AreEqual(1, frame.ClipPlanes.Count);

        var legacy = frame.ToLegacyTriangleBatches();
        Assert.AreEqual(14, legacy.Count); // 1 opaque + 1 transparent + 12 instances
        Assert.IsNotNull(frame.Diagnostics.LegacyFallbackWarning);
        Assert.IsTrue(frame.Diagnostics.LegacyFallbackWarning.Contains("lines"));
        Assert.IsTrue(frame.Diagnostics.LegacyFallbackWarning.Contains("points"));
        Assert.IsTrue(frame.Diagnostics.LegacyFallbackWarning.Contains("clip-planes"));

        // Scene3DGraph works directly through Render3DContent.GetBatches for legacy sessions.
        var directBatches = Render3DContent.GetBatches(graph);
        Assert.AreEqual(15, directBatches.Count); // includes behindCamera since unfiltered

        // Exceeding compact batch budget throws explicitly.
        var compact = new Scene3DGraph(new Render3DSceneBudgets(maximumNodes: 32, maximumBatches: 1, maximumInstances: 32, maximumStagingBytes: 1024 * 1024));
        compact.CreateNode("A").Mesh = Mesh3DContent.CreateCube();
        compact.CreateNode("B").Mesh = Mesh3DContent.CreateCube();
        Assert.ThrowsExactly<InvalidOperationException>(() => Scene3DFrameCompiler.Compile(compact, camera, 1f));
    }

    [TestMethod]
    public void NodeLevelPickingSupportsHierarchyInstancesLayersAndSectionClipPlanes()
    {
        var graph = new Scene3DGraph(Render3DSceneBudgets.Industrial);
        var siteOrigin = new Vector3d(50_000.0, 0.0, 0.0);

        var parent = graph.CreateNode("Cell");
        parent.Position = siteOrigin;

        var frontPart = graph.CreateNode("FrontGuard", parent);
        frontPart.Position = new Vector3d(0, 0, 2);
        frontPart.LayerMask = 1u << 1;
        frontPart.Mesh = Mesh3DContent.CreateCube();

        var backPart = graph.CreateNode("CoreSpindle", parent);
        backPart.Position = new Vector3d(0, 0, -2);
        backPart.LayerMask = 1u << 2;
        backPart.Mesh = Mesh3DContent.CreateCube();

        var instNode = graph.CreateNode("Fasteners", parent);
        instNode.InstancedMesh = new InstancedMesh3D(
            Mesh3DContent.CreateCube(),
            [
                new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(3, 0, 0)), userId: 42),
                new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(-3, 0, 0)), userId: 99)
            ]);

        var camera = new Camera3D(siteOrigin + new Vector3d(0, 0, 8), siteOrigin, Vector3.UnitY);
        var centerRay = camera.GetWorldRay(new Point(100, 100), new Size(200, 200));

        // Default picks front guard at +Z=2.
        Assert.IsTrue(ModelGeometry3D.TryPickNode(graph, centerRay, Scene3DPickOptions.Default, out var hitFront));
        Assert.AreEqual(frontPart.Id, hitFront!.NodeId);
        Assert.AreEqual(-1, hitFront.InstanceIndex);
        Assert.AreEqual(50_000.0, hitFront.WorldPosition.X, 1e-3);
        Assert.AreEqual(2.5, hitFront.WorldPosition.Z, 1e-3);

        // Layer mask filtering skips front guard and hits core spindle.
        var layerOptions = new Scene3DPickOptions(layerMask: 1u << 2);
        Assert.IsTrue(ModelGeometry3D.TryPickNode(graph, centerRay, layerOptions, out var hitBack));
        Assert.AreEqual(backPart.Id, hitBack!.NodeId);
        Assert.AreEqual(-1.5, hitBack.WorldPosition.Z, 1e-3);

        // Section clip plane z <= 0 clips the front guard so picking passes through to backPart!
        graph.AddClipPlane(ClipPlane3D.FromPointAndNormal(siteOrigin, new Vector3d(0, 0, -1)));
        Assert.IsTrue(ModelGeometry3D.TryPickNode(graph, centerRay, Scene3DPickOptions.Default, out var hitAfterClip));
        Assert.AreEqual(backPart.Id, hitAfterClip!.NodeId);

        // Instance picking returns exact instance index and user ID.
        graph.ClearClipPlanes();
        var rayToInstance = new Ray3Dd(siteOrigin + new Vector3d(3, 0, 8), new Vector3d(0, 0, -1));
        Assert.IsTrue(ModelGeometry3D.TryPickNode(graph, rayToInstance, Scene3DPickOptions.Default, out var hitInst));
        Assert.AreEqual(instNode.Id, hitInst!.NodeId);
        Assert.AreEqual(0, hitInst.InstanceIndex);
        Assert.AreEqual(42L, hitInst.InstanceUserId);

        // Updating instance in-place tracks dirty range cleanly.
        instNode.InstancedMesh.ClearDirtyRange();
        Assert.IsFalse(instNode.InstancedMesh.HasDirtyRange);
        instNode.InstancedMesh.SetInstance(1, new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(-4, 0, 0)), userId: 99));
        Assert.IsTrue(instNode.InstancedMesh.HasDirtyRange);
        Assert.AreEqual(1, instNode.InstancedMesh.DirtyStart);
        Assert.AreEqual(1, instNode.InstancedMesh.DirtyCount);
    }

    [TestMethod]
    public void VertexLayoutsPrimitivesAndColormapsValidateContracts()
    {
        Assert.AreEqual(48, VertexLayout3D.BasicMesh.Stride);
        Assert.AreEqual(64, VertexLayout3D.PbrMesh.Stride);
        Assert.AreEqual(88, VertexLayout3D.SkinnedPbrMesh.Stride);
        Assert.IsTrue(VertexLayout3D.SkinnedPbrMesh.TryGetAttribute(VertexAttributeSemantic.Joints0, out _));
        Assert.IsTrue(VertexLayout3D.SkinnedPbrMesh.TryGetAttribute(VertexAttributeSemantic.Weights0, out _));

        var axes = LinePrimitive3D.CreateAxes(2f);
        Assert.AreEqual(3, axes.SegmentCount);
        var wire = LinePrimitive3D.CreateBoxWireframe(new Bounds3Dd(Vector3d.Zero, Vector3d.One), Vector4.One);
        Assert.AreEqual(12, wire.SegmentCount);

        var c0 = Material3D.EvaluateColormap(ScalarColormap3D.Viridis, 0f);
        var c1 = Material3D.EvaluateColormap(ScalarColormap3D.Viridis, 1f);
        Assert.IsTrue(c1.Y > c0.Y);

        Assert.ThrowsExactly<ArgumentException>(() => new VertexLayout3D(16, new VertexAttribute3D(VertexAttributeSemantic.Normal, VertexAttributeFormat.Float3, 0)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new Material3D(scalarMin: 5f, scalarMax: 5f));
    }

    [TestMethod]
    public void SessionsReactToSceneGraphMutationsAndUnsubscribeOnDispose()
    {
        var graph = new Scene3DGraph();
        var node = graph.CreateNode("Valve");
        node.Mesh = Mesh3DContent.CreateCube();

        var sessionRequests = 0;
        var session = new TriangleSurfaceSession();
        session.FrameRequested += (_, _) => sessionRequests++;
        session.Content = graph;
        var baseline = sessionRequests;
        node.Position = new Vector3d(1, 2, 3);
        Assert.AreEqual(baseline + 1, sessionRequests);
        session.Dispose();
        node.Position = new Vector3d(4, 5, 6);
        Assert.AreEqual(baseline + 1, sessionRequests);

        var nativeRequests = 0;
        var native = new NativeRender3DRenderer();
        native.FrameRequested += (_, _) => nativeRequests++;
        native.Content = graph;
        var nativeBase = nativeRequests;
        node.Position = new Vector3d(7, 8, 9);
        Assert.AreEqual(nativeBase + 1, nativeRequests);
        native.Dispose();
        node.Position = new Vector3d(10, 11, 12);
        Assert.AreEqual(nativeBase + 1, nativeRequests);
    }
}
