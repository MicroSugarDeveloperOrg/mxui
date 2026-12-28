using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.IndependentGpu;

#if MXUI_GTK4_GL
namespace MicroSugar.Mxui.GTK4.Rendering.OpenGL;
#else
namespace MicroSugar.Mxui.GTK.Rendering.OpenGL;
#endif

/// <summary>Owns a native FP16 scRGB EGL surface. The GDK display remains borrowed.
/// Neither a float framebuffer nor a decoder's Main10 profile alone enables HDR.</summary>
internal sealed unsafe class WaylandHdrEglContext : IDisposable
{
    private static readonly nint _egl = NativeLibrary.Load("libEGL.so.1");
    private nint _gl, _display, _context, _surface, _cleanup;
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private delegate* unmanaged<uint, nint, nint, nint> _getDisplay;
    private delegate* unmanaged<nint, int*, int*, int> _initialize;
    private delegate* unmanaged<nint, int*, nint*, int, int*, int> _choose;
    private delegate* unmanaged<nint, nint, int, int*, int> _configAttribute, _querySurface;
    private delegate* unmanaged<nint, nint, nint, int*, nint> _createContext, _createWindow;
    private delegate* unmanaged<nint, nint, int*, nint> _createPbuffer;
    private delegate* unmanaged<nint, nint, nint, nint, int> _makeCurrent;
    private delegate* unmanaged<nint, nint, int> _destroyContext, _destroySurface, _swap;
    private delegate* unmanaged<nint, int, int> _interval;
    private delegate* unmanaged<uint, int> _bindApi;
    private delegate* unmanaged<uint> _queryApi, _error;
    private delegate* unmanaged<nint> _currentContext, _currentDisplay;
    private delegate* unmanaged<int, nint> _currentSurface;
    private delegate* unmanaged<nint, int, nint> _queryString;
    private delegate* unmanaged<byte*, nint> _proc;
    internal WaylandHdrEglContext(WaylandCompositionWindow window, nint nativeWindow)
    {
        try
        {
            _getDisplay = (delegate* unmanaged<uint, nint, nint, nint>)Export("eglGetPlatformDisplay");
            _initialize = (delegate* unmanaged<nint, int*, int*, int>)Export("eglInitialize");
            _choose = (delegate* unmanaged<nint, int*, nint*, int, int*, int>)Export("eglChooseConfig");
            _configAttribute = (delegate* unmanaged<nint, nint, int, int*, int>)Export("eglGetConfigAttrib");
            _querySurface = (delegate* unmanaged<nint, nint, int, int*, int>)Export("eglQuerySurface");
            _createContext = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export("eglCreateContext");
            _createWindow = (delegate* unmanaged<nint, nint, nint, int*, nint>)Export("eglCreateWindowSurface");
            _createPbuffer = (delegate* unmanaged<nint, nint, int*, nint>)Export("eglCreatePbufferSurface");
            _makeCurrent = (delegate* unmanaged<nint, nint, nint, nint, int>)Export("eglMakeCurrent");
            _destroyContext = (delegate* unmanaged<nint, nint, int>)Export("eglDestroyContext");
            _destroySurface = (delegate* unmanaged<nint, nint, int>)Export("eglDestroySurface");
            _swap = (delegate* unmanaged<nint, nint, int>)Export("eglSwapBuffers");
            _interval = (delegate* unmanaged<nint, int, int>)Export("eglSwapInterval");
            _bindApi = (delegate* unmanaged<uint, int>)Export("eglBindAPI");
            _queryApi = (delegate* unmanaged<uint>)Export("eglQueryAPI");
            _error = (delegate* unmanaged<uint>)Export("eglGetError");
            _currentContext = (delegate* unmanaged<nint>)Export("eglGetCurrentContext");
            _currentDisplay = (delegate* unmanaged<nint>)Export("eglGetCurrentDisplay");
            _currentSurface = (delegate* unmanaged<int, nint>)Export("eglGetCurrentSurface");
            _queryString = (delegate* unmanaged<nint, int, nint>)Export("eglQueryString");
            _proc = (delegate* unmanaged<byte*, nint>)Export("eglGetProcAddress");
            _gl = NativeLibrary.Load("libOpenGL.so.0");
            _display = _getDisplay(0x31d8, window.OpenDisplay(), 0);
            Require(_display != 0 && _initialize(_display, null, null) != 0, "initialize Wayland EGL display");
            var extensions = (Marshal.PtrToStringAnsi(_queryString(_display, 0x3055)) ?? "").Split(' ');
            foreach (var extension in new[] { "EGL_EXT_pixel_format_float", "EGL_KHR_gl_colorspace", "EGL_EXT_gl_colorspace_scrgb_linear" })
                if (!extensions.Contains(extension, StringComparer.Ordinal)) throw new NotSupportedException("Linux HDR requires " + extension + "; SDR fallback is disabled.");
            int* attributes = stackalloc int[] { 0x3033, 5, 0x3040, 8, 0x3024, 16, 0x3023, 16, 0x3022, 16, 0x3021, 16, 0x3339, 0x333b, 0x3038 };
            nint config; int count;
            Require(_choose(_display, attributes, &config, 1, &count) != 0 && count == 1, "select FP16 window/pbuffer config");
            foreach (var attribute in new[] { 0x3024, 0x3023, 0x3022, 0x3021, 0x3339 })
            {
                int value; Require(_configAttribute(_display, config, attribute, &value) != 0 && value == (attribute == 0x3339 ? 0x333b : 16), "verify FP16 config");
            }
            var api = _queryApi();
            try
            {
                Require(_bindApi(0x30a2) != 0, "bind desktop OpenGL");
                int* contextAttributes = stackalloc int[] { 0x3098, 3, 0x30fb, 3, 0x30fd, 1, 0x3038 };
                _context = _createContext(_display, config, 0, contextAttributes); Require(_context != 0, "create OpenGL 3.3 core context");
                int* color = stackalloc int[] { 0x309d, 0x3350, 0x3038 };
                _surface = _createWindow(_display, config, nativeWindow, color); Require(_surface != 0, "create FP16 scRGB Wayland window surface");
                int actual; Require(_querySurface(_display, _surface, 0x309d, &actual) != 0 && actual == 0x3350, "verify scRGB window color space");
                int* pbuffer = stackalloc int[] { 0x3057, 1, 0x3056, 1, 0x3038 };
                _cleanup = _createPbuffer(_display, config, pbuffer); Require(_cleanup != 0, "create GPU resource cleanup surface");
            }
            finally { _bindApi(api); }
            using (MakeCurrent()) Require(_interval(_display, 0) != 0, "disable blocking window swap cadence");
        }
        catch { Dispose(); throw; }
    }
    private nint Export(string name) => NativeLibrary.GetExport(_egl, name);
    internal nint GetProcAddress(string name)
    {
        if (NativeLibrary.TryGetExport(_gl, name, out var value)) return value;
        var bytes = System.Text.Encoding.ASCII.GetBytes(name + '\0'); fixed (byte* p = bytes) return _proc(p);
    }
    private void Require(bool success, string operation)
    { if (!success) throw new NotSupportedException($"Linux HDR EGL failed to {operation} (0x{(_error == null ? 0 : _error()):x}); no SDR or software fallback."); }
    internal IDisposable MakeCurrent(bool cleanup = false)
    {
        Check(); var scope = new CurrentScope(this, _queryApi(), _currentDisplay(), _currentContext(), _currentSurface(0x3059), _currentSurface(0x305a));
        try { Require(_bindApi(0x30a2) != 0 && _makeCurrent(_display, cleanup ? _cleanup : _surface, cleanup ? _cleanup : _surface, _context) != 0, "make HDR context current"); return scope; }
        catch { scope.Dispose(); throw; }
    }
    internal void Swap() { Check(); Require(_swap(_display, _surface) != 0, "present scRGB buffer"); }
    private void Check() { if (_thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Use the HDR EGL context on its GTK UI thread."); }
    private sealed class CurrentScope(WaylandHdrEglContext owner, uint api, nint display, nint context, nint draw, nint read) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return; _disposed = true; owner.Check();
            // Unbind our API before restoring another client's API/context. Never release GTK's thread.
            owner._makeCurrent(owner._display, 0, 0, 0); owner._bindApi(api);
            if (context != 0) owner.Require(owner._makeCurrent(display, draw, read, context) != 0, "restore previous EGL context");
        }
    }
    public void Dispose()
    {
        Check();
        if (_context != 0) { _destroyContext(_display, _context); _context = 0; }
        if (_surface != 0) { _destroySurface(_display, _surface); _surface = 0; }
        if (_cleanup != 0) { _destroySurface(_display, _cleanup); _cleanup = 0; }
        // EGLDisplay is shared with GDK; eglTerminate would destroy unrelated GTK rendering.
        if (_gl != 0) { NativeLibrary.Free(_gl); _gl = 0; }
        // Keep libEGL resident: GDK and exported driver entry points can outlive this view.
    }
}
