using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

// System EGL/GLES loader. Symbol names are fixed, signatures are compile-time function pointers.
// No type reflection, hidden Android APIs or per-frame delegate/interop object construction.
internal sealed unsafe class EglNativeApi : IDisposable
{
    private readonly bool _android;
    private nint _egl, _gles;
    [DllImport("libdl.so.2", EntryPoint = "dlopen")] private static extern nint OpenLinux(string name, int flags);
    [DllImport("libdl.so.2", EntryPoint = "dlsym")] private static extern nint SymbolLinux(nint library, string name);
    [DllImport("libdl.so.2", EntryPoint = "dlclose")] private static extern int CloseLinux(nint library);
    [DllImport("libdl.so", EntryPoint = "dlopen")] private static extern nint OpenAndroid(string name, int flags);
    [DllImport("libdl.so", EntryPoint = "dlsym")] private static extern nint SymbolAndroid(nint library, string name);
    [DllImport("libdl.so", EntryPoint = "dlclose")] private static extern int CloseAndroid(nint library);
    internal static string GlesLibrary(IEglCompositionWindow window) =>
        (window as IEglLibraryCompositionWindow)?.GlesLibrary ?? (window.IsAndroid ? "libGLESv2.so" : "libGLESv2.so.2");
    internal EglNativeApi(IEglCompositionWindow window)
    {
        var android = window.IsAndroid;
        var gles = GlesLibrary(window);
        _android = android;
        try
        {
            _egl = android ? OpenAndroid("libEGL.so", 2) : OpenLinux("libEGL.so.1", 2);
            _gles = android ? OpenAndroid(gles, 2) : OpenLinux(gles, 2);
            if (_egl == 0 || _gles == 0) throw new NotSupportedException("System EGL/OpenGL ES libraries are unavailable.");
            GetDisplay = (delegate* unmanaged[Cdecl]<nint, nint>)E("eglGetDisplay");
            GetProcAddress = (delegate* unmanaged[Cdecl]<byte*, nint>)E("eglGetProcAddress");
            Initialize = (delegate* unmanaged[Cdecl]<nint, int*, int*, int>)E("eglInitialize");
            BindApi = (delegate* unmanaged[Cdecl]<uint, int>)E("eglBindAPI");
            ChooseConfig = (delegate* unmanaged[Cdecl]<nint, int*, nint*, int, int*, int>)E("eglChooseConfig");
            GetConfigAttrib = (delegate* unmanaged[Cdecl]<nint, nint, int, int*, int>)E("eglGetConfigAttrib");
            CreateContext = (delegate* unmanaged[Cdecl]<nint, nint, nint, int*, nint>)E("eglCreateContext");
            CreateWindowSurface = (delegate* unmanaged[Cdecl]<nint, nint, nint, int*, nint>)E("eglCreateWindowSurface");
            MakeCurrent = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, int>)E("eglMakeCurrent");
            SwapInterval = (delegate* unmanaged[Cdecl]<nint, int, int>)E("eglSwapInterval");
            SwapBuffers = (delegate* unmanaged[Cdecl]<nint, nint, int>)E("eglSwapBuffers");
            DestroySurface = (delegate* unmanaged[Cdecl]<nint, nint, int>)E("eglDestroySurface");
            DestroyContext = (delegate* unmanaged[Cdecl]<nint, nint, int>)E("eglDestroyContext");
            Terminate = (delegate* unmanaged[Cdecl]<nint, int>)E("eglTerminate");
            ReleaseThread = (delegate* unmanaged[Cdecl]<int>)E("eglReleaseThread");
            EglError = (delegate* unmanaged[Cdecl]<int>)E("eglGetError");
            GlError = (delegate* unmanaged[Cdecl]<uint>)G("glGetError");
            GetString = (delegate* unmanaged[Cdecl]<uint, nint>)G("glGetString");
            CreateShader = (delegate* unmanaged[Cdecl]<uint, uint>)G("glCreateShader");
            ShaderSource = (delegate* unmanaged[Cdecl]<uint, int, byte**, int*, void>)G("glShaderSource");
            CompileShader = (delegate* unmanaged[Cdecl]<uint, void>)G("glCompileShader");
            GetShader = (delegate* unmanaged[Cdecl]<uint, uint, int*, void>)G("glGetShaderiv");
            DeleteShader = (delegate* unmanaged[Cdecl]<uint, void>)G("glDeleteShader");
            CreateProgram = (delegate* unmanaged[Cdecl]<uint>)G("glCreateProgram");
            AttachShader = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glAttachShader");
            BindAttribute = (delegate* unmanaged[Cdecl]<uint, uint, byte*, void>)G("glBindAttribLocation");
            LinkProgram = (delegate* unmanaged[Cdecl]<uint, void>)G("glLinkProgram");
            GetProgram = (delegate* unmanaged[Cdecl]<uint, uint, int*, void>)G("glGetProgramiv");
            DeleteProgram = (delegate* unmanaged[Cdecl]<uint, void>)G("glDeleteProgram");
            UseProgram = (delegate* unmanaged[Cdecl]<uint, void>)G("glUseProgram");
            UniformLocation = (delegate* unmanaged[Cdecl]<uint, byte*, int>)G("glGetUniformLocation");
            Uniform1i = (delegate* unmanaged[Cdecl]<int, int, void>)G("glUniform1i");
            Uniform1f = (delegate* unmanaged[Cdecl]<int, float, void>)G("glUniform1f");
            UniformMatrix = (delegate* unmanaged[Cdecl]<int, int, byte, float*, void>)G("glUniformMatrix3fv");
            GenBuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glGenBuffers");
            DeleteBuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glDeleteBuffers");
            BindBuffer = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glBindBuffer");
            BufferData = (delegate* unmanaged[Cdecl]<uint, nint, void*, uint, void>)G("glBufferData");
            VertexPointer = (delegate* unmanaged[Cdecl]<uint, int, uint, byte, int, void*, void>)G("glVertexAttribPointer");
            EnableAttribute = (delegate* unmanaged[Cdecl]<uint, void>)G("glEnableVertexAttribArray");
            GenTextures = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glGenTextures");
            DeleteTextures = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glDeleteTextures");
            BindTexture = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glBindTexture");
            TexParameter = (delegate* unmanaged[Cdecl]<uint, uint, int, void>)G("glTexParameteri");
            SubImage = (delegate* unmanaged[Cdecl]<uint, int, int, int, int, int, uint, uint, void*, void>)G("glTexSubImage2D");
            Finish = (delegate* unmanaged[Cdecl]<void>)G("glFinish");
            TexImage = (delegate* unmanaged[Cdecl]<uint, int, int, int, int, int, uint, uint, void*, void>)G("glTexImage2D");
            ActiveTexture = (delegate* unmanaged[Cdecl]<uint, void>)G("glActiveTexture");
            PixelStore = (delegate* unmanaged[Cdecl]<uint, int, void>)G("glPixelStorei");
            Viewport = (delegate* unmanaged[Cdecl]<int, int, int, int, void>)G("glViewport");
            ClearColor = (delegate* unmanaged[Cdecl]<float, float, float, float, void>)G("glClearColor");
            Clear = (delegate* unmanaged[Cdecl]<uint, void>)G("glClear");
            Enable = (delegate* unmanaged[Cdecl]<uint, void>)G("glEnable");
            Disable = (delegate* unmanaged[Cdecl]<uint, void>)G("glDisable");
            Scissor = (delegate* unmanaged[Cdecl]<int, int, int, int, void>)G("glScissor");
            GenFramebuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glGenFramebuffers");
            DeleteFramebuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glDeleteFramebuffers");
            BindFramebuffer = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glBindFramebuffer");
            FramebufferTexture = (delegate* unmanaged[Cdecl]<uint, uint, uint, uint, int, void>)G("glFramebufferTexture2D");
            CheckFramebuffer = (delegate* unmanaged[Cdecl]<uint, uint>)G("glCheckFramebufferStatus");
            GenRenderbuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glGenRenderbuffers");
            DeleteRenderbuffers = (delegate* unmanaged[Cdecl]<int, uint*, void>)G("glDeleteRenderbuffers");
            BindRenderbuffer = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glBindRenderbuffer");
            RenderbufferStorage = (delegate* unmanaged[Cdecl]<uint, uint, int, int, void>)G("glRenderbufferStorage");
            FramebufferRenderbuffer = (delegate* unmanaged[Cdecl]<uint, uint, uint, uint, void>)G("glFramebufferRenderbuffer");
            StencilFunction = (delegate* unmanaged[Cdecl]<uint, int, uint, void>)G("glStencilFunc");
            StencilOperation = (delegate* unmanaged[Cdecl]<uint, uint, uint, void>)G("glStencilOp");
            StencilMask = (delegate* unmanaged[Cdecl]<uint, void>)G("glStencilMask");
            ClearStencil = (delegate* unmanaged[Cdecl]<int, void>)G("glClearStencil");
            ColorMask = (delegate* unmanaged[Cdecl]<byte, byte, byte, byte, void>)G("glColorMask");
            BlendFunc = (delegate* unmanaged[Cdecl]<uint, uint, void>)G("glBlendFunc");
            Draw = (delegate* unmanaged[Cdecl]<uint, int, int, void>)G("glDrawArrays");
        }
        catch { Dispose(); throw; }
    }
    private nint E(string name) => Symbol(_egl, name);
    internal nint PlatformDisplay(uint platform, nint native)
    {
        if (platform == 0) return GetDisplay(native);
        var address = _android ? SymbolAndroid(_egl, "eglGetPlatformDisplay") : SymbolLinux(_egl, "eglGetPlatformDisplay");
        if (address == 0)
        {
            var name = Encoding.ASCII.GetBytes("eglGetPlatformDisplayEXT\0");
            fixed (byte* p = name) address = GetProcAddress(p);
        }
        if (address == 0) throw new NotSupportedException("EGL native-platform display selection is unavailable.");
        // Both core and EXT signatures accept a null attribute list; never pass differently sized attributes.
        return ((delegate* unmanaged[Cdecl]<uint, nint, void*, nint>)address)(platform, native, null);
    }
    private nint G(string name) => Symbol(_gles, name);
    private nint Symbol(nint library, string name)
    { var address = _android ? SymbolAndroid(library, name) : SymbolLinux(library, name); return address != 0 ? address : throw new EntryPointNotFoundException(name); }
    internal void CheckEgl(int result) { if (result == 0) throw new InvalidOperationException($"EGL failed: 0x{EglError():X}"); }
    internal void CheckGl() { var error = GlError(); if (error != 0) throw new InvalidOperationException($"OpenGL ES failed: 0x{error:X}"); }
    internal int Location(uint program, string name)
    { var text = Encoding.UTF8.GetBytes(name + '\0'); fixed (byte* p = text) return UniformLocation(program, p); }
    public void Dispose()
    { if (_gles != 0) { if (_android) CloseAndroid(_gles); else CloseLinux(_gles); _gles = 0; } if (_egl != 0) { if (_android) CloseAndroid(_egl); else CloseLinux(_egl); _egl = 0; } }
    internal readonly delegate* unmanaged[Cdecl]<nint, nint> GetDisplay;
    internal readonly delegate* unmanaged[Cdecl]<byte*, nint> GetProcAddress;
    internal readonly delegate* unmanaged[Cdecl]<uint, void> Disable;
    internal readonly delegate* unmanaged[Cdecl]<int, int, int, int, void> Scissor;
    internal readonly delegate* unmanaged[Cdecl]<int, uint*, void> GenFramebuffers, DeleteFramebuffers, GenRenderbuffers, DeleteRenderbuffers;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, void> BindFramebuffer, BindRenderbuffer;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, uint, uint, int, void> FramebufferTexture;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint> CheckFramebuffer;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, int, int, void> RenderbufferStorage;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, uint, uint, void> FramebufferRenderbuffer;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, uint, void> StencilFunction;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, uint, void> StencilOperation;
    internal readonly delegate* unmanaged[Cdecl]<uint, void> StencilMask;
    internal readonly delegate* unmanaged[Cdecl]<int, void> ClearStencil;
    internal readonly delegate* unmanaged[Cdecl]<byte, byte, byte, byte, void> ColorMask;
    internal readonly delegate* unmanaged[Cdecl]<nint, int*, int*, int> Initialize;
    internal readonly delegate* unmanaged[Cdecl]<uint, int> BindApi;
    internal readonly delegate* unmanaged[Cdecl]<nint, int*, nint*, int, int*, int> ChooseConfig;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, int, int*, int> GetConfigAttrib;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, nint, int*, nint> CreateContext;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, nint, int*, nint> CreateWindowSurface;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, nint, nint, int> MakeCurrent;
    internal readonly delegate* unmanaged[Cdecl]<nint, int, int> SwapInterval;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, int> SwapBuffers, DestroySurface, DestroyContext;
    internal readonly delegate* unmanaged[Cdecl]<nint, int> Terminate;
    internal readonly delegate* unmanaged[Cdecl]<int> ReleaseThread, EglError;
    internal readonly delegate* unmanaged[Cdecl]<uint> GlError, CreateProgram;
    internal readonly delegate* unmanaged[Cdecl]<uint, nint> GetString;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint> CreateShader;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, byte**, int*, void> ShaderSource;
    internal readonly delegate* unmanaged[Cdecl]<uint, void> CompileShader, DeleteShader, DeleteProgram, LinkProgram, UseProgram, EnableAttribute, Enable, Clear, ActiveTexture;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, int*, void> GetShader, GetProgram;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, void> AttachShader, BindBuffer, BindTexture, BlendFunc;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, byte*, void> BindAttribute;
    internal readonly delegate* unmanaged[Cdecl]<uint, byte*, int> UniformLocation;
    internal readonly delegate* unmanaged[Cdecl]<int, int, void> Uniform1i;
    internal readonly delegate* unmanaged[Cdecl]<int, float, void> Uniform1f;
    internal readonly delegate* unmanaged[Cdecl]<int, int, byte, float*, void> UniformMatrix;
    internal readonly delegate* unmanaged[Cdecl]<int, uint*, void> GenBuffers, DeleteBuffers, GenTextures, DeleteTextures;
    internal readonly delegate* unmanaged[Cdecl]<uint, nint, void*, uint, void> BufferData;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, uint, byte, int, void*, void> VertexPointer;
    internal readonly delegate* unmanaged[Cdecl]<uint, uint, int, void> TexParameter;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, int, int, int, int, uint, uint, void*, void> TexImage;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, int, int, int, int, uint, uint, void*, void> SubImage;
    internal readonly delegate* unmanaged[Cdecl]<void> Finish;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, void> PixelStore;
    internal readonly delegate* unmanaged[Cdecl]<int, int, int, int, void> Viewport;
    internal readonly delegate* unmanaged[Cdecl]<float, float, float, float, void> ClearColor;
    internal readonly delegate* unmanaged[Cdecl]<uint, int, int, void> Draw;
}
