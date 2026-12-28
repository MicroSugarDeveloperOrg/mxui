using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

/// <summary>One EGL target and cached GLES2 textures on a dedicated thread. GLSL is compiled
/// once per context (driver-specific binaries are not portable), never per frame.</summary>
public sealed unsafe partial class OpenGlesCompositionPresenter : IGpuCompositionPresenter, IGpuCompositionPresentationStatus, IGpuCompositionFramePacing, IGpuCompositionTreePresenter
{
    private readonly IEglCompositionWindow _window;
    private EglNativeApi? _gl;
    private nint _display, _context, _surface;
    private uint _program, _vertices;
    private int _matrix, _opacity, _flipY, _sourceBgra, _solid;
    private readonly Dictionary<int, uint> _textures = new();
    private int _thread;
    private bool _disposed;
    public string Renderer { get; private set; } = string.Empty;
    public bool LastFramePresented { get; private set; }
    public bool IsRefreshPaced { get; private set; }
    public OpenGlesCompositionPresenter(IEglCompositionWindow window) => _window = window ?? throw new ArgumentNullException(nameof(window));
    public void Initialize(RenderSurfaceInfo info)
    {
        if (_gl is not null) throw new InvalidOperationException("Already initialized."); _thread = Environment.CurrentManagedThreadId;
        try
        {
            var gl = _gl = new(_window);
            _display = gl.PlatformDisplay((_window as IEglPlatformCompositionWindow)?.EglPlatform ?? 0, _window.OpenDisplay());
            if (_display == 0) throw new NotSupportedException("No EGL display.");
            gl.CheckEgl(gl.Initialize(_display, null, null));
            gl.CheckEgl(gl.BindApi(0x30a0)); // EGL_OPENGL_ES_API, explicit per-worker binding.
            int* attributes = stackalloc int[] { 0x3033, 4, 0x3040, 4, 0x3024, 8, 0x3023, 8, 0x3022, 8, 0x3021, 8, 0x3025, 0, 0x3026, 0, 0x3038 };
            int count = 0;
            if (_window is X11CompositionWindow) attributes[11] = 0;
            gl.CheckEgl(gl.ChooseConfig(_display, attributes, null, 0, &count));
            if (count == 0) throw new NotSupportedException("No alpha-capable GLES2 window configuration.");
            var configs = new nint[count]; fixed (nint* list = configs) gl.CheckEgl(gl.ChooseConfig(_display, attributes, list, configs.Length, &count));
            var (config, visual) = SelectConfig(configs.Take(count), VisualOf, _window as IEglVisualFilter);
            var native = _window.CreateWindow(visual, info); int* contextAttributes = stackalloc int[] { 0x3098, 2, 0x3038 };
            _context = gl.CreateContext(_display, config, 0, contextAttributes); if (_context == 0) throw new InvalidOperationException("EGL context creation failed.");
            int* surfaceAttributes = stackalloc int[] { 0x3038 }; _surface = gl.CreateWindowSurface(_display, config, native, surfaceAttributes);
            if (_surface == 0) throw new InvalidOperationException("EGL window surface creation failed.");
            gl.CheckEgl(gl.MakeCurrent(_display, _surface, _surface, _context));
            var interval = (_window as IEglPlatformCompositionWindow)?.SwapInterval ?? 1;
            gl.CheckEgl(gl.SwapInterval(_display, interval)); IsRefreshPaced = interval > 0;
            Renderer = Marshal.PtrToStringAnsi(gl.GetString(0x1f01)) ?? string.Empty;
            RequireHardware(Renderer);
            var vertex = Compile(0x8b31, "attribute vec2 position; uniform mat3 transform; uniform float flipY; varying vec2 uv; void main(){ uv=vec2(position.x,mix(position.y,1.0-position.y,flipY)); vec3 p=transform*vec3(position,1.0); gl_Position=vec4(p.xy,0.0,p.z); }");
            uint fragment = 0;
            try
            {
                fragment = Compile(0x8b30, "precision mediump float; uniform sampler2D pixels; uniform float opacity; uniform float sourceBgra; uniform float solid; varying vec2 uv; void main(){ if(solid>0.5){gl_FragColor=vec4(1.0);}else{vec4 p=texture2D(pixels,uv);gl_FragColor=mix(p,p.bgra,sourceBgra)*opacity;} }");
                _program = gl.CreateProgram(); gl.AttachShader(_program, vertex); gl.AttachShader(_program, fragment);
                var position = Encoding.UTF8.GetBytes("position\0"); fixed (byte* name = position) gl.BindAttribute(_program, 0, name);
                gl.LinkProgram(_program); int linked = 0; gl.GetProgram(_program, 0x8b82, &linked); if (linked == 0) throw new InvalidOperationException("GLES program linking failed.");
            }
            finally { gl.DeleteShader(vertex); if (fragment != 0) gl.DeleteShader(fragment); }
            gl.UseProgram(_program); _matrix = gl.Location(_program, "transform"); _opacity = gl.Location(_program, "opacity"); gl.Uniform1i(gl.Location(_program, "pixels"), 0);
            _flipY = gl.Location(_program, "flipY"); _sourceBgra = gl.Location(_program, "sourceBgra"); _solid = gl.Location(_program, "solid");
            uint buffer = 0; gl.GenBuffers(1, &buffer); _vertices = buffer; gl.BindBuffer(0x8892, _vertices);
            float* quad = stackalloc float[] { 0, 0, 1, 0, 0, 1, 1, 1 }; gl.BufferData(0x8892, 8 * sizeof(float), quad, 0x88e4);
            gl.VertexPointer(0, 2, 0x1406, 0, 0, null); gl.EnableAttribute(0); gl.Enable(0x0be2); gl.BlendFunc(1, 0x0303); gl.ActiveTexture(0x84c0); gl.PixelStore(0x0cf5, 1); gl.CheckGl();
        }
        catch { try { Dispose(); } catch { /* Preserve the initialization failure. */ } throw; }
    }
    /// <summary>No name at all is not a software renderer: the library did not answer, for example because it does not see the
    /// current context.</summary>
    internal static void RequireHardware(string renderer)
    {
        if (renderer.Length == 0)
            throw new NotSupportedException("OpenGL ES returned nothing for the renderer name; its library may not see the current EGL context.");
        if (renderer.IndexOf("llvmpipe", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.IndexOf("softpipe", StringComparison.OrdinalIgnoreCase) >= 0 || renderer.IndexOf("SwiftShader", StringComparison.OrdinalIgnoreCase) >= 0)
            throw new NotSupportedException("Hardware GLES is required; software renderer was not promoted as GPU capability: " + renderer);
    }
    private int VisualOf(nint config)
    { var gl = _gl!; var visual = 0; gl.CheckEgl(gl.GetConfigAttrib(_display, config, 0x302e, &visual)); return visual; }
    /// <summary>The first configuration in EGL's order whose native visual the window can use.</summary>
    internal static (nint Config, int Visual) SelectConfig(IEnumerable<nint> configs, Func<nint, int> visualOf, IEglVisualFilter? filter)
    {
        foreach (var config in configs)
        {
            var visual = visualOf(config);
            if (filter is null || filter.AcceptsVisual(visual)) return (config, visual);
        }
        throw new NotSupportedException(filter?.VisualRequirement ?? "No alpha-capable GLES2 window configuration.");
    }
    private uint Compile(uint kind, string source)
    {
        var gl = _gl!; var shader = gl.CreateShader(kind); var bytes = Encoding.UTF8.GetBytes(source); var length = bytes.Length;
        fixed (byte* text = bytes) { var pointer = text; gl.ShaderSource(shader, 1, &pointer, &length); }
        gl.CompileShader(shader); int okay = 0; gl.GetShader(shader, 0x8b81, &okay);
        if (okay == 0) { gl.DeleteShader(shader); throw new InvalidOperationException("GLES shader compilation failed."); }
        return shader;
    }
    private void Check() { if (_disposed) throw new ObjectDisposedException(nameof(OpenGlesCompositionPresenter)); if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("EGL context belongs to its presentation thread."); }
    public void Resize(RenderSurfaceInfo info)
    {
        Check();
        if (_treeWidth != info.PixelWidth || _treeHeight != info.PixelHeight)
        { ReleaseTreeTargets(); _treeWidth = info.PixelWidth; _treeHeight = info.PixelHeight; }
        _window.Resize(info);
    }
    public void Upload(int id, int width, int height, byte[] pixels)
    {
        Check(); if (pixels.Length != checked(width * height * 4)) throw new ArgumentException("Expected BGRA pixels.");
        var gl = _gl!; uint next = 0; gl.GenTextures(1, &next);
        try
        {
            gl.BindTexture(0x0de1, next); gl.TexParameter(0x0de1, 0x2801, 0x2601); gl.TexParameter(0x0de1, 0x2800, 0x2601);
            gl.TexParameter(0x0de1, 0x2802, 0x812f); gl.TexParameter(0x0de1, 0x2803, 0x812f);
            fixed (byte* data = pixels) gl.TexImage(0x0de1, 0, 0x1908, width, height, 0, 0x1908, 0x1401, data);
            gl.CheckGl(); Remove(id); _textures[id] = next; next = 0;
        }
        finally { if (next != 0) gl.DeleteTextures(1, &next); }
    }
    public void Remove(int id)
    { Check(); if (_textures.TryGetValue(id, out var texture)) { _gl!.DeleteTextures(1, &texture); _textures.Remove(id); } }
    public void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info)
    {
        Check(); LastFramePresented = false;
        var clipped = _window as IEglClippedCompositionWindow; var cx = 0; var cy = 0; var cw = info.PixelWidth; var ch = info.PixelHeight;
        if (clipped is not null)
        {
            clipped.BeforePresent(); clipped.GetPixelClip(info, out cx, out cy, out cw, out ch);
            if (cw == 0 || ch == 0) return; // Unmapped by the native lease; do not wait for an off-screen Wayland frame callback.
        }
        var gl = _gl!; gl.BindFramebuffer(0x8d40, 0); gl.Disable(0x0b90); gl.Uniform1f(_flipY, 0); gl.Uniform1f(_sourceBgra, 1); gl.Uniform1f(_solid, 0);
        gl.Disable(0x0c11); gl.Viewport(0, 0, info.PixelWidth, info.PixelHeight); gl.ClearColor(0, 0, 0, _window is X11CompositionWindow ? 1 : 0); gl.Clear(0x4000);
        DrawBackdrop(info);
        if (clipped is not null) { gl.Enable(0x0c11); gl.Scissor(cx, info.PixelHeight - cy - ch, cw, ch); }
        float* matrix = stackalloc float[9]; matrix[2] = matrix[5] = 0; matrix[8] = 1;
        if (info.LogicalSize.Width > 0 && info.LogicalSize.Height > 0)
            for (var i = 0; i < count; i++)
            {
                var f = layers[i]; if (!_textures.TryGetValue(f.Id, out var texture)) continue;
                if (f.IsProjected)
                {
                    // The homography's third row is the clip-space w: the GPU divides and samples perspective-correctly.
                    GpuCompositionLayerFrame.ClipMatrix(f.LayerTransform, new Rect(0, 0, f.Bounds.Width, f.Bounds.Height), info.LogicalSize, new Span<float>(matrix, 9));
                    gl.UniformMatrix(_matrix, 1, 0, matrix); gl.Uniform1f(_opacity, (float)f.Opacity); gl.BindTexture(0x0de1, texture); gl.Draw(5, 0, 4);
                    matrix[2] = matrix[5] = 0; matrix[8] = 1; continue;
                }
                var x = 2 / info.LogicalSize.Width; var y = -2 / info.LogicalSize.Height; var c = Math.Cos(f.RotationAngle); var s = Math.Sin(f.RotationAngle);
                matrix[0] = (float)(x * c * f.ScaleX * f.Bounds.Width); matrix[1] = (float)(y * s * f.ScaleX * f.Bounds.Width);
                matrix[3] = (float)(-x * s * f.ScaleY * f.Bounds.Height); matrix[4] = (float)(y * c * f.ScaleY * f.Bounds.Height);
                matrix[6] = (float)(x * (f.Bounds.X + f.OffsetX) - 1); matrix[7] = (float)(y * (f.Bounds.Y + f.OffsetY) + 1);
                gl.UniformMatrix(_matrix, 1, 0, matrix); gl.Uniform1f(_opacity, (float)f.Opacity); gl.BindTexture(0x0de1, texture); gl.Draw(5, 0, 4);
            }
        Swap();
        LastFramePresented = true; clipped?.AfterPresent();
    }
    public void Dispose()
    {
        if (_disposed) return; _disposed = true; var gl = _gl;
        try
        {
            if (gl is not null)
            {
                if (_context != 0 && _surface != 0 && gl.MakeCurrent(_display, _surface, _surface, _context) != 0)
                { ReleaseTreeTargets(); foreach (var owned in _textures.Values) { var texture = owned; gl.DeleteTextures(1, &texture); } if (_program != 0) gl.DeleteProgram(_program); if (_vertices != 0) { var buffer = _vertices; gl.DeleteBuffers(1, &buffer); } }
                if (_display != 0)
                {
                    gl.MakeCurrent(_display, 0, 0, 0); if (_surface != 0) gl.DestroySurface(_display, _surface); if (_context != 0) gl.DestroyContext(_display, _context);
                    // eglGetDisplay is shared on Android: do NOT eglTerminate another host's display.
                    // Context/surface are ours; release only this thread's EGL binding.
                    if ((_window as IEglPlatformCompositionWindow)?.OwnsEglDisplay ?? !_window.IsAndroid) gl.Terminate(_display);
                    gl.ReleaseThread();
                }
            }
        }
        finally { try { _window.Dispose(); } finally { gl?.Dispose(); _gl = null; _textures.Clear(); } }
    }
}
