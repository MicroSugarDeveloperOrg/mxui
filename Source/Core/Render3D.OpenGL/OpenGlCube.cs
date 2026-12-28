using System.Runtime.InteropServices;
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
/// <summary>Compatibility name for the indexed GL/GLES basic-mesh presenter.</summary>
public sealed unsafe class OpenGlCube : IDisposable, IGpuMeshDiagnosticsFeature
{
    private readonly GlApi _gl;
    private readonly GlTrianglePipeline _pipeline;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private bool _disposed;
    public string Renderer { get; }
    public GpuMeshUploadDiagnostics MeshDiagnostics => _pipeline.Diagnostics;
    public OpenGlCube(bool gles = false)
    {
        _gl = new(null, gles);
        try {
            Renderer = Marshal.PtrToStringAnsi(_gl.GetString(0x1f01)) ?? "";
            if (Renderer.Length == 0 || new[] { "GDI Generic", "llvmpipe", "softpipe", "SwiftShader" }.Any(s => Renderer.Contains(s, StringComparison.OrdinalIgnoreCase))) throw new NotSupportedException("Hardware GL context unavailable: " + Renderer);
            var state = new GlBorrowedState(_gl); try { _pipeline = new(_gl); } finally { state.Restore(); }
        } catch { _gl.Dispose(); throw; }
    }
    public void Draw(NativeRender3DFrame? frame, int width, int height)
    {
        if (_disposed || _thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the owning GL context thread.");
        if (width <= 0 || height <= 0) return;
        var state = new GlBorrowedState(_gl);
        try {
            if (frame?.SceneSubmission is { } sceneSubmission)
            {
                _pipeline.DrawScene(state.Framebuffer, width, height, sceneSubmission, frame.Transparent);
            }
            else
            {
                var batches = frame?.Batches ?? Array.Empty<GpuTriangleBatch>();
                if (frame is { HasContent: true } && batches.Count == 0) batches = Render3DContent.Cube(System.Numerics.Matrix4x4.Identity);
                _pipeline.Draw(state.Framebuffer, width, height, batches, frame?.ViewProjection ?? System.Numerics.Matrix4x4.Identity, frame?.Transparent != false);
            }
        } finally { state.Restore(); }
    }
    public void Abandon() { if (_disposed) return; _pipeline.Abandon(); _gl.Dispose(); _disposed = true; }
    public void Dispose() { if (_disposed) return; if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Release on the GL thread."); _pipeline.Dispose(); _gl.Dispose(); _disposed = true; }
    public static float[] CubeMesh() => Render3DCubeMesh.CreateVertices();
}
