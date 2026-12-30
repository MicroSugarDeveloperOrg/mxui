using System.Runtime.InteropServices;
using System.Text;

#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif

// Function pointers rather than reflection/delegates at runtime; the host owns
// the current native context. No GTK, Cairo, Pango, Skia or Render3D references.
internal sealed unsafe class GlApi : IDisposable
{
    private nint _library;
    private readonly List<nint> _procedureLibraries = new();
    private nint _eglLibrary, _getGlxProcedure, _getEglProcedure;
    private readonly bool _androidLibrary;
    [DllImport("libdl.so")] private static extern nint dlopen(string filename, int flags);
    [DllImport("libdl.so")] private static extern nint dlsym(nint library, string name);
    [DllImport("libdl.so")] private static extern int dlclose(nint library);
    private readonly Func<string, nint>? _resolver;
    internal delegate* unmanaged<uint,uint,nint> FenceSync;
    internal delegate* unmanaged<nint,uint,ulong,void> WaitSync;
    internal delegate* unmanaged<nint,void> DeleteSync;
    internal delegate* unmanaged<void> Flush;
    internal delegate* unmanaged<uint, nint> GetString;
    internal delegate* unmanaged<uint> GetError;
    internal delegate* unmanaged<uint, int*, void> GetIntegerv;
    internal delegate* unmanaged<uint, byte*, void> GetBooleanv;
    internal delegate* unmanaged<uint, float*, void> GetFloatv;
    internal delegate* unmanaged<uint, byte> IsEnabled;
    internal delegate* unmanaged<uint, uint> CreateShader;
    internal delegate* unmanaged<uint, int, byte**, int*, void> ShaderSource;
    internal delegate* unmanaged<uint, void> CompileShader;
    internal delegate* unmanaged<uint, uint, int*, void> GetShaderiv;
    internal delegate* unmanaged<uint, int, int*, byte*, void> GetShaderInfoLog;
    internal delegate* unmanaged<uint, void> DeleteShader;
    internal delegate* unmanaged<uint> CreateProgram;
    internal delegate* unmanaged<uint, uint, void> AttachShader;
    internal delegate* unmanaged<uint, void> LinkProgram;
    internal delegate* unmanaged<uint, uint, int*, void> GetProgramiv;
    internal delegate* unmanaged<uint, int, int*, byte*, void> GetProgramInfoLog;
    internal delegate* unmanaged<uint, void> DeleteProgram;
    internal delegate* unmanaged<uint, void> UseProgram;
    internal delegate* unmanaged<uint, byte*, int> GetUniformLocation;
    internal delegate* unmanaged<int, int, void> Uniform1i;
    internal delegate* unmanaged<int, float, void> Uniform1f;
    internal delegate* unmanaged<int, float, float, void> Uniform2f;
    internal delegate* unmanaged<int, float, float, float, float, void> Uniform4f;
    internal delegate* unmanaged<int, int, float*, void> Uniform1fv;
    internal delegate* unmanaged<int, int, float*, void> Uniform4fv;
    internal delegate* unmanaged<int, int, byte, float*, void> UniformMatrix4fv;
    internal delegate* unmanaged<uint, int, uint, void*, void> DrawElements;
    internal delegate* unmanaged<uint, int, uint, void*, int, void> DrawElementsInstanced;
    internal delegate* unmanaged<uint, uint, void> VertexAttribDivisor;
    internal delegate* unmanaged<uint, void> CullFace;
    internal delegate* unmanaged<float, float, void> PolygonOffset;
    internal delegate* unmanaged<float, void> LineWidth;
    internal delegate* unmanaged<uint, void> DepthFunc;
    internal delegate* unmanaged<byte, void> DepthMask;
    internal delegate* unmanaged<float, void> ClearDepthf;
    internal delegate* unmanaged<double, void> ClearDepth;
    internal delegate* unmanaged<int, uint*, void> GenBuffers;
    internal delegate* unmanaged<int, uint*, void> DeleteBuffers;
    internal delegate* unmanaged<uint, uint, void> BindBuffer;
    internal delegate* unmanaged<uint, nint, void*, uint, void> BufferData;
    internal delegate* unmanaged<int, uint*, void> GenVertexArrays;
    internal delegate* unmanaged<int, uint*, void> DeleteVertexArrays;
    internal delegate* unmanaged<uint, void> BindVertexArray;
    internal delegate* unmanaged<uint, void> EnableVertexAttribArray;
    internal delegate* unmanaged<uint, int, uint, byte, int, void*, void> VertexAttribPointer;
    internal delegate* unmanaged<uint, void> Enable;
    internal delegate* unmanaged<uint, void> Disable;
    internal delegate* unmanaged<uint, uint, void> PolygonMode;
    internal delegate* unmanaged<byte, byte, byte, byte, void> ColorMask;
    internal delegate* unmanaged<int, int, int, int, void> Viewport;
    internal delegate* unmanaged<int, int, int, int, void> Scissor;
    internal delegate* unmanaged<float, float, float, float, void> ClearColor;
    internal delegate* unmanaged<int, void> ClearStencil;
    internal delegate* unmanaged<uint, void> Clear;
    internal delegate* unmanaged<uint, int, int, void> DrawArrays;
    internal delegate* unmanaged<uint, uint, uint, uint, void> BlendFuncSeparate;
    internal delegate* unmanaged<uint, uint, void> BlendEquationSeparate;
    internal delegate* unmanaged<uint, uint, void> StencilMaskSeparate;
    internal delegate* unmanaged<uint, uint, int, uint, void> StencilFuncSeparate;
    internal delegate* unmanaged<uint, uint, uint, uint, void> StencilOpSeparate;
    internal delegate* unmanaged<int, uint*, void> GenTextures;
    internal delegate* unmanaged<int, uint*, void> DeleteTextures;
    internal delegate* unmanaged<uint, void> ActiveTexture;
    internal delegate* unmanaged<uint, uint, void> BindTexture;
    internal delegate* unmanaged<uint, uint, int, void> TexParameteri;
    internal delegate* unmanaged<uint, int, void> PixelStorei;
    internal delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TexImage2D;
    internal delegate* unmanaged<int, int, int, int, uint, uint, void*, void> ReadPixels;
    internal delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TexSubImage2D;
    internal delegate* unmanaged<uint, uint, void> BindSampler;
    internal delegate* unmanaged<int, uint*, void> GenFramebuffers;
    internal delegate* unmanaged<int, uint*, void> DeleteFramebuffers;
    internal delegate* unmanaged<uint, uint, void> BindFramebuffer;
    internal delegate* unmanaged<uint, uint, uint, uint, int, void> FramebufferTexture2D;
    internal delegate* unmanaged<uint, uint> CheckFramebufferStatus;
    internal delegate* unmanaged<uint, void> DrawBuffer;
    internal delegate* unmanaged<uint, void> ReadBuffer;
    internal delegate* unmanaged<int, uint*, void> DrawBuffers;
    internal delegate* unmanaged<int, uint*, void> GenRenderbuffers;
    internal delegate* unmanaged<int, uint*, void> DeleteRenderbuffers;
    internal delegate* unmanaged<uint, uint, void> BindRenderbuffer;
    internal delegate* unmanaged<uint, uint, int, int, void> RenderbufferStorage;
    internal delegate* unmanaged<uint, uint, uint, uint, void> FramebufferRenderbuffer;
    [DllImport("opengl32.dll")] private static extern nint wglGetProcAddress(string name);
    internal bool IsEs { get; }
    internal GlApi(Func<string, nint>? resolver, bool? openGles = null)
    {
#if MXUI_GLES
        IsEs = openGles ?? true;
#else
        IsEs = openGles ?? OperatingSystem.IsAndroid();
#endif
        _resolver = resolver;
        if (resolver is null)
        {
            var libraries = IsEs
                ? (OperatingSystem.IsWindows() ? new[] { "libGLESv2.dll" } : new[] { "libGLESv2.so.2", "libGLESv3.so", "libGLESv2.so" })
                : (OperatingSystem.IsWindows() ? new[] { "opengl32.dll" } :
                    OperatingSystem.IsMacOS() ? new[] { "/System/Library/Frameworks/OpenGL.framework/OpenGL" } : new[] { "libOpenGL.so.0", "libGL.so.1" });
            _androidLibrary = OperatingSystem.IsAndroid();
            if (_androidLibrary) _library = dlopen("libGLESv2.so", 2);
            else foreach (var library in libraries) if (NativeLibrary.TryLoad(library, out _library)) break;
            if (_library == 0) throw new NotSupportedException("Native GL function library is unavailable.");
            // GLVND separates core dispatch (libOpenGL) from GLX/EGL procedure
            // discovery. Skia asks for more extension functions than Load below.
            // Keep every provider loaded for as long as its returned pointers live.
            if (OperatingSystem.IsLinux())
            {
                LoadProcedureProvider(new[] { "libGLX.so.0", "libGL.so.1" }, "glXGetProcAddressARB", ref _getGlxProcedure);
                if (_getGlxProcedure == 0) LoadProcedureProvider(new[] { "libGLX.so.0", "libGL.so.1" }, "glXGetProcAddress", ref _getGlxProcedure);
                _eglLibrary = LoadProcedureProvider(new[] { "libEGL.so.1", "libEGL.so" }, "eglGetProcAddress", ref _getEglProcedure);
            }
        }
        try { Load(); } catch { Dispose(); throw; }
    }
    internal nint Resolve(string name)
    {
        try { return Address(name); } catch (EntryPointNotFoundException) { return 0; }
    }
    private nint LoadProcedureProvider(string[] libraries, string symbol, ref nint procedure)
    {
        foreach (var library in libraries)
        {
            if (!NativeLibrary.TryLoad(library, out var handle)) continue;
            if (NativeLibrary.TryGetExport(handle, symbol, out procedure))
            {
                _procedureLibraries.Add(handle);
                return handle;
            }
            NativeLibrary.Free(handle);
        }
        return 0;
    }
    private static nint GetProcedure(nint resolver, string name)
    {
        if (resolver == 0) return 0;
        var bytes = Encoding.ASCII.GetBytes(name + '\0');
        fixed (byte* pointer = bytes) return ((delegate* unmanaged<byte*, nint>)resolver)(pointer);
    }
    private nint Address(string name)
    {
        var address = _resolver?.Invoke(name) ?? 0;
        if (address == 0) address = GetNativeProcedure(name);
        if (address == 0 || address == 1 || address == 2 || address == 3 || address == -1)
            throw new EntryPointNotFoundException(name);
        return address;
    }

    private nint GetNativeProcedure(string name)
    {
        var linux = OperatingSystem.IsLinux();
        // GLX can return a non-null OpenGL dispatch stub for an EGL name.
        // Core EGL entry points belong to libEGL, even with desktop GL current.
        if (linux && name.StartsWith("egl", StringComparison.Ordinal))
            return _eglLibrary != 0 && NativeLibrary.TryGetExport(_eglLibrary, name, out var egl)
                ? egl : GetProcedure(_getEglProcedure, name);

        if (_androidLibrary) return dlsym(_library, name);
        nint address = 0;
        if (_library != 0 && !NativeLibrary.TryGetExport(_library, name, out address))
        {
            if (OperatingSystem.IsWindows()) address = wglGetProcAddress(name);
            else if (NativeLibrary.TryGetExport(_library, "glXGetProcAddressARB", out var get))
                address = GetProcedure(get, name);
        }
        if (address == 0 && linux)
        {
            // Prefer EGL for GLES and GLX for desktop GL, but GLVND's dispatch
            // also supports desktop contexts created through EGL on Wayland.
            address = GetProcedure(IsEs ? _getEglProcedure : _getGlxProcedure, name);
            if (address == 0) address = GetProcedure(IsEs ? _getGlxProcedure : _getEglProcedure, name);
        }
        return address;
    }
    private void Load()
    {
        FenceSync = (delegate* unmanaged<uint,uint,nint>)Address("glFenceSync");
        WaitSync = (delegate* unmanaged<nint,uint,ulong,void>)Address("glWaitSync");
        DeleteSync = (delegate* unmanaged<nint,void>)Address("glDeleteSync");
        Flush = (delegate* unmanaged<void>)Address("glFlush");
        GetString = (delegate* unmanaged<uint, nint>)Address("glGetString");
        GetError = (delegate* unmanaged<uint>)Address("glGetError");
        GetIntegerv = (delegate* unmanaged<uint, int*, void>)Address("glGetIntegerv");
        GetBooleanv = (delegate* unmanaged<uint, byte*, void>)Address("glGetBooleanv");
        GetFloatv = (delegate* unmanaged<uint, float*, void>)Address("glGetFloatv");
        IsEnabled = (delegate* unmanaged<uint, byte>)Address("glIsEnabled");
        CreateShader = (delegate* unmanaged<uint, uint>)Address("glCreateShader");
        ShaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)Address("glShaderSource");
        CompileShader = (delegate* unmanaged<uint, void>)Address("glCompileShader");
        GetShaderiv = (delegate* unmanaged<uint, uint, int*, void>)Address("glGetShaderiv");
        GetShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Address("glGetShaderInfoLog");
        DeleteShader = (delegate* unmanaged<uint, void>)Address("glDeleteShader");
        CreateProgram = (delegate* unmanaged<uint>)Address("glCreateProgram");
        AttachShader = (delegate* unmanaged<uint, uint, void>)Address("glAttachShader");
        LinkProgram = (delegate* unmanaged<uint, void>)Address("glLinkProgram");
        GetProgramiv = (delegate* unmanaged<uint, uint, int*, void>)Address("glGetProgramiv");
        GetProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Address("glGetProgramInfoLog");
        DeleteProgram = (delegate* unmanaged<uint, void>)Address("glDeleteProgram");
        UseProgram = (delegate* unmanaged<uint, void>)Address("glUseProgram");
        GetUniformLocation = (delegate* unmanaged<uint, byte*, int>)Address("glGetUniformLocation");
        Uniform1i = (delegate* unmanaged<int, int, void>)Address("glUniform1i");
        Uniform1f = (delegate* unmanaged<int, float, void>)Address("glUniform1f");
        Uniform2f = (delegate* unmanaged<int, float, float, void>)Address("glUniform2f");
        Uniform4f = (delegate* unmanaged<int, float, float, float, float, void>)Address("glUniform4f");
        Uniform1fv = (delegate* unmanaged<int, int, float*, void>)Address("glUniform1fv");
        Uniform4fv = (delegate* unmanaged<int, int, float*, void>)Address("glUniform4fv");
        UniformMatrix4fv = (delegate* unmanaged<int, int, byte, float*, void>)Address("glUniformMatrix4fv");
        DrawElements = (delegate* unmanaged<uint, int, uint, void*, void>)Address("glDrawElements");
        DrawElementsInstanced = (delegate* unmanaged<uint, int, uint, void*, int, void>)Resolve("glDrawElementsInstanced");
        VertexAttribDivisor = (delegate* unmanaged<uint, uint, void>)Resolve("glVertexAttribDivisor");
        CullFace = (delegate* unmanaged<uint, void>)Resolve("glCullFace");
        PolygonOffset = (delegate* unmanaged<float, float, void>)Resolve("glPolygonOffset");
        LineWidth = (delegate* unmanaged<float, void>)Resolve("glLineWidth");
        DepthFunc = (delegate* unmanaged<uint, void>)Address("glDepthFunc");
        DepthMask = (delegate* unmanaged<byte, void>)Address("glDepthMask");
        if (IsEs) ClearDepthf = (delegate* unmanaged<float, void>)Address("glClearDepthf");
        else ClearDepth = (delegate* unmanaged<double, void>)Address("glClearDepth");
        GenBuffers = (delegate* unmanaged<int, uint*, void>)Address("glGenBuffers");
        DeleteBuffers = (delegate* unmanaged<int, uint*, void>)Address("glDeleteBuffers");
        BindBuffer = (delegate* unmanaged<uint, uint, void>)Address("glBindBuffer");
        BufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)Address("glBufferData");
        GenVertexArrays = (delegate* unmanaged<int, uint*, void>)Address("glGenVertexArrays");
        DeleteVertexArrays = (delegate* unmanaged<int, uint*, void>)Address("glDeleteVertexArrays");
        BindVertexArray = (delegate* unmanaged<uint, void>)Address("glBindVertexArray");
        EnableVertexAttribArray = (delegate* unmanaged<uint, void>)Address("glEnableVertexAttribArray");
        VertexAttribPointer = (delegate* unmanaged<uint, int, uint, byte, int, void*, void>)Address("glVertexAttribPointer");
        Enable = (delegate* unmanaged<uint, void>)Address("glEnable");
        Disable = (delegate* unmanaged<uint, void>)Address("glDisable");
        if (!IsEs) PolygonMode = (delegate* unmanaged<uint, uint, void>)Address("glPolygonMode");
        ColorMask = (delegate* unmanaged<byte, byte, byte, byte, void>)Address("glColorMask");
        Viewport = (delegate* unmanaged<int, int, int, int, void>)Address("glViewport");
        Scissor = (delegate* unmanaged<int, int, int, int, void>)Address("glScissor");
        ClearColor = (delegate* unmanaged<float, float, float, float, void>)Address("glClearColor");
        ClearStencil = (delegate* unmanaged<int, void>)Address("glClearStencil");
        Clear = (delegate* unmanaged<uint, void>)Address("glClear");
        DrawArrays = (delegate* unmanaged<uint, int, int, void>)Address("glDrawArrays");
        BlendFuncSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)Address("glBlendFuncSeparate");
        BlendEquationSeparate = (delegate* unmanaged<uint, uint, void>)Address("glBlendEquationSeparate");
        StencilMaskSeparate = (delegate* unmanaged<uint, uint, void>)Address("glStencilMaskSeparate");
        StencilFuncSeparate = (delegate* unmanaged<uint, uint, int, uint, void>)Address("glStencilFuncSeparate");
        StencilOpSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)Address("glStencilOpSeparate");
        GenTextures = (delegate* unmanaged<int, uint*, void>)Address("glGenTextures");
        DeleteTextures = (delegate* unmanaged<int, uint*, void>)Address("glDeleteTextures");
        ActiveTexture = (delegate* unmanaged<uint, void>)Address("glActiveTexture");
        BindTexture = (delegate* unmanaged<uint, uint, void>)Address("glBindTexture");
        TexParameteri = (delegate* unmanaged<uint, uint, int, void>)Address("glTexParameteri");
        PixelStorei = (delegate* unmanaged<uint, int, void>)Address("glPixelStorei");
        TexImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Address("glTexImage2D");
        ReadPixels = (delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)Address("glReadPixels");
        TexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Address("glTexSubImage2D");
        BindSampler = (delegate* unmanaged<uint, uint, void>)Address("glBindSampler");
        GenFramebuffers = (delegate* unmanaged<int, uint*, void>)Address("glGenFramebuffers");
        DeleteFramebuffers = (delegate* unmanaged<int, uint*, void>)Address("glDeleteFramebuffers");
        BindFramebuffer = (delegate* unmanaged<uint, uint, void>)Address("glBindFramebuffer");
        FramebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>)Address("glFramebufferTexture2D");
        CheckFramebufferStatus = (delegate* unmanaged<uint, uint>)Address("glCheckFramebufferStatus");
        DrawBuffer = (delegate* unmanaged<uint, void>)Resolve("glDrawBuffer");
        ReadBuffer = (delegate* unmanaged<uint, void>)Resolve("glReadBuffer");
        DrawBuffers = (delegate* unmanaged<int, uint*, void>)Resolve("glDrawBuffers");
        GenRenderbuffers = (delegate* unmanaged<int, uint*, void>)Address("glGenRenderbuffers");
        DeleteRenderbuffers = (delegate* unmanaged<int, uint*, void>)Address("glDeleteRenderbuffers");
        BindRenderbuffer = (delegate* unmanaged<uint, uint, void>)Address("glBindRenderbuffer");
        RenderbufferStorage = (delegate* unmanaged<uint, uint, int, int, void>)Address("glRenderbufferStorage");
        FramebufferRenderbuffer = (delegate* unmanaged<uint, uint, uint, uint, void>)Address("glFramebufferRenderbuffer");
    }
    internal int Integer(uint name) { int result; GetIntegerv(name, &result); return result; }
    internal int Location(uint program, string name)
    {
        var bytes = Encoding.ASCII.GetBytes(name + '\0');
        fixed (byte* p = bytes) return GetUniformLocation(program, p);
    }
    internal void CheckError()
    {
        var error = GetError();
        if (error != 0) throw new InvalidOperationException($"OpenGL drawing failed: 0x{error:x}.");
    }
    internal bool HasParallelCompile()
    {
        var get = (delegate* unmanaged<uint, uint, nint>)Resolve("glGetStringi");
        if (get == null) return false;
        int count = Integer(0x821d);
        for (uint i = 0; i < count; i++)
            if (Marshal.PtrToStringAnsi(get(0x1f03, i)) == "GL_KHR_parallel_shader_compile") return true;
        return false;
    }

    internal bool LinkComplete(uint program)
    {
        int done;
        GetProgramiv(program, 0x91b1, &done); // GL_COMPLETION_STATUS_KHR
        if (done == 0) return false;
        CheckLink(program);
        return true;
    }

    private void CheckLink(uint program)
    {
        int okay;
        GetProgramiv(program, 0x8b82, &okay);
        if (okay == 0) throw new InvalidOperationException("OpenGL link: " + Log(program, false));
    }

    internal uint Program(string vertex, string fragment, bool defer = false)
    {
        var vs = Shader(0x8b31, vertex, defer); uint fs = 0, program = 0;
        try
        {
            fs = Shader(0x8b30, fragment, defer); program = CreateProgram();
            if (program == 0) throw new InvalidOperationException("OpenGL program allocation failed.");
            AttachShader(program, vs); AttachShader(program, fs); LinkProgram(program);
            if (!defer) CheckLink(program);
            return program;
        }
        catch { if (program != 0) DeleteProgram(program); throw; }
        finally { DeleteShader(vs); if (fs != 0) DeleteShader(fs); }
    }
    private uint Shader(uint type, string source, bool defer)
    {
        var shader = CreateShader(type);
        if (shader == 0) throw new InvalidOperationException("OpenGL shader allocation failed.");
        try
        {
            var bytes = Encoding.UTF8.GetBytes(source); var length = bytes.Length;
            fixed (byte* p = bytes) { var text = p; ShaderSource(shader, 1, &text, &length); }
            CompileShader(shader);
            if (defer) return shader;
            int okay; GetShaderiv(shader, 0x8b81, &okay);
            if (okay == 0) throw new InvalidOperationException("OpenGL compile: " + Log(shader, true));
            return shader;
        }
        catch { DeleteShader(shader); throw; }
    }
    private string Log(uint handle, bool shader)
    {
        var bytes = new byte[4096]; int length;
        fixed (byte* p = bytes)
        {
            if (shader) GetShaderInfoLog(handle, bytes.Length, &length, p);
            else GetProgramInfoLog(handle, bytes.Length, &length, p);
        }
        return Encoding.UTF8.GetString(bytes, 0, Math.Clamp(length, 0, bytes.Length));
    }
    public void Dispose()
    {
        foreach (var handle in _procedureLibraries) NativeLibrary.Free(handle);
        _procedureLibraries.Clear(); _eglLibrary = _getGlxProcedure = _getEglProcedure = 0;
        if (_library == 0) return;
        if (_androidLibrary) dlclose(_library);
        else
        NativeLibrary.Free(_library);
        _library = 0;
    }
}
