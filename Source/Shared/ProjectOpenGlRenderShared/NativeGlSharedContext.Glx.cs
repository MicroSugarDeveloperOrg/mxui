using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

#if MXUI_3D_GL
namespace MicroSugar.Mxui.Rendering.ThreeD.OpenGL;
#elif MXUI_SKIA_GPU
namespace MicroSugar.Mxui.Rendering.Skia.Gpu;
#elif MXUI_GLES
namespace MicroSugar.Mxui.Rendering.OpenGLES;
#else
namespace MicroSugar.Mxui.Rendering.OpenGL;
#endif
internal abstract unsafe partial class NativeGlSharedContext
{
    private static bool TryCaptureGlx(bool es, out Source? source)
    {
        source = null;
        foreach (var libraryName in new[]
        {
            "libGLX.so.0",
            "libGL.so.1"
        }

        )
        {
            if (!NativeLibrary.TryLoad(libraryName, out var gl))
                continue;
            nint x11 = 0;
            var handedOff = false;
            try
            {
                if (!NativeLibrary.TryGetExport(gl, "glXGetCurrentContext", out var get) || ((delegate* unmanaged<nint> )get)() == 0)
                    continue;
                x11 = NativeLibrary.Load("libX11.so.6");
                var retainedGl = gl;
                var retainedX11 = x11;
                var api = new GlxApi(name => NativeLibrary.GetExport(name.StartsWith('X') ? retainedX11 : retainedGl, name), () =>
                {
                    NativeLibrary.Free(retainedX11);
                    NativeLibrary.Free(retainedGl);
                });
                handedOff = true;
                source = CaptureGlx(api, es, (display, context) => IsCurrentGlx(libraryName, display, context));
                return true;
            }
            finally
            {
                if (!handedOff)
                {
                    if (x11 != 0)
                        NativeLibrary.Free(x11);
                    NativeLibrary.Free(gl);
                }
            }
        }

        return false; // EGL/Wayland remains a separate path.
    }

    private static bool IsCurrentGlx(string libraryName, nint display, nint context)
    {
        // A worker may already have released its library references at close.
        // Reload the exact library which identified the source, including legacy
        // libGL implementations which do not use GLVND's libGLX dispatch.
        if (!NativeLibrary.TryLoad(libraryName, out var library))
            return false;
        try
        {
            return ((delegate* unmanaged<nint> )NativeLibrary.GetExport(library, "glXGetCurrentContext"))() == context && ((delegate* unmanaged<nint> )NativeLibrary.GetExport(library, "glXGetCurrentDisplay"))() == display;
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }

    // The resolver overload exercises the native ABI/ownership with test stubs;
    // production resolves exclusively from libGL and libX11.
    internal static Source CaptureGlx(GlxApi api, bool es, Func<nint, nint, bool> isCurrent)
    {
        nint display = 0, context = 0;
        nint peer = 0;
        try
        {
            if (AppContext.TryGetSwitch("MicroSugar.Mxui.X11.ThreadInitializationFailed", out var threadingFailed) && threadingFailed)
                throw new NotSupportedException("Xlib thread initialization failed before toolkit startup; GLX background transport is unavailable.");
            display = api.GetCurrentDisplay();
            context = api.GetCurrentContext();
            if (display == 0 || context == 0)
                throw new NotSupportedException("Capture a current GLX context.");
            // GTK owns this Display. XInitThreads must have run before toolkit
            // initialization; never attempt late Xlib initialization here.
            using var errors = api.Trap(display);
            int configId, screen;
            if (api.QueryContext(display, context, 0x8013, &configId) != 0 || api.QueryContext(display, context, 0x800c, &screen) != 0)
                throw new NotSupportedException("Cannot query the actual GLX source configuration/screen.");
            if (api.IsDirect(display, context) == 0)
                throw new NotSupportedException("GLX background transport requires a direct context.");
            var extensions = Marshal.PtrToStringAnsi(api.QueryExtensionsString(display, screen)) ?? "";
            foreach (var extension in new[]
            {
                "GLX_ARB_create_context",
                "GLX_ARB_create_context_profile"
            }

            )
                if (!extensions.Split(' ').Contains(extension))
                    throw new NotSupportedException("GLX extension unavailable: " + extension);
            if (es && !extensions.Split(' ').Contains("GLX_EXT_create_context_es2_profile"))
                throw new NotSupportedException("GLX cannot create a shared GLES context.");
            int* configuration = stackalloc int[]
            {
                0x8013,
                configId,
                0
            };
            int count;
            var configs = api.ChooseFBConfig(display, screen, configuration, &count);
            try
            {
                if (configs == 0 || count != 1)
                    throw new NotSupportedException("The source GLX framebuffer configuration is unavailable.");
                var create = (delegate* unmanaged<nint, nint, nint, int, int*, nint> )api.GetProcAddress("glXCreateContextAttribsARB");
                if (create == null)
                    throw new NotSupportedException("GLX context creation entry point unavailable.");
                int* attributes = stackalloc int[]
                {
                    0x2091,
                    3,
                    0x2092,
                    es ? 0 : 3,
                    0x9126,
                    es ? 4 : 1,
                    0
                };
                peer = create(display, *(nint*)configs, context, 1, attributes);
                errors.Check("Create shared GLX context");
                if (peer == 0)
                    throw new NotSupportedException("Driver rejected actual GLX context sharing.");
                if (api.IsDirect(display, peer) == 0)
                    throw new NotSupportedException("Driver returned an indirect GLX worker context; no automatic fallback is performed.");
            }
            finally
            {
                if (configs != 0)
                    api.Free(configs);
            }

            var native = new Glx(api, display, peer);
            peer = 0;
            var claimed = 0;
            return new(() =>
            {
                if (Interlocked.CompareExchange(ref claimed, 1, 0) != 0)
                    throw new InvalidOperationException("GLX worker context was already transferred or cancelled.");
                try
                {
                    native.MakeCurrent();
                    return native;
                }
                catch
                {
                    native.Dispose();
                    throw;
                }
            }, () => isCurrent(display, context), () =>
            {
                if (Interlocked.CompareExchange(ref claimed, 2, 0) == 0)
                    native.Dispose();
            });
        }
        catch
        {
            try
            {
                if (peer != 0)
                {
                    using var errors = api.Trap(display);
                    api.DestroyContext(display, peer);
                }
            }
            finally
            {
                api.Release();
            }

            throw;
        }
    }

    private sealed class Glx(GlxApi api, nint display, nint context) : NativeGlSharedContext
    {
        private int _thread;
        private bool _disposed;
        internal override void MakeCurrent()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread != 0 && _thread != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("Use GLX worker context on its owner.");
            _thread = Environment.CurrentManagedThreadId;
            if (api.GetCurrentContext() == context && api.GetCurrentDisplay() == display)
                return;
            using var errors = api.Trap(display);
            // GLX_ARB_create_context permits GL >= 3.0 with None draw/read.
            // The worker renders only to its context-local FBO, never GTK's
            // drawable. No hidden X window or unbudgeted pbuffer is required.
            var success = api.MakeContextCurrent(display, 0, 0, context);
            errors.Check("Make shared GLX context current");
            if (success == 0)
                throw new InvalidOperationException("Shared GLX make-current failed.");
        }

        internal override nint Resolve(string name) => api.GetProcAddress(name);
        public override void Dispose()
        {
            if (_disposed)
                return;
            if (_thread != 0 && _thread != Environment.CurrentManagedThreadId)
                throw new InvalidOperationException("Dispose GLX worker context on its owner.");
            _disposed = true;
            try
            {
                using var errors = api.Trap(display);
                if (api.GetCurrentContext() == context)
                    api.MakeContextCurrent(display, 0, 0, 0);
                api.DestroyContext(display, context);
                errors.Check("Release shared GLX context");
            }
            finally
            {
                api.Release();
            }
        // No XCloseDisplay: the source toolkit owns the borrowed Display.
        }
    }

    internal sealed class GlxApi
    {
        internal readonly delegate* unmanaged<nint> GetCurrentDisplay, GetCurrentContext;
        internal readonly delegate* unmanaged<nint, nint, int, int*, int> QueryContext;
        internal readonly delegate* unmanaged<nint, nint, int> IsDirect;
        internal readonly delegate* unmanaged<nint, int, nint> QueryExtensionsString;
        internal readonly delegate* unmanaged<nint, int, int*, int*, nint> ChooseFBConfig;
        internal readonly delegate* unmanaged<nint, nuint, nuint, nint, int> MakeContextCurrent;
        internal readonly delegate* unmanaged<nint, nint, void> DestroyContext;
        internal readonly delegate* unmanaged<nint, int> Free;
        internal readonly delegate* unmanaged<nint, void> LockDisplay, UnlockDisplay;
        internal readonly delegate* unmanaged<nint, int, int> Sync;
        internal readonly delegate* unmanaged<nint, nint> SetErrorHandler;
        private readonly delegate* unmanaged<byte*, nint> _getProc;
        private readonly Action? _release;
        private int _released;
        internal GlxApi(Func<string, nint> resolve, Action? release = null)
        {
            _release = release;
            GetCurrentDisplay = (delegate* unmanaged<nint> )resolve("glXGetCurrentDisplay");
            GetCurrentContext = (delegate* unmanaged<nint> )resolve("glXGetCurrentContext");
            QueryContext = (delegate* unmanaged<nint, nint, int, int*, int> )resolve("glXQueryContext");
            IsDirect = (delegate* unmanaged<nint, nint, int> )resolve("glXIsDirect");
            QueryExtensionsString = (delegate* unmanaged<nint, int, nint> )resolve("glXQueryExtensionsString");
            ChooseFBConfig = (delegate* unmanaged<nint, int, int*, int*, nint> )resolve("glXChooseFBConfig");
            MakeContextCurrent = (delegate* unmanaged<nint, nuint, nuint, nint, int> )resolve("glXMakeContextCurrent");
            DestroyContext = (delegate* unmanaged<nint, nint, void> )resolve("glXDestroyContext");
            Free = (delegate* unmanaged<nint, int> )resolve("XFree");
            LockDisplay = (delegate* unmanaged<nint, void> )resolve("XLockDisplay");
            UnlockDisplay = (delegate* unmanaged<nint, void> )resolve("XUnlockDisplay");
            Sync = (delegate* unmanaged<nint, int, int> )resolve("XSync");
            SetErrorHandler = (delegate* unmanaged<nint, nint> )resolve("XSetErrorHandler");
            _getProc = (delegate* unmanaged<byte*, nint> )resolve("glXGetProcAddressARB");
        }

        internal nint GetProcAddress(string name)
        {
            var bytes = System.Text.Encoding.ASCII.GetBytes(name + '\0');
            fixed (byte* p = bytes)
                return _getProc(p);
        }

        internal void Release()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                _release?.Invoke();
        }

        internal XErrorTrap Trap(nint display) => new(this, display);
    }

    // X errors are asynchronous and the default handler can terminate the
    // process. Serialize our short binding/creation traps, drain old errors
    // first, and forward errors from every unrelated display/thread unchanged.
    internal sealed class XErrorTrap : IDisposable
    {
        // This shared source is compiled into GL, GLES and Skia assemblies.
        // XSetErrorHandler is process-global, so an assembly-local monitor is
        // insufficient when two backends create contexts concurrently.
        private static readonly Mutex Gate = new(false, "Mxui.X11.ErrorTrap." + Environment.ProcessId);
        [ThreadStatic]
        private static XErrorTrap? _active;
        private static nint _previous;
        private readonly GlxApi _api;
        private readonly nint _display;
        private int _error;
        private bool _closed;
        internal XErrorTrap(GlxApi api, nint display)
        {
            try
            {
                Gate.WaitOne();
            }
            catch (AbandonedMutexException)
            { /* The mutex was acquired. */
            }

            _api = api;
            _display = display;
            api.LockDisplay(display);
            api.Sync(display, 0);
            _active = this;
            _previous = api.SetErrorHandler((nint)(delegate* unmanaged[Cdecl]<nint, XError*, int> )&OnError);
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct XError
        {
            internal int Type;
            internal nint Display;
            internal nuint Resource, Serial;
            internal byte Error, Request, Minor;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        private static int OnError(nint display, XError* error)
        {
            var active = _active;
            if (active is not null && display == active._display)
            {
                active._error = error->Error;
                return 0;
            }

            var previous = (delegate* unmanaged[Cdecl]<nint, XError*, int> )_previous;
            return previous == null ? 0 : previous(display, error);
        }

        internal void Check(string operation)
        {
            _api.Sync(_display, 0);
            if (_error != 0)
                throw new InvalidOperationException($"{operation} failed (X11 error {_error}).");
        }

        public void Dispose()
        {
            if (_closed)
                return;
            _closed = true;
            _api.Sync(_display, 0);
            _api.SetErrorHandler(_previous);
            _active = null;
            _api.UnlockDisplay(_display);
            Gate.ReleaseMutex();
        }
    }
}
