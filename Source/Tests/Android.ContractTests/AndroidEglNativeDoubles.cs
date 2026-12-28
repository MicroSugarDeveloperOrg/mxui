namespace Android.Views
{
    internal sealed class Surface { }
}

namespace Android.Opengl
{
    using Android.Views;

    internal abstract class EglHandle : IDisposable
    {
        internal bool IsDisposed { get; private set; }
        public void Dispose() => IsDisposed = true;
    }

    internal sealed class EGLConfig : EglHandle { }
    internal sealed class EGLContext : EglHandle { }
    internal sealed class EGLDisplay : EglHandle { }
    internal sealed class EGLSurface : EglHandle { }

    // The test links the production EGL owner and records its calls at this
    // interface. Native buffer acceptance is exercised separately on Pixel Fold.
    internal static class EGL14
    {
        internal const int EglDefaultDisplay = 0, EglRenderableType = 0x3040, EglSurfaceType = 0x3033,
            EglWindowBit = 4, EglPbufferBit = 1, EglRedSize = 0x3024, EglGreenSize = 0x3023,
            EglBlueSize = 0x3022, EglAlphaSize = 0x3021, EglDepthSize = 0x3025, EglStencilSize = 0x3026,
            EglNone = 0x3038, EglContextClientVersion = 0x3098, EglExtensions = 0x3055,
            EglWidth = 0x3057, EglHeight = 0x3056, EglDraw = 0x3059, EglRead = 0x305a;

        internal static readonly EGLContext EglNoContext = new();
        internal static readonly EGLDisplay EglNoDisplay = new();
        internal static readonly EGLSurface EglNoSurface = new();
        private static EGLContext? _currentContext;
        private static EGLDisplay? _currentDisplay;
        private static EGLSurface? _drawSurface, _readSurface;
        internal static readonly List<(EGLSurface Surface, Surface Window, EGLConfig? Config)> CreatedWindows = new();
        internal static readonly List<EGLSurface> DestroyedSurfaces = new();
        internal static int ContextCreations { get; private set; }
        internal static int ContextDestructions { get; private set; }
        internal static EGLSurface? LastPresentedSurface { get; private set; }
        internal static bool ReportScRgb { get; set; }

        internal static void Reset()
        {
            _currentContext = EglNoContext;
            _currentDisplay = EglNoDisplay;
            _drawSurface = _readSurface = EglNoSurface;
            CreatedWindows.Clear();
            DestroyedSurfaces.Clear();
            ContextCreations = ContextDestructions = 0;
            LastPresentedSurface = null;
            ReportScRgb = true;
        }

        internal static EGLDisplay EglGetDisplay(int display) => new();
        internal static bool EglInitialize(EGLDisplay? display, int[] major, int majorOffset, int[] minor, int minorOffset) => true;
        internal static string EglQueryString(EGLDisplay? display, int name) =>
            "EGL_KHR_gl_colorspace EGL_EXT_pixel_format_float EGL_EXT_gl_colorspace_scrgb_linear";
        internal static bool EglChooseConfig(EGLDisplay? display, int[] attributes, int attributeOffset,
            EGLConfig[] configs, int configOffset, int maxCount, int[] count, int countOffset)
        {
            configs[configOffset] = new EGLConfig();
            count[countOffset] = 1;
            return true;
        }

        internal static EGLContext EglCreateContext(EGLDisplay? display, EGLConfig? config,
            EGLContext share, int[] attributes, int offset)
        {
            ContextCreations++;
            return new EGLContext();
        }

        internal static EGLSurface EglCreateWindowSurface(EGLDisplay? display, EGLConfig? config,
            Surface window, int[] attributes, int offset)
        {
            var surface = new EGLSurface();
            CreatedWindows.Add((surface, window, config));
            return surface;
        }

        internal static EGLSurface EglCreatePbufferSurface(EGLDisplay? display, EGLConfig? config, int[] attributes, int offset) => new();
        internal static bool EglGetConfigAttrib(EGLDisplay? display, EGLConfig? config, int name, int[] result, int offset)
        {
            result[offset] = name == 0x3339 ? 0x333b : 16;
            return true;
        }
        internal static bool EglQuerySurface(EGLDisplay? display, EGLSurface surface, int name, int[] result, int offset)
        {
            result[offset] = ReportScRgb ? 0x3350 : 0;
            return true;
        }
        internal static int EglGetError() => 0x3000;
        internal static EGLDisplay? EglGetCurrentDisplay() => _currentDisplay;
        internal static EGLContext? EglGetCurrentContext() => _currentContext;
        internal static EGLSurface? EglGetCurrentSurface(int target) => target == EglDraw ? _drawSurface : _readSurface;
        internal static bool EglMakeCurrent(EGLDisplay? display, EGLSurface? draw, EGLSurface? read, EGLContext? context)
        {
            _currentDisplay = context == EglNoContext ? EglNoDisplay : display;
            _drawSurface = draw;
            _readSurface = read;
            _currentContext = context;
            return true;
        }
        internal static bool EglSwapBuffers(EGLDisplay? display, EGLSurface? surface)
        {
            LastPresentedSurface = surface;
            return true;
        }
        internal static bool EglDestroySurface(EGLDisplay? display, EGLSurface? surface)
        {
            if (surface is not null) DestroyedSurfaces.Add(surface);
            return true;
        }
        internal static bool EglDestroyContext(EGLDisplay? display, EGLContext? context)
        {
            ContextDestructions++;
            return true;
        }
    }
}
