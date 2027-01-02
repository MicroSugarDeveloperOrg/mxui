using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;
/// <summary>Immutable mesh/material instance. Caller arrays are copied by the graphics batch.</summary>
public sealed class Mesh3DContent : IRender3DContent
{
    public GpuTriangleBatch Batch { get; }

    internal Mesh3DContent(GpuTriangleBatch batch) => Batch = batch;
    public Mesh3DContent WithWorld(Matrix4x4 world) => new(Batch.WithWorld(world));
    public Mesh3DContent WithTexture(GpuTextureData? texture) => new(Batch.WithTexture(texture));
    public Mesh3DContent WithGeometry(ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices) => new(Batch.WithGeometry(vertices, indices));
    public static Mesh3DContent CreateCube(Matrix4x4? world = null, Vector4? color = null, GpuTextureData? texture = null, Vector3? lightDirection = null, float ambient = 1)
    {
        var cube = Render3DContent.Cube(Matrix4x4.Identity)[0];
        return new(cube.Vertices.Span, cube.Indices.Span, world, color, texture, lightDirection, ambient: ambient);
    }

    public Mesh3DContent(ReadOnlySpan<float> vertices, ReadOnlySpan<uint> indices, Matrix4x4? world = null, Vector4? color = null, GpuTextureData? texture = null, Vector3? lightDirection = null, float lightIntensity = 1, float ambient = 1, float alphaCutoff = 0, GpuMeshAlphaMode alphaMode = GpuMeshAlphaMode.Opaque) => Batch = new(vertices, indices, world ?? Matrix4x4.Identity, color ?? Vector4.One, texture, lightDirection, lightIntensity, ambient, alphaCutoff, alphaMode);
}

/// <summary>Immutable group of instances; all use one depth target, not painter-only ordering.</summary>
public sealed class Scene3DContent : IRender3DContent
{
    public IReadOnlyList<Mesh3DContent> Meshes { get; }
    internal IReadOnlyList<GpuTriangleBatch> Batches { get; }

    public Scene3DContent(IEnumerable<Mesh3DContent> meshes)
    {
        var items = meshes?.ToArray() ?? throw new ArgumentNullException(nameof(meshes));
        if (items.Length > 1024 || items.Any(m => m is null))
            throw new ArgumentOutOfRangeException(nameof(meshes));
        Meshes = Array.AsReadOnly(items);
        Batches = Array.AsReadOnly(items.Select(m => m.Batch).ToArray());
        GpuTriangleBatch.ValidateScene(Batches);
    }
}

internal static class Scene3DContentError
{
    static Scene3DContentError()
    {
        GpuSurfaceRenderer.SubscribeFallbackProducerChange = static (producer, handler) =>
        {
            if (producer is not IRender3DView view) return null;
            view.FrameRequested += handler;
            return new ViewChangeLease(view, handler);
        };
    }

    private sealed class ViewChangeLease(IRender3DView view, EventHandler handler) : IDisposable
    {
        private IRender3DView? _view = view;
        private EventHandler? _handler = handler;
        public void Dispose()
        {
            var v = System.Threading.Interlocked.Exchange(ref _view, null);
            var h = System.Threading.Interlocked.Exchange(ref _handler, null);
            if (v is not null && h is not null) v.FrameRequested -= h;
        }
    }

    internal static bool IsContentError(Exception error) =>
        error is InvalidOperationException
            or ArgumentException
            or InvalidDataException
            or FormatException
            or OverflowException
            or NotSupportedException
        && !GraphicsDeviceLoss.Matches(error)
        && error is not GpuRenderingException;

    internal static void Mark(Exception error)
    {
        if (IsContentError(error))
            RenderSurfaceController.MarkContentError(error);
    }
}

public static class Render3DContent
{
    private static readonly float[] CubeVertices = CreateCube();
    private static readonly uint[] CubeIndices = Enumerable.Range(0, 36).Select(i => (uint)i).ToArray();
    public static IReadOnlyList<GpuTriangleBatch> GetBatches(IRender3DContent? content)
    {
        try
        {
            return content switch
            {
                null => Array.Empty<GpuTriangleBatch>(),
                Mesh3DContent mesh => Array.AsReadOnly(new[] { mesh.Batch }),
                Scene3DContent scene => scene.Batches,
                Scene3DGraph graph => Scene3DFrameCompiler.CompileLegacyUnfiltered(graph),
                Cube3DContent cube => cube.Batches,
                _ => throw new NotSupportedException("Select a session adapter for this engine-owned content.")
            };
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    /// <summary>Resolves batches and view-projection for legacy BasicMesh backends.
    /// For Scene3DGraph this automatically applies double-precision Camera-Relative compilation and frustum culling.</summary>
    public static void ResolveSubmission(IRender3DContent? content, Camera3D camera, float aspect, out IReadOnlyList<GpuTriangleBatch> batches, out Matrix4x4 viewProjection, out Scene3DCompiledFrame? compiledFrame)
    {
        try
        {
            if (camera is null) throw new ArgumentNullException(nameof(camera));
            if (content is Scene3DGraph graph)
            {
                compiledFrame = Scene3DFrameCompiler.Compile(graph, camera, aspect);
                batches = compiledFrame.ToLegacyTriangleBatches();
                viewProjection = compiledFrame.ViewProjection;
                GpuTriangleBatch.ValidateViewProjection(viewProjection);
                return;
            }
            compiledFrame = null;
            batches = GetBatches(content);
            viewProjection = camera.ViewProjection(aspect);
            GpuTriangleBatch.ValidateViewProjection(viewProjection);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }

    /// <summary>Compiles a full multi-primitive <see cref="GpuScene3DSubmission"/> when content is a <see cref="Scene3DGraph"/>
    /// and the target backend supports <see cref="IGpuScene3DSurfaceFeature"/>; otherwise produces legacy batches.</summary>
    public static void ResolveSceneSubmission(
        IRender3DContent? content,
        Camera3D camera,
        float aspect,
        bool supportsSceneSubmission,
        out GpuScene3DSubmission? sceneSubmission,
        out IReadOnlyList<GpuTriangleBatch> legacyBatches,
        out Matrix4x4 viewProjection,
        out Scene3DCompiledFrame? compiledFrame)
    {
        try
        {
            if (camera is null) throw new ArgumentNullException(nameof(camera));
            if (content is Scene3DGraph graph)
            {
                compiledFrame = Scene3DFrameCompiler.Compile(graph, camera, aspect);
                viewProjection = compiledFrame.ViewProjection;
                GpuTriangleBatch.ValidateViewProjection(viewProjection);
                if (supportsSceneSubmission)
                {
                    sceneSubmission = Scene3DSubmissionBuilder.Build(compiledFrame);
                    legacyBatches = Array.Empty<GpuTriangleBatch>();
                }
                else
                {
                    sceneSubmission = null;
                    legacyBatches = compiledFrame.ToLegacyTriangleBatches();
                }
                return;
            }
            compiledFrame = null;
            sceneSubmission = null;
            legacyBatches = GetBatches(content);
            viewProjection = camera.ViewProjection(aspect);
            GpuTriangleBatch.ValidateViewProjection(viewProjection);
        }
        catch (Exception error)
        {
            Scene3DContentError.Mark(error);
            throw;
        }
    }
    private static readonly GpuTriangleBatch CubeBatch = new(CubeVertices, CubeIndices, Matrix4x4.Identity, Vector4.One);
    public static IReadOnlyList<GpuTriangleBatch> Cube(Matrix4x4 world) => Array.AsReadOnly(new[] { CubeBatch.WithWorld(world) });
    private static float[] CreateCube()
    {
        var old = Render3DCubeMesh.CreateVertices();
        var data = new float[36 * 12];
        for (var i = 0; i < 36; i++)
        {
            var o = i * 6;
            var n = i * 12;
            Array.Copy(old, o, data, n, 3);
            Array.Copy(old, o + 3, data, n + 6, 3);
            data[n + 9] = 1;
            data[n + 10] = i % 6 is 1 or 2 or 4 ? 1 : 0;
            data[n + 11] = i % 6 is 2 or 4 or 5 ? 1 : 0;
            var triangle = i - i % 3;
            var a = new Vector3(old[triangle * 6], old[triangle * 6 + 1], old[triangle * 6 + 2]);
            var b = new Vector3(old[(triangle + 1) * 6], old[(triangle + 1) * 6 + 1], old[(triangle + 1) * 6 + 2]);
            var c = new Vector3(old[(triangle + 2) * 6], old[(triangle + 2) * 6 + 1], old[(triangle + 2) * 6 + 2]);
            var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
            data[n + 3] = normal.X;
            data[n + 4] = normal.Y;
            data[n + 5] = normal.Z;
        }

        return data;
    }
}
