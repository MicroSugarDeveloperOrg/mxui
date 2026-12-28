using global::Android.Opengl;
using global::Android.Views;

namespace MicroSugar.Mxui.Android.Rendering.OpenGLES;

// Owns only this window/context. The process default EGLDisplay is shared with
// HWUI and other hosts: never terminate it or dispose the borrowed Java Surface.
internal sealed class AndroidEglContext : IDisposable
{
    private EGLDisplay? _display;
    private EGLConfig? _config;
    private EGLContext? _context;
    private EGLSurface? _surface;
    private EGLSurface? _retirementSurface;
    internal AndroidEglContext(Surface window, bool hdr = false)
    {
        try
        {
            _display = EGL14.EglGetDisplay(EGL14.EglDefaultDisplay);
            if (_display is null || _display.Equals(EGL14.EglNoDisplay)) throw Error("eglGetDisplay");
            var version = new int[2];
            if (!EGL14.EglInitialize(_display, version, 0, version, 1)) throw Error("eglInitialize");
            var extensions = (EGL14.EglQueryString(_display, EGL14.EglExtensions) ?? "").Split(' ');
            if (hdr && (!extensions.Contains("EGL_KHR_gl_colorspace") || !extensions.Contains("EGL_EXT_pixel_format_float") || !extensions.Contains("EGL_EXT_gl_colorspace_scrgb_linear")))
                throw new NotSupportedException("Android HDR requires float EGL configurations and linear scRGB window surfaces.");
            EGLConfig[] configs = new EGLConfig[1]; var count = new int[1];
            int[] attributes = [EGL14.EglRenderableType, 0x40, EGL14.EglSurfaceType, EGL14.EglWindowBit | (hdr ? EGL14.EglPbufferBit : 0),
                EGL14.EglRedSize, hdr ? 16 : 8, EGL14.EglGreenSize, hdr ? 16 : 8, EGL14.EglBlueSize, hdr ? 16 : 8, EGL14.EglAlphaSize, hdr ? 16 : 8,
                EGL14.EglDepthSize, 0, EGL14.EglStencilSize, 0,
                0x3339, hdr ? 0x333b : 0x333a, EGL14.EglNone];
            // The component-type attribute belongs to EXT_pixel_format_float.
            if (!hdr) attributes = attributes[..^3].Concat(new[] { EGL14.EglNone }).ToArray();
            if (!EGL14.EglChooseConfig(_display, attributes, 0, configs, 0, 1, count, 0) || count[0] == 0)
                throw Error("eglChooseConfig ES3");
            _config = configs[0];
            _context = EGL14.EglCreateContext(_display, _config, EGL14.EglNoContext,
                [EGL14.EglContextClientVersion, 3, EGL14.EglNone], 0);
            if (_context is null || _context.Equals(EGL14.EglNoContext)) throw Error("eglCreateContext ES3");
            SetWindowSurface(window, hdr);
            if (hdr)
            {
                // Retire imported decoder images even after SurfaceView destroys its
                // window. This tiny GPU surface is never used to render/publish content.
                _retirementSurface = EGL14.EglCreatePbufferSurface(_display, _config, [EGL14.EglWidth, 1, EGL14.EglHeight, 1, EGL14.EglNone], 0);
                if (_retirementSurface is null || _retirementSurface.Equals(EGL14.EglNoSurface)) throw Error("eglCreatePbufferSurface for HDR retirement");
                var value = new int[1];
                foreach (var channel in new[] { EGL14.EglRedSize, EGL14.EglGreenSize, EGL14.EglBlueSize, EGL14.EglAlphaSize })
                    if (!EGL14.EglGetConfigAttrib(_display, _config, channel, value, 0) || value[0] < 16) throw new NotSupportedException("EGL selected an insufficient HDR pixel precision.");
                if (!EGL14.EglGetConfigAttrib(_display, _config, 0x3339, value, 0) || value[0] != 0x333b) throw new NotSupportedException("EGL did not select floating-point color components.");
            }
        }
        catch { Dispose(); throw; }
    }
    private static Exception Error(string operation)
        => new InvalidOperationException($"{operation} failed: EGL 0x{EGL14.EglGetError():x}.");

    internal void ResizeWindowSurfaceIfNeeded(Surface window, bool hdr,
        (int Width, int Height) previous, (int Width, int Height) next)
    {
        // The Java Surface can survive a display move while EGL buffers still
        // have the previous display's pixel size.
        if (previous != next) SetWindowSurface(window, hdr);
    }

    internal void SetWindowSurface(Surface window, bool hdr)
    {
        if (_surface is { } previous)
        {
            if (!EGL14.EglDestroySurface(_display, previous)) throw Error("eglDestroySurface");
            _surface = null;
            previous.Dispose();
        }
        var resized = EGL14.EglCreateWindowSurface(_display, _config, window,
            hdr ? [0x309d, 0x3350, EGL14.EglNone] : [EGL14.EglNone], 0);
        if (resized is null || resized.Equals(EGL14.EglNoSurface)) throw Error("eglCreateWindowSurface");
        _surface = resized;
        if (hdr)
        {
            var value = new int[1];
            if (!EGL14.EglQuerySurface(_display, resized, 0x309d, value, 0) || value[0] != 0x3350)
                throw new NotSupportedException("EGL did not retain the requested scRGB colorspace.");
        }
    }

    internal IDisposable MakeCurrent()
        => MakeCurrent(_surface);
    internal IDisposable MakeCurrentForRelease()
        => MakeCurrent(_retirementSurface ?? _surface);
    private IDisposable MakeCurrent(EGLSurface? surface)
    {
        var previous = new CurrentScope(_display!);
        if (!EGL14.EglMakeCurrent(_display, surface, surface, _context))
        {
            var error = Error("eglMakeCurrent");
            try { previous.Dispose(); } catch (Exception restore) { throw new AggregateException(error, restore); }
            throw error;
        }
        return previous;
    }
    internal void Swap()
    {
        if (!EGL14.EglSwapBuffers(_display, _surface)) throw Error("eglSwapBuffers");
    }
    private sealed class CurrentScope : IDisposable
    {
        private readonly EGLDisplay _ownedDisplay;
        private readonly EGLDisplay? _display = EGL14.EglGetCurrentDisplay();
        private readonly EGLContext? _context = EGL14.EglGetCurrentContext();
        private readonly EGLSurface? _draw = EGL14.EglGetCurrentSurface(EGL14.EglDraw);
        private readonly EGLSurface? _read = EGL14.EglGetCurrentSurface(EGL14.EglRead);
        private bool _disposed;
        internal CurrentScope(EGLDisplay display) => _ownedDisplay = display;
        public void Dispose()
        {
            if (_disposed) return; _disposed = true;
            var empty = _display is null || _display.Equals(EGL14.EglNoDisplay);
            // Unbind our context if the caller had none. Do not eglReleaseThread:
            // another renderer may own thread-local EGL state.
            if (!EGL14.EglMakeCurrent(empty ? _ownedDisplay : _display,
                empty ? EGL14.EglNoSurface : _draw, empty ? EGL14.EglNoSurface : _read,
                empty ? EGL14.EglNoContext : _context)) throw Error("restore EGL current context");
        }
    }
    public void Dispose()
    {
        var display = _display; var context = _context; var surface = _surface; var retirement = _retirementSurface;
        _surface = _retirementSurface = null; _context = null; _display = null;
        var hasDisplay = display is not null && !display.Equals(EGL14.EglNoDisplay);
        var hasContext = context is not null && !context.Equals(EGL14.EglNoContext);
        var hasSurface = surface is not null && !surface.Equals(EGL14.EglNoSurface);
        if (hasDisplay)
        {
            if (hasSurface) EGL14.EglDestroySurface(display, surface);
            if (retirement is not null && !retirement.Equals(EGL14.EglNoSurface)) EGL14.EglDestroySurface(display, retirement);
            if (hasContext) EGL14.EglDestroyContext(display, context);
        }
        // EGL_NO_* are shared Java sentinels, including failed construction.
        // Dispose only wrappers for objects we actually acquired.
        if (hasSurface) surface!.Dispose();
        if (retirement is not null && !retirement.Equals(EGL14.EglNoSurface)) retirement.Dispose();
        if (hasContext) context!.Dispose();
        _config?.Dispose(); _config = null;
        if (hasDisplay) display!.Dispose();
    }
}
