using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class Scene3DRenderingPipelineTests
{
    private static Scene3DGraph CreateIndustrialTestGraph(out Scene3DNode selectedNode, out Scene3DNode pointNode)
    {
        var graph = new Scene3DGraph(Render3DSceneBudgets.Industrial)
        {
            AmbientSkyColor = new Vector3(0.8f, 0.88f, 1f),
            AmbientGroundColor = new Vector3(0.2f, 0.22f, 0.26f),
            AmbientIntensity = 0.4f
        };

        graph.AddLight(Light3D.CreateDirectional(new Vector3(0.5f, 0.8f, 0.4f), new Vector3(1f, 0.98f, 0.95f), 1.2f));
        graph.AddLight(Light3D.CreatePoint(new Vector3d(2, 4, 2), new Vector3(0.9f, 0.7f, 0.4f), 2.5f, 15f));
        graph.AddLight(Light3D.CreateSpot(new Vector3d(-3, 5, 1), new Vector3(0.3f, -1f, 0f), Vector3.One, 3f, 20f));
        graph.AddClipPlane(ClipPlane3D.FromPointAndNormal(new Vector3d(0, 0, 0), Vector3d.UnitY));

        var tex = new GpuTextureData(2, 2, new byte[16] {
            255, 0, 0, 255,   0, 255, 0, 255,
            0, 0, 255, 255,   255, 255, 255, 255
        });

        var pbrMat = new Material3D(
            shadingModel: MaterialShadingModel.PbrMetallicRoughness,
            baseColor: new Vector4(0.75f, 0.8f, 0.85f, 1f),
            baseColorTexture: tex,
            metallicFactor: 0.85f,
            roughnessFactor: 0.25f,
            cullMode: CullMode3D.Back,
            polygonMode: PolygonFillMode3D.FillWithWireframe,
            emissiveFactor: new Vector3(0.05f, 0.02f, 0f));

        selectedNode = graph.CreateNode("RobotBase");
        selectedNode.Mesh = Mesh3DContent.CreateCube(color: Vector4.One, texture: tex);
        selectedNode.Material = pbrMat;
        selectedNode.IsSelected = true;

        var gridNode = graph.CreateNode("FloorGrid");
        gridNode.Lines = LinePrimitive3D.CreateGrid(4, 1f);

        var trajNode = graph.CreateNode("Trajectory");
        trajNode.Lines = LinePrimitive3D.CreateUniform(
            [new Vector3(0, 0.5f, 0), new Vector3(1, 1f, 0), new Vector3(2, 0.5f, 1)],
            new Vector4(0.1f, 0.9f, 0.3f, 1f),
            isStrip: true,
            lineWidth: 2f);

        var proto = Mesh3DContent.CreateCube(color: new Vector4(0.9f, 0.9f, 0.9f, 1f));
        var instances = new MeshInstance3D[4];
        for (var i = 0; i < instances.Length; i++)
            instances[i] = new(Matrix4x4d.CreateTranslation(new Vector3d(i * 2.0, 0.0, -2.0)), new Vector4(0.2f * i + 0.2f, 0.8f, 0.4f, 1f), userId: 100 + i);
        var palletNode = graph.CreateNode("Pallets");
        palletNode.InstancedMesh = new InstancedMesh3D(proto, instances, new Material3D(MaterialShadingModel.PbrMetallicRoughness, metallicFactor: 0.2f, roughnessFactor: 0.5f));

        pointNode = graph.CreateNode("ThermalCloud");
        pointNode.Points = new PointPrimitive3D(
            [new Vector3(0, 1, 0), new Vector3(0.5f, 1.2f, 0), new Vector3(1, 1.4f, 0)],
            scalars: [0f, 50f, 100f],
            pointSize: 4f);
        pointNode.Material = new Material3D(MaterialShadingModel.ScalarColormap, scalarMin: 0f, scalarMax: 100f, colormap: ScalarColormap3D.Viridis);

        return graph;
    }

    private sealed class FakeSceneGpuFeature : IGpuScene3DSurfaceFeature
    {
        public Guid DeviceId { get; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.OpenGL;
        public string TriangleBackend => "FakeScene3D";
        public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;
        public int LegacyCalls { get; private set; }
        public int SceneCalls { get; private set; }
        public GpuScene3DSubmission? LastSubmission { get; private set; }

        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;

        public IGpuSurfaceLease CreateGpuSurface(int width, int height) =>
            new GpuSurfaceLease<object>(
                new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height),
                new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());

        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent) =>
            LegacyCalls++;

        public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent)
        {
            SceneCalls++;
            LastSubmission = submission;
        }
    }

    private sealed class FakeLegacyGpuFeature : IGpuTriangleSurfaceFeature
    {
        public Guid DeviceId { get; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.Vulkan;
        public string TriangleBackend => "FakeLegacyTriangles";
        public int LegacyCalls { get; private set; }
        public int LastBatchCount { get; private set; }

        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;

        public IGpuSurfaceLease CreateGpuSurface(int width, int height) =>
            new GpuSurfaceLease<object>(
                new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height),
                new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());

        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
        {
            LegacyCalls++;
            LastBatchCount = batches.Count;
        }
    }

    private sealed class FakeNative3DSurface : IRenderSurface, INativeRender3DFeature
    {
        public bool IsAvailable => true;
        public bool IsVisible => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(640, 480), 640, 480, 1, 1);
        public string Backend => "FakeNative";
        public Exception? RenderError => null;
        public NativeRender3DFrame? LastFrame { get; private set; }
        public event EventHandler? StateChanged { add { } remove { } }
        public event EventHandler? Frame { add { } remove { } }
        public void RequestFrame() { }
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public void Submit(NativeRender3DFrame frame) => LastFrame = frame;
        public void Reset() => LastFrame = null;
    }

    [TestMethod]
    public void TriangleSurfaceSessionRoutesScene3DGraphToIGpuScene3DSurfaceFeature()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var gpu = new FakeSceneGpuFeature();
        using var session = new TriangleSurfaceSession();
        session.Camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        session.Content = graph;
        session.Attach(gpu);
        session.Resize(new RenderSurfaceInfo(new Size(800, 600), 800, 600, 1, 1));

        var lease = session.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));

        Assert.IsNotNull(lease);
        Assert.AreEqual(1, gpu.SceneCalls);
        Assert.AreEqual(0, gpu.LegacyCalls);
        Assert.IsNotNull(gpu.LastSubmission);
        Assert.IsNotNull(session.Diagnostics.SceneCompile);
        Assert.IsNull(session.Diagnostics.SceneCompile!.LegacyFallbackWarning);

        var s = gpu.LastSubmission!;
        Assert.IsTrue(s.Meshes.Count >= 2); // Base solid + wireframe/selection overlay
        Assert.AreEqual(1, s.InstancedMeshes.Count);
        Assert.AreEqual(4, s.InstancedMeshes[0].InstanceCount);
        Assert.AreEqual(2, s.Lines.Count);
        Assert.AreEqual(GpuPrimitiveTopology.LineList, s.Lines[0].Topology);
        Assert.AreEqual(GpuPrimitiveTopology.LineStrip, s.Lines[1].Topology);
        Assert.AreEqual(1, s.Points.Count);
        Assert.AreEqual(3, s.Points[0].PointCount);
        Assert.AreEqual(1, s.ClipPlanes.Count);
        Assert.AreEqual(3, s.Lights.Count);
    }

    [TestMethod]
    public void TriangleSurfaceSessionFallsBackToRenderTrianglesWithExplicitWarningOnLegacyBackend()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var gpu = new FakeLegacyGpuFeature();
        using var session = new TriangleSurfaceSession();
        session.Camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        session.Content = graph;
        session.Attach(gpu);
        session.Resize(new RenderSurfaceInfo(new Size(800, 600), 800, 600, 1, 1));

        var lease = session.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));

        Assert.IsNotNull(lease);
        Assert.AreEqual(1, gpu.LegacyCalls);
        Assert.AreEqual(5, gpu.LastBatchCount); // 1 cube + 4 expanded pallet instances
        Assert.IsNotNull(session.Diagnostics.SceneCompile?.LegacyFallbackWarning);
        StringAssert.Contains(session.Diagnostics.SceneCompile!.LegacyFallbackWarning!, "lines");
        StringAssert.Contains(session.Diagnostics.SceneCompile!.LegacyFallbackWarning!, "points");
        StringAssert.Contains(session.Diagnostics.SceneCompile!.LegacyFallbackWarning!, "clip-planes");
    }

    [TestMethod]
    public void NativeRender3DRendererPopulatesSceneSubmissionAndFallbackBatches()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var surface = new FakeNative3DSurface();
        using var renderer = new NativeRender3DRenderer();
        renderer.Camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        renderer.Content = graph;
        renderer.Attach(surface);
        renderer.Resize(surface.Info);
        renderer.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));

        Assert.IsNotNull(surface.LastFrame);
        Assert.IsNotNull(surface.LastFrame!.SceneSubmission);
        Assert.IsTrue(surface.LastFrame.Batches.Count >= 5);
        Assert.AreEqual(2, surface.LastFrame.SceneSubmission!.Lines.Count);
        Assert.AreEqual(1, surface.LastFrame.SceneSubmission.Points.Count);
    }

    [TestMethod]
    public void GpuScene3DBinaryPacketRoundTripsFullIndustrialSceneAndDeduplicatesResources()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        var compiled = Scene3DFrameCompiler.Compile(graph, camera, 1.5f, new Scene3DCompileOptions(reversedZ: true));
        var submission = Scene3DSubmissionBuilder.Build(compiled);

        var bytes = GpuScene3DBinaryPacket.Serialize(submission, transparent: true);
        // Verify overlay draws share the base geometry identity (zero duplicate vertex/index upload)
        Assert.AreEqual(submission.Meshes[0].Batch.GeometryId, submission.Meshes[1].Batch.GeometryId);

        // Compare equivalent mesh+instance payload against verbose legacy JSON packet
        var meshOnlyGraph = new Scene3DGraph();
        var sharedCube = Mesh3DContent.CreateCube(texture: new GpuTextureData(16, 16, new byte[16 * 16 * 4]));
        for (var i = 0; i < 6; i++)
        {
            var n = meshOnlyGraph.CreateNode("Part" + i);
            n.Position = new Vector3d(i * 2.0, 0, 0);
            n.Mesh = sharedCube;
        }
        var compiledMeshOnly = Scene3DFrameCompiler.Compile(meshOnlyGraph, camera, 1.5f);
        var binMeshOnly = GpuScene3DBinaryPacket.Serialize(Scene3DSubmissionBuilder.Build(compiledMeshOnly), false);
        var jsonMeshOnly = GpuTrianglePacket.Serialize(compiledMeshOnly.ToLegacyTriangleBatches(), compiledMeshOnly.ViewProjection);
        Assert.IsTrue(binMeshOnly.Length < jsonMeshOnly.Length / 2, $"Expected binary ({binMeshOnly.Length}B) < half of JSON ({jsonMeshOnly.Length}B)");

        var roundTripped = GpuScene3DBinaryPacket.Deserialize(bytes, out var transparent);
        Assert.IsTrue(transparent);
        Assert.IsTrue(roundTripped.ReversedZ);
        Assert.AreEqual(submission.Meshes.Count, roundTripped.Meshes.Count);
        Assert.AreEqual(submission.InstancedMeshes.Count, roundTripped.InstancedMeshes.Count);
        Assert.AreEqual(submission.InstancedMeshes[0].InstanceCount, roundTripped.InstancedMeshes[0].InstanceCount);
        Assert.AreEqual(submission.Lines.Count, roundTripped.Lines.Count);
        Assert.AreEqual(submission.Lines[0].VertexCount, roundTripped.Lines[0].VertexCount);
        Assert.AreEqual(submission.Lines[1].Topology, roundTripped.Lines[1].Topology);
        Assert.AreEqual(submission.Points.Count, roundTripped.Points.Count);
        Assert.AreEqual(submission.Points[0].PointCount, roundTripped.Points[0].PointCount);
        Assert.AreEqual(submission.ClipPlanes.Count, roundTripped.ClipPlanes.Count);
        Assert.AreEqual(submission.Lights.Count, roundTripped.Lights.Count);
        Assert.AreEqual(submission.Meshes[0].Material.ShadingMode, roundTripped.Meshes[0].Material.ShadingMode);
        Assert.AreEqual(submission.Meshes[0].Material.Metallic, roundTripped.Meshes[0].Material.Metallic, 1e-5f);
        Assert.AreEqual(submission.Meshes[0].Material.Roughness, roundTripped.Meshes[0].Material.Roughness, 1e-5f);
        Assert.AreEqual(submission.Meshes[0].Material.CullMode, roundTripped.Meshes[0].Material.CullMode);
    }

    [TestMethod]
    public void GpuScene3DBinaryPacketRejectsCorruptedTruncatedOrOverBudgetPackets()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var compiled = Scene3DFrameCompiler.Compile(graph, new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY), 1.5f);
        var submission = Scene3DSubmissionBuilder.Build(compiled);
        var valid = GpuScene3DBinaryPacket.Serialize(submission, transparent: false);

        var badMagic = (byte[])valid.Clone();
        badMagic[0] ^= 0xFF;
        Assert.Throws<InvalidDataException>(() => GpuScene3DBinaryPacket.Deserialize(badMagic, out _));

        var badVer = (byte[])valid.Clone();
        badVer[4] = 99;
        Assert.Throws<InvalidDataException>(() => GpuScene3DBinaryPacket.Deserialize(badVer, out _));

        Assert.Throws<InvalidDataException>(() => GpuScene3DBinaryPacket.Deserialize(valid.AsSpan(0, 140), out _));

        var trailing = new byte[valid.Length + 4];
        Buffer.BlockCopy(valid, 0, trailing, 0, valid.Length);
        Assert.Throws<InvalidDataException>(() => GpuScene3DBinaryPacket.Deserialize(trailing, out _));

        Assert.Throws<InvalidOperationException>(() => GpuScene3DBinaryPacket.Deserialize(valid, out _, maximumStagingBytes: 2048));
    }

    [TestMethod]
    public void Scene3DSubmissionBuilderTransformsClipPlanesAndLightsCameraRelativelyAtLargeCoordinates()
    {
        var origin = new Vector3d(100_000.0, 250.0, -50_000.0);
        var graph = new Scene3DGraph();
        graph.AddClipPlane(ClipPlane3D.FromPointAndNormal(origin + new Vector3d(0, 2.5, 0), Vector3d.UnitY));
        graph.AddLight(Light3D.CreatePoint(origin + new Vector3d(3.0, 4.0, -2.0), Vector3.One, 2f, 20f));
        var part = graph.CreateNode("Part");
        part.Position = origin;
        part.Mesh = Mesh3DContent.CreateCube();

        var camera = new Camera3D(origin + new Vector3d(0, 0, 10), origin, Vector3.UnitY);
        var compiled = Scene3DFrameCompiler.Compile(graph, camera, 1.33f);
        var submission = Scene3DSubmissionBuilder.Build(compiled);

        Assert.AreEqual(1, submission.ClipPlanes.Count);
        Assert.AreEqual(-2.5f, submission.ClipPlanes[0].W, 1e-4f);

        Assert.AreEqual(1, submission.Lights.Count);
        Assert.AreEqual(3f, submission.Lights[0].PositionOrDirection.X, 1e-4f);
        Assert.AreEqual(4f, submission.Lights[0].PositionOrDirection.Y, 1e-4f);
        Assert.AreEqual(-12f, submission.Lights[0].PositionOrDirection.Z, 1e-4f);
    }

    [TestMethod]
    public void Scene3DSubmissionBuilderEvaluatesCaeScalarColormapForPoints()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var compiled = Scene3DFrameCompiler.Compile(graph, new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY), 1.33f);
        var submission = Scene3DSubmissionBuilder.Build(compiled);

        Assert.AreEqual(1, submission.Points.Count);
        var verts = submission.Points[0].Vertices.Span;
        var low = Material3D.EvaluateColormap(ScalarColormap3D.Viridis, 0f);
        var mid = Material3D.EvaluateColormap(ScalarColormap3D.Viridis, 0.5f);
        var high = Material3D.EvaluateColormap(ScalarColormap3D.Viridis, 1f);

        Assert.AreEqual(low.X, verts[3], 1e-4f);
        Assert.AreEqual(low.Y, verts[4], 1e-4f);
        Assert.AreEqual(low.Z, verts[5], 1e-4f);
        Assert.AreEqual(mid.X, verts[7 + 3], 1e-4f);
        Assert.AreEqual(mid.Y, verts[7 + 4], 1e-4f);
        Assert.AreEqual(high.X, verts[14 + 3], 1e-4f);
        Assert.AreEqual(high.Z, verts[14 + 5], 1e-4f);
    }

    [TestMethod]
    public void TriangleSurfaceSessionBackgroundRoutesScene3DGraphToIGpuBackgroundScene3DSurfaceFeature()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var gpu = new FakeBackgroundSceneGpuFeature();
        var dispatched = new List<Action>();
        using var session = new TriangleSurfaceSession(dispatched.Add);
        session.Camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        session.Content = graph;
        session.Attach(gpu);
        session.Resize(new RenderSurfaceInfo(new Size(640, 480), 640, 480, 1, 1));

        // First render queues the background Scene3D submission
        _ = session.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, gpu.BackgroundSceneCalls);
        Assert.AreEqual(0, gpu.BackgroundLegacyCalls);
        Assert.IsNotNull(gpu.LastBackgroundSubmission);
        Assert.AreEqual(1, gpu.LastBackgroundSubmission.InstancedMeshes.Count);
        Assert.AreEqual(2, gpu.LastBackgroundSubmission.Lines.Count);
        Assert.AreEqual(1, gpu.LastBackgroundSubmission.Points.Count);

        // Complete the async recording and verify publication on next frame
        gpu.PendingTcs!.SetResult(new FakeBackgroundSubmission());
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (dispatched.Count == 0 && DateTime.UtcNow < deadline) Thread.Sleep(5);
        foreach (var act in dispatched.ToArray()) act();
        var published = session.Render(new RenderFrame(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsNotNull(published);
        Assert.IsTrue(published.IsValid);
        Assert.IsNull(session.Diagnostics.SceneCompile?.LegacyFallbackWarning);
    }

    [TestMethod]
    public void TriangleSurfaceSessionCopiedFrameRoutesScene3DGraphToIGpuScene3DTransferSurfaceFeature()
    {
        var graph = CreateIndustrialTestGraph(out _, out _);
        var gpu = new FakeTransferSceneGpuFeature();
        var dispatched = new List<Action>();
        using var session = new TriangleSurfaceSession(dispatched.Add, GpuTriangleBackgroundTransport.CopiedFrame);
        session.Camera = new Camera3D(new Vector3(0, 4, 12), Vector3.Zero, Vector3.UnitY);
        session.Content = graph;
        session.Attach(gpu);
        session.Resize(new RenderSurfaceInfo(new Size(640, 480), 640, 480, 1, 1));

        _ = session.Render(new RenderFrame(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, gpu.TransferSceneCalls);
        Assert.AreEqual(0, gpu.TransferLegacyCalls);
        Assert.IsNotNull(gpu.LastTransferSubmission);
        Assert.AreEqual(1, gpu.LastTransferSubmission.InstancedMeshes.Count);
        Assert.AreEqual(2, gpu.LastTransferSubmission.Lines.Count);
        Assert.AreEqual(1, gpu.LastTransferSubmission.Points.Count);

        gpu.PendingTcs!.SetResult(new FakeBackgroundSubmission());
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (dispatched.Count == 0 && DateTime.UtcNow < deadline) Thread.Sleep(5);
        foreach (var act in dispatched.ToArray()) act();
        var published = session.Render(new RenderFrame(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsNotNull(published);
        Assert.IsTrue(published.IsValid);
        Assert.IsNull(session.Diagnostics.SceneCompile?.LegacyFallbackWarning);
    }

    private sealed class FakeTransferSceneGpuFeature : IGpuScene3DSurfaceFeature, IGpuScene3DTransferSurfaceFeature
    {
        public Guid DeviceId { get; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.OpenGL;
        public string TriangleBackend => "FakeTransferScene3D";
        public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;
        public event EventHandler? BackgroundCapacityAvailable { add { } remove { } }
        public Exception? BackgroundRenderError => null;
        public int TransferSceneCalls { get; private set; }
        public int TransferLegacyCalls { get; private set; }
        public GpuScene3DSubmission? LastTransferSubmission { get; private set; }
        public TaskCompletionSource<IGpuTriangleSubmission>? PendingTcs { get; private set; }

        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;
        public IGpuSurfaceLease CreateGpuSurface(int width, int height) => new GpuSurfaceLease<object>(
            new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height), new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent) => TransferLegacyCalls++;
        public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent) => TransferSceneCalls++;
        public bool TryRecordTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent, out Task<IGpuTriangleSubmission>? completion)
        {
            TransferLegacyCalls++;
            completion = null;
            return false;
        }
        public bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? completion)
        {
            TransferSceneCalls++;
            LastTransferSubmission = submission;
            PendingTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            completion = PendingTcs.Task;
            return true;
        }
    }

    private sealed class FakeBackgroundSubmission : IGpuTriangleSubmission
    {
        public GpuMeshUploadDiagnostics MeshDiagnostics => new(0, 0, 0, 0, 0, 0);
        public void Complete(GpuSurfaceWriteFrame target) { }
        public void Dispose() { }
    }

    private sealed class FakeBackgroundSceneGpuFeature : IGpuScene3DSurfaceFeature, IGpuBackgroundScene3DSurfaceFeature
    {
        public Guid DeviceId { get; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.Vulkan;
        public string TriangleBackend => "FakeBackgroundScene3D";
        public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;
        public event EventHandler? BackgroundCapacityAvailable { add { } remove { } }
        public Exception? BackgroundRenderError => null;
        public int BackgroundSceneCalls { get; private set; }
        public int BackgroundLegacyCalls { get; private set; }
        public GpuScene3DSubmission? LastBackgroundSubmission { get; private set; }
        public TaskCompletionSource<IGpuTriangleSubmission>? PendingTcs { get; private set; }

        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;
        public IGpuSurfaceLease CreateGpuSurface(int width, int height) => new GpuSurfaceLease<object>(
            new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height), new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent) => BackgroundLegacyCalls++;
        public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent) => BackgroundSceneCalls++;
        public bool TryRecordTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent, out Task<IGpuTriangleSubmission>? completion)
        {
            BackgroundLegacyCalls++;
            completion = null;
            return false;
        }
        public bool TryRecordScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent, out Task<IGpuTriangleSubmission>? completion)
        {
            BackgroundSceneCalls++;
            LastBackgroundSubmission = submission;
            PendingTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
            completion = PendingTcs.Task;
            return true;
        }
    }

    [TestMethod]
    public void Mesh3DContentMergesMaterialColorTextureAndTransparencyAcrossAllThreePaths()
    {
        var meshTex = new GpuTextureData(1, 1, new byte[] { 10, 20, 30, 255 });
        var matTex = new GpuTextureData(1, 1, new byte[] { 200, 210, 220, 255 });
        var camera = new Camera3D(new Vector3(0, 0, 10), Vector3.Zero, Vector3.UnitY);

        static (GpuScene3DSubmission sub, IReadOnlyList<GpuTriangleBatch> legacy, IReadOnlyList<GpuTriangleBatch> unfiltered, Scene3DCompiledFrame compiled)
            CompileAllThree(Scene3DGraph graph, Camera3D cam)
        {
            var compiled = Scene3DFrameCompiler.Compile(graph, cam, 1.5f);
            var sub = Scene3DSubmissionBuilder.Build(compiled);
            var legacy = compiled.ToLegacyTriangleBatches();
            var unfiltered = Render3DContent.GetBatches(graph);
            return (sub, legacy, unfiltered, compiled);
        }

        // 1. Default material or default white BaseColor keeps mesh color, texture, and alphaMode identically.
        {
            var meshColor = new Vector4(0.25f, 0.55f, 0.85f, 1f);
            var cube = Mesh3DContent.CreateCube(color: meshColor, texture: meshTex);
            var g1 = new Scene3DGraph();
            var n1 = g1.CreateNode("NoMat");
            n1.Mesh = cube;

            var g2 = new Scene3DGraph();
            var n2 = g2.CreateNode("WhiteMat");
            n2.Mesh = cube;
            n2.Material = new Material3D(MaterialShadingModel.PbrMetallicRoughness, baseColor: Vector4.One, metallicFactor: 0.4f);

            foreach (var g in new[] { g1, g2 })
            {
                var (sub, legacy, unfiltered, _) = CompileAllThree(g, camera);
                foreach (var b in new[] { sub.Meshes[0].Batch, legacy[0], unfiltered[0] })
                {
                    Assert.AreEqual(meshColor, b.Tint);
                    Assert.AreSame(meshTex, b.Texture);
                    Assert.AreEqual(GpuMeshAlphaMode.Opaque, b.AlphaMode);
                    Assert.AreEqual(cube.Batch.GeometryId, b.GeometryId);
                }
                Assert.IsTrue(sub.Meshes[0].Material.DepthWrite);
            }
        }

        // 2. Non-white Material3D.BaseColor replaces mesh color without multiplying (prevents darkening workaround).
        {
            var color = new Vector4(0.5f, 0.6f, 0.7f, 1f);
            var cube = Mesh3DContent.CreateCube(color: color, texture: meshTex);
            var g = new Scene3DGraph();
            var n = g.CreateNode("Colored");
            n.Mesh = cube;
            n.Material = new Material3D(MaterialShadingModel.PbrMetallicRoughness, baseColor: color);

            var (sub, legacy, unfiltered, _) = CompileAllThree(g, camera);
            foreach (var b in new[] { sub.Meshes[0].Batch, legacy[0], unfiltered[0] })
            {
                Assert.AreEqual(color, b.Tint);
                Assert.AreSame(meshTex, b.Texture); // Material has no texture -> keep mesh texture.
                Assert.AreEqual(GpuMeshAlphaMode.Opaque, b.AlphaMode);
                Assert.AreEqual(cube.Batch.GeometryId, b.GeometryId);
            }
        }

        // 3. Material BaseColorTexture overrides mesh texture (even when BaseColor is default white);
        //    and material BaseColor + BaseColorTexture + AlphaMode.Blend all take effect (issue #33 repro).
        {
            var glassColor = new Vector4(0.92f, 0.97f, 1.0f, 0.42f);
            var cube = Mesh3DContent.CreateCube(color: Vector4.One, texture: meshTex);
            var g = new Scene3DGraph();
            var n = g.CreateNode("ReactorVessel");
            n.Mesh = cube;
            n.Material = new Material3D(
                MaterialShadingModel.PbrMetallicRoughness,
                baseColor: glassColor,
                baseColorTexture: matTex,
                alphaMode: MaterialAlphaMode.Blend);

            var (sub, legacy, unfiltered, compiled) = CompileAllThree(g, camera);
            Assert.AreEqual(0, compiled.OpaqueMeshes.Count);
            Assert.AreEqual(1, compiled.TransparentMeshes.Count);
            Assert.IsFalse(sub.Meshes[0].Material.DepthWrite);
            foreach (var b in new[] { sub.Meshes[0].Batch, legacy[0], unfiltered[0] })
            {
                Assert.AreEqual(glassColor, b.Tint);
                Assert.AreSame(matTex, b.Texture);
                Assert.AreEqual(GpuMeshAlphaMode.Blend, b.AlphaMode);
                Assert.AreEqual(cube.Batch.GeometryId, b.GeometryId);
            }
        }

        // 4. Material texture overrides mesh texture while default white BaseColor keeps mesh color.
        {
            var meshColor = new Vector4(0.3f, 0.7f, 0.4f, 1f);
            var cube = Mesh3DContent.CreateCube(color: meshColor, texture: meshTex);
            var g = new Scene3DGraph();
            var n = g.CreateNode("TexOverride");
            n.Mesh = cube;
            n.Material = new Material3D(baseColorTexture: matTex);

            var (sub, legacy, unfiltered, _) = CompileAllThree(g, camera);
            foreach (var b in new[] { sub.Meshes[0].Batch, legacy[0], unfiltered[0] })
            {
                Assert.AreEqual(meshColor, b.Tint);
                Assert.AreSame(matTex, b.Texture);
                Assert.AreEqual(GpuMeshAlphaMode.Opaque, b.AlphaMode);
            }
        }

        // 5. Either side requesting transparency blends, disables depth write, and participates in back-to-front sorting.
        {
            var g = new Scene3DGraph();
            var cubeData = Render3DContent.Cube(Matrix4x4.Identity)[0];

            // Near transparent via Material.BaseColor alpha (< 1) even with AlphaMode.Opaque default
            var near = g.CreateNode("NearByMatAlpha");
            near.Position = new Vector3d(0, 0, 2);
            near.Mesh = Mesh3DContent.CreateCube(color: Vector4.One);
            near.Material = new Material3D(baseColor: new Vector4(0.1f, 0.8f, 0.9f, 0.4f));

            // Far transparent via Mesh AlphaMode.Blend with opaque Material3D
            var far = g.CreateNode("FarByMeshBlend");
            far.Position = new Vector3d(0, 0, -4);
            far.Mesh = new Mesh3DContent(cubeData.Vertices.Span, cubeData.Indices.Span, color: new Vector4(0.9f, 0.2f, 0.1f, 0.5f), alphaMode: GpuMeshAlphaMode.Blend);
            far.Material = new Material3D(baseColor: new Vector4(0.8f, 0.3f, 0.2f, 1f), alphaMode: MaterialAlphaMode.Opaque);

            var (sub, legacy, unfiltered, compiled) = CompileAllThree(g, camera);
            Assert.AreEqual(0, compiled.OpaqueMeshes.Count);
            Assert.AreEqual(2, compiled.TransparentMeshes.Count);
            // Back-to-front: far (-4) must precede near (+2).
            Assert.AreEqual(far.Id, compiled.TransparentMeshes[0].NodeId);
            Assert.AreEqual(near.Id, compiled.TransparentMeshes[1].NodeId);

            Assert.AreEqual(2, sub.Meshes.Count);
            Assert.IsFalse(sub.Meshes[0].Material.DepthWrite);
            Assert.IsFalse(sub.Meshes[1].Material.DepthWrite);
            Assert.AreEqual(GpuMeshAlphaMode.Blend, sub.Meshes[0].Batch.AlphaMode);
            Assert.AreEqual(GpuMeshAlphaMode.Blend, sub.Meshes[1].Batch.AlphaMode);
            Assert.AreEqual(new Vector4(0.8f, 0.3f, 0.2f, 1f), sub.Meshes[0].Batch.Tint);
            Assert.AreEqual(new Vector4(0.1f, 0.8f, 0.9f, 0.4f), sub.Meshes[1].Batch.Tint);

            Assert.AreEqual(2, legacy.Count);
            Assert.AreEqual(sub.Meshes[0].Batch.Tint, legacy[0].Tint);
            Assert.AreEqual(GpuMeshAlphaMode.Blend, legacy[0].AlphaMode);
            Assert.AreEqual(sub.Meshes[1].Batch.Tint, legacy[1].Tint);
            Assert.AreEqual(GpuMeshAlphaMode.Blend, legacy[1].AlphaMode);

            Assert.AreEqual(2, unfiltered.Count);
            Assert.IsTrue(unfiltered.All(b => b.AlphaMode == GpuMeshAlphaMode.Blend));
        }

        // 6. XRayOpacity scales effective alpha on default white material (preserving mesh color) and colored material.
        {
            var meshColor = new Vector4(0.4f, 0.5f, 0.6f, 1f);
            var g = new Scene3DGraph();
            var n = g.CreateNode("XRay");
            n.Mesh = Mesh3DContent.CreateCube(color: meshColor);
            n.Material = new Material3D(xRayOpacity: 0.35f);

            var (sub, legacy, unfiltered, compiled) = CompileAllThree(g, camera);
            Assert.AreEqual(1, compiled.TransparentMeshes.Count);
            var expected = new Vector4(0.4f, 0.5f, 0.6f, 0.35f);
            foreach (var b in new[] { sub.Meshes[0].Batch, legacy[0], unfiltered[0] })
            {
                Assert.AreEqual(expected, b.Tint);
                Assert.AreEqual(GpuMeshAlphaMode.Blend, b.AlphaMode);
            }
        }

        // 7. MaterialAlphaMode.Mask merges Material3D.AlphaCutoff across all three paths;
        //    non-Mask materials preserve Mesh3DContent's own AlphaCutoff.
        {
            var cubeData = Render3DContent.Cube(Matrix4x4.Identity)[0];
            var cutoutMesh = new Mesh3DContent(cubeData.Vertices.Span, cubeData.Indices.Span, color: Vector4.One, alphaCutoff: 0.35f);

            var gMask = new Scene3DGraph();
            var nMask = gMask.CreateNode("MaskFromMat");
            nMask.Mesh = cutoutMesh;
            nMask.Material = new Material3D(alphaMode: MaterialAlphaMode.Mask, alphaCutoff: 0.62f);

            var (subM, legacyM, unfilteredM, compiledM) = CompileAllThree(gMask, camera);
            Assert.AreEqual(1, compiledM.OpaqueMeshes.Count);
            Assert.AreEqual(0, compiledM.TransparentMeshes.Count);
            foreach (var b in new[] { subM.Meshes[0].Batch, legacyM[0], unfilteredM[0] })
            {
                Assert.AreEqual(GpuMeshAlphaMode.Opaque, b.AlphaMode);
                Assert.AreEqual(0.62f, b.AlphaCutoff, 1e-6f);
                Assert.AreEqual(cutoutMesh.Batch.GeometryId, b.GeometryId);
            }

            var gKeep = new Scene3DGraph();
            var nKeep = gKeep.CreateNode("KeepMeshCutoff");
            nKeep.Mesh = cutoutMesh;
            nKeep.Material = new Material3D(baseColor: new Vector4(0.3f, 0.6f, 0.9f, 1f), alphaMode: MaterialAlphaMode.Opaque);

            var (subK, legacyK, unfilteredK, _) = CompileAllThree(gKeep, camera);
            foreach (var b in new[] { subK.Meshes[0].Batch, legacyK[0], unfilteredK[0] })
            {
                Assert.AreEqual(GpuMeshAlphaMode.Opaque, b.AlphaMode);
                Assert.AreEqual(0.35f, b.AlphaCutoff, 1e-6f);
                Assert.AreEqual(new Vector4(0.3f, 0.6f, 0.9f, 1f), b.Tint);
                Assert.AreEqual(cutoutMesh.Batch.GeometryId, b.GeometryId);
            }
        }
    }

    [TestMethod]
    public void IncludeInSceneBoundsAndTryGetFitBoundsExcludeGroundSubtreeAndKeepWorldBounds()
    {
        // #34 example: 4m x 4m ground + child markers excluded from fit bounds, 1.44m instrument included.
        var graph = new Scene3DGraph();
        var ground = graph.CreateNode("Ground4m");
        ground.Scale = new Vector3d(4.0, 0.04, 4.0);
        ground.Position = new Vector3d(0.0, -0.02, 0.0);
        ground.Mesh = Mesh3DContent.CreateCube();
        ground.IncludeInSceneBounds = false;

        // Child of excluded parent inherits exclusion from TryGetFitBounds (even when sticking outside the 4m ground).
        var groundGridMarker = graph.CreateNode("GroundCornerPost", ground);
        groundGridMarker.Position = new Vector3d(0.75, 0.5, 0.75);
        groundGridMarker.Scale = new Vector3d(0.05, 0.5, 0.05);
        groundGridMarker.Mesh = Mesh3DContent.CreateCube();
        Assert.IsTrue(groundGridMarker.IncludeInSceneBounds);

        var instrument = graph.CreateNode("Instrument144");
        instrument.Scale = new Vector3d(0.8, 1.44, 0.8);
        instrument.Position = new Vector3d(0.0, 0.72, 0.0);
        instrument.Mesh = Mesh3DContent.CreateCube();

        Assert.IsTrue(graph.TryGetWorldBounds(out var worldBounds));
        Assert.IsTrue(worldBounds.Size.X > 4.0, "World bounds must still include the 4m ground and its child marker.");
        Assert.IsTrue(worldBounds.Size.Z > 4.0);

        Assert.IsTrue(graph.TryGetFitBounds(out var fitBounds));
        Assert.AreEqual(0.8, fitBounds.Size.X, 1e-4);
        Assert.AreEqual(1.44, fitBounds.Size.Y, 1e-4);
        Assert.AreEqual(0.8, fitBounds.Size.Z, 1e-4);
        Assert.AreEqual(0.72, fitBounds.Center.Y, 1e-4);

        // When every renderable node is excluded, TryGetFitBounds returns false while TryGetWorldBounds still succeeds.
        instrument.IncludeInSceneBounds = false;
        Assert.IsFalse(graph.TryGetFitBounds(out _));
        Assert.IsTrue(graph.TryGetWorldBounds(out var stillWorldBounds));
        Assert.IsTrue(stillWorldBounds.Size.X > 4.0);
    }

    [TestMethod]
    public void RenderOrderKeepsConcentricReactorGlassAndLiquidStableAcross360OrbitAndInstancedBatches()
    {
        // #34 example: concentric reactor vessel (outer glass + inner liquid with tiny 0.02m center offset).
        var graph = new Scene3DGraph();
        var glassColor = new Vector4(0.20f, 0.85f, 0.95f, 0.40f);
        var liquidColor = new Vector4(0.95f, 0.25f, 0.15f, 0.65f);

        // Deliberately create outer glass BEFORE inner liquid so traversal order opposes desired draw order.
        var glass = graph.CreateNode("ReactorGlass");
        glass.Position = new Vector3d(0, 0.02, 0);
        glass.Scale = new Vector3d(1.2, 1.4, 1.2);
        glass.Mesh = Mesh3DContent.CreateCube(color: Vector4.One);
        glass.Material = new Material3D(MaterialShadingModel.Unlit, baseColor: glassColor, alphaMode: MaterialAlphaMode.Blend);

        var liquid = graph.CreateNode("ReactorLiquid");
        liquid.Position = new Vector3d(0, -0.02, 0);
        liquid.Scale = new Vector3d(1.0, 1.0, 1.0);
        liquid.Mesh = Mesh3DContent.CreateCube(color: Vector4.One);
        liquid.Material = new Material3D(MaterialShadingModel.Unlit, baseColor: liquidColor, alphaMode: MaterialAlphaMode.Blend);

        // Verify RenderOrder does NOT inherit to child nodes.
        glass.RenderOrder = 10;
        var childOfGlass = graph.CreateNode("GlassCap", glass);
        Assert.AreEqual(0, childOfGlass.RenderOrder);

        static Vector3 CompositeSourceOver(IReadOnlyList<GpuSceneMeshDraw> draws)
        {
            var dst = Vector3.Zero;
            for (var i = 0; i < draws.Count; i++)
            {
                var c = draws[i].Batch.Tint;
                var a = c.W;
                dst = new Vector3(c.X, c.Y, c.Z) * a + dst * (1f - a);
            }
            return dst;
        }

        // Without RenderOrder (both 0), top vs bottom camera flips draw order and causes a large color jump.
        glass.RenderOrder = 0;
        liquid.RenderOrder = 0;
        var camAbove = new Camera3D(new Vector3(0, 4, 0.5f), Vector3.Zero, Vector3.UnitY);
        var camBelow = new Camera3D(new Vector3(0, -4, 0.5f), Vector3.Zero, Vector3.UnitY);
        var aboveDefault = Scene3DFrameCompiler.Compile(graph, camAbove, 1f);
        var belowDefault = Scene3DFrameCompiler.Compile(graph, camBelow, 1f);
        Assert.AreNotEqual(aboveDefault.TransparentMeshes[0].NodeId, belowDefault.TransparentMeshes[0].NodeId,
            "Without explicit RenderOrder, concentric offset transparent meshes flip order across elevation.");
        var colorAboveDefault = CompositeSourceOver(Scene3DSubmissionBuilder.Build(aboveDefault).Meshes);
        var colorBelowDefault = CompositeSourceOver(Scene3DSubmissionBuilder.Build(belowDefault).Meshes);
        Assert.IsTrue(Vector3.Distance(colorAboveDefault, colorBelowDefault) > 0.25f,
            "Without RenderOrder, flipping glass/liquid order visibly jumps the blended color.");

        // With explicit RenderOrder (liquid=0, glass=10), draw order and blended color NEVER jump across full 360° x 3 elevations.
        liquid.RenderOrder = 0;
        glass.RenderOrder = 10;
        Assert.AreEqual(liquidColor, Render3DContent.GetBatches(graph)[0].Tint);
        Assert.AreEqual(glassColor, Render3DContent.GetBatches(graph)[1].Tint);

        Vector3? expectedColor = null;
        foreach (var elevDeg in new[] { -35.0, 0.0, 35.0 })
        {
            var elev = elevDeg * Math.PI / 180.0;
            for (var azDeg = 0; azDeg < 360; azDeg += 15)
            {
                var az = azDeg * Math.PI / 180.0;
                var radius = 4.0;
                var pos = new Vector3(
                    (float)(radius * Math.Cos(elev) * Math.Sin(az)),
                    (float)(radius * Math.Sin(elev)),
                    (float)(radius * Math.Cos(elev) * Math.Cos(az)));
                var cam = new Camera3D(pos, Vector3.Zero, Vector3.UnitY);

                var compiled = Scene3DFrameCompiler.Compile(graph, cam, 1f);
                Assert.AreEqual(2, compiled.TransparentMeshes.Count);
                Assert.AreEqual(liquid.Id, compiled.TransparentMeshes[0].NodeId, $"Order flipped at elev={elevDeg}, az={azDeg}");
                Assert.AreEqual(glass.Id, compiled.TransparentMeshes[1].NodeId, $"Order flipped at elev={elevDeg}, az={azDeg}");

                var sub = Scene3DSubmissionBuilder.Build(compiled);
                Assert.AreEqual(liquidColor, sub.Meshes[0].Batch.Tint);
                Assert.AreEqual(glassColor, sub.Meshes[1].Batch.Tint);
                Assert.IsFalse(sub.Meshes[0].Material.DepthWrite);
                Assert.IsFalse(sub.Meshes[1].Material.DepthWrite);

                var blended = CompositeSourceOver(sub.Meshes);
                expectedColor ??= blended;
                Assert.AreEqual(0f, Vector3.Distance(expectedColor.Value, blended), 1e-6f,
                    $"Color jumped at elev={elevDeg}, az={azDeg}");

                var legacy = compiled.ToLegacyTriangleBatches();
                Assert.AreEqual(liquidColor, legacy[0].Tint);
                Assert.AreEqual(glassColor, legacy[1].Tint);
            }
        }

        // Instanced meshes: stable-sorted by RenderOrder between batches, NEVER sorted per-instance inside a batch.
        var instGraph = new Scene3DGraph();
        var proto = Mesh3DContent.CreateCube(color: Vector4.One);
        var instData = new[]
        {
            new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(0, 0, 2)), Vector4.One, userId: 1),
            new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(0, 0, -4)), Vector4.One, userId: 2),
            new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(0, 0, 0)), Vector4.One, userId: 3)
        };
        var glassArray = instGraph.CreateNode("GlassArray");
        glassArray.RenderOrder = 10;
        glassArray.InstancedMesh = new InstancedMesh3D(proto, instData, new Material3D(baseColor: glassColor, alphaMode: MaterialAlphaMode.Blend));

        var liquidArrayA = instGraph.CreateNode("LiquidArrayA");
        liquidArrayA.RenderOrder = 0;
        liquidArrayA.InstancedMesh = new InstancedMesh3D(proto, instData, new Material3D(baseColor: liquidColor, alphaMode: MaterialAlphaMode.Blend));

        var liquidArrayB = instGraph.CreateNode("LiquidArrayB");
        liquidArrayB.RenderOrder = 0;
        liquidArrayB.InstancedMesh = new InstancedMesh3D(proto, instData, new Material3D(baseColor: liquidColor, alphaMode: MaterialAlphaMode.Blend));

        var instCompiled = Scene3DFrameCompiler.Compile(instGraph, new Camera3D(new Vector3(0, 0, 10), Vector3.Zero, Vector3.UnitY), 1f);
        Assert.AreEqual(3, instCompiled.InstancedMeshes.Count);
        Assert.AreEqual(liquidArrayA.Id, instCompiled.InstancedMeshes[0].NodeId);
        Assert.AreEqual(liquidArrayB.Id, instCompiled.InstancedMeshes[1].NodeId);
        Assert.AreEqual(glassArray.Id, instCompiled.InstancedMeshes[2].NodeId);
        // Instance indices inside each batch remain in exact original order [0, 1, 2] (no per-instance depth sort).
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, instCompiled.InstancedMeshes[0].VisibleInstanceIndices.ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, instCompiled.InstancedMeshes[2].VisibleInstanceIndices.ToArray());
    }
}
