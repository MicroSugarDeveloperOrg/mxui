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
// Native-only capture. The toolkit's context stays on its owner thread. The
// worker owns its drawable/context, borrowing only the source share group/display.
internal abstract unsafe partial class NativeGlSharedContext : IDisposable
{
    internal abstract nint Resolve(string name);
    internal abstract void MakeCurrent();
    public abstract void Dispose();
    internal sealed record Source(Func<NativeGlSharedContext> Create, Func<bool> IsCurrent, Action? Cancel = null);
    // Independent native peers drain accepted CPU recording before owner teardown.
    // Only a coordinated host peer may cancel a wait for the consumer scope.
    internal virtual IDisposable? EnterCurrent(CancellationToken cancellation) { MakeCurrent(); return null; }
    internal virtual void Retire(Action cleanup) { try { MakeCurrent(); cleanup(); } finally { Dispose(); } }
    private sealed class Supplied(IGlWorkerContext context) : NativeGlSharedContext
    {
        internal override nint Resolve(string name) => context.Resolve(name);
        internal override void MakeCurrent() => throw new InvalidOperationException("Enter the coordinated host context scope.");
        internal override IDisposable EnterCurrent(CancellationToken cancellation) => context.EnterCurrent(cancellation);
        internal override void Retire(Action cleanup) => context.Retire(cleanup);
        public override void Dispose() => context.Retire(() => { });
    }
    internal static Source Capture(bool es, Func<IGlWorkerContext>? factory = null)
    {
        if (factory is not null) { var peer = factory(); return new(() => new Supplied(peer), () => peer.IsConsumerCurrent, () => peer.Retire(() => { })); }
        if (OperatingSystem.IsWindows() && wglGetCurrentContext()is var wglContext && wglContext != 0)
        {
            var dc = wglGetCurrentDC();
            var pixel = GetPixelFormat(dc);
            var create = wglGetProcAddress("wglCreateContextAttribsARB");
            if (create == 0 || pixel == 0)
                throw new NotSupportedException("WGL context sharing unavailable.");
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
            // Some WGL ICDs reject creating a share-group peer while its source
            // is current on another thread (ERROR_BUSY). Create the noncurrent
            // peer on the owner; all worker drawing uses its independent DC.
            var peer = ((delegate* unmanaged<nint, nint, int*, nint> )create)(dc, wglContext, attributes);
            if (peer == 0)
                throw new NotSupportedException($"Shared WGL creation failed: 0x{Marshal.GetLastSystemError():x}.");
            return new(() => new Wgl(Interlocked.Exchange(ref peer, 0), pixel), () => wglGetCurrentContext() == wglContext, () =>
            {
                var unused = Interlocked.Exchange(ref peer, 0);
                if (unused != 0)
                    wglDeleteContext(unused);
            });
        }

        if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid() && TryCaptureGlx(es, out var glx))
            return glx!;

        var egl = Load(OperatingSystem.IsWindows() ? "libEGL.dll" : OperatingSystem.IsAndroid() ? "libEGL.so" : "libEGL.so.1");
        try
        {
            var get = (delegate* unmanaged<nint> )Export(egl, "eglGetCurrentContext");
            var context = get();
            var display = ((delegate* unmanaged<nint> )Export(egl, "eglGetCurrentDisplay"))();
            if (context == 0 || display == 0)
                throw new NotSupportedException("No current native WGL, GLX or EGL context for background transport.");
            var vendor = Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, int, nint> )Export(egl, "eglQueryString"))(display, 0x3053)) ?? "";
            var version = Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, int, nint>)Export(egl, "eglQueryString"))(display, 0x3054)) ?? "";
            if ((vendor + version).Contains("ANGLE", StringComparison.OrdinalIgnoreCase))
            {
                var extensions = Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, int, nint>)Export(egl, "eglQueryString"))(display, 0x3055)) ?? "";
                var reason = extensions.Split(' ').Contains("EGL_ANGLE_context_virtualization")
                    ? "Independent virtualization groups and native device synchronization have not been validated for this ANGLE build."
                    : "EGL_ANGLE_context_virtualization is unavailable; independent concurrent contexts cannot be requested through that extension.";
                // Extension presence alone does not establish D3D/Metal/GL
                // backend thread safety, nor can eglQueryContext retrieve an
                // existing context's virtualization group by this extension.
                throw new NotSupportedException($"ANGLE background submission is unavailable ({vendor}; {version}). {reason} Use the explicit foreground session; no implicit fallback is performed.");
            }
            int config;
            var query = (delegate* unmanaged<nint, nint, int, int*, int> )Export(egl, "eglQueryContext");
            if (query(display, context, 0x3028, &config) == 0)
                throw new InvalidOperationException("Cannot query EGL source configuration.");
            var capturedConfig = config;
            var libraryName = OperatingSystem.IsWindows() ? "libEGL.dll" : OperatingSystem.IsAndroid() ? "libEGL.so" : "libEGL.so.1";
            // The backend GlApi keeps the source GL library alive. Resolve the
            // current context afresh rather than retaining a freed library pointer.
            return new(() => new Egl(libraryName, display, context, capturedConfig, es), () => CurrentEgl(libraryName) == context);
        }
        finally
        {
            Free(egl);
        }
    }

    private static nint CurrentEgl(string name)
    {
        var library = Load(name);
        try
        {
            return ((delegate* unmanaged<nint> )Export(library, "eglGetCurrentContext"))();
        }
        finally
        {
            Free(library);
        }
    }

    private static nint Load(string name)
    {
        var value = OperatingSystem.IsAndroid() ? dlopen(name, 2) : NativeLibrary.Load(name);
        if (value == 0)
            throw new NotSupportedException("Native context library unavailable: " + name);
        return value;
    }

    private static nint Export(nint library, string name)
    {
        var value = OperatingSystem.IsAndroid() ? dlsym(library, name) : NativeLibrary.GetExport(library, name);
        if (value == 0)
            throw new EntryPointNotFoundException(name);
        return value;
    }

    private static void Free(nint value)
    {
        if (OperatingSystem.IsAndroid())
            dlclose(value);
        else
            NativeLibrary.Free(value);
    }

    private sealed class Egl : NativeGlSharedContext
    {
        private nint _library, _gl, _context, _surface;
        private readonly nint _display;
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private delegate* unmanaged<nint, nint, nint, nint, int> _make;
        internal Egl(string library, nint display, nint share, int configId, bool es)
        {
            _display = display;
            try
            {
                _library = Load(library);
                _gl = Load(OperatingSystem.IsWindows() ? "libGLESv2.dll" : OperatingSystem.IsAndroid() ? "libGLESv2.so" : es ? "libGLESv2.so.2" : "libOpenGL.so.0");
                var bind = (delegate* unmanaged<uint, int> )Export(_library, "eglBindAPI");
                if (bind(es ? 0x30a0u : 0x30a2u) == 0)
                    throw new NotSupportedException("Cannot bind shared EGL API.");
                var choose = (delegate* unmanaged<nint, int*, nint*, int, int*, int> )Export(_library, "eglChooseConfig");
                int* attributes = stackalloc int[]
                {
                    0x3028,
                    configId,
                    0x3038
                };
                nint config;
                int count;
                if (choose(display, attributes, &config, 1, &count) == 0 || count != 1)
                    throw new NotSupportedException("Shared EGL configuration unavailable.");
                var create = (delegate* unmanaged<nint, nint, nint, int*, nint> )Export(_library, "eglCreateContext");
                int* ca = stackalloc int[]
                {
                    0x3098,
                    3,
                    0x30fb,
                    es ? 0 : 3,
                    0x3038
                };
                if (es)
                    ca[2] = 0x3038;
                _context = create(display, config, share, ca);
                if (_context == 0)
                    throw new NotSupportedException("Driver rejected actual EGL context sharing.");
                var pbuffer = (delegate* unmanaged<nint, nint, int*, nint> )Export(_library, "eglCreatePbufferSurface");
                int* pa = stackalloc int[]
                {
                    0x3057,
                    1,
                    0x3056,
                    1,
                    0x3038
                };
                _surface = pbuffer(display, config, pa);
                if (_surface == 0)
                {
                    var extensions = Marshal.PtrToStringAnsi(((delegate* unmanaged<nint, int, nint> )Export(_library, "eglQueryString"))(display, 0x3055)) ?? "";
                    if (!extensions.Split(' ').Contains("EGL_KHR_surfaceless_context"))
                        throw new NotSupportedException("Shared EGL context requires a pbuffer or surfaceless-context extension.");
                    ((delegate* unmanaged<int> )Export(_library, "eglGetError"))();
                }

                _make = (delegate* unmanaged<nint, nint, nint, nint, int> )Export(_library, "eglMakeCurrent");
                MakeCurrent();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal override void MakeCurrent()
        {
            _make(_display, 0, 0, 0);
            if (_make(_display, _surface, _surface, _context) == 0)
                throw new InvalidOperationException("Shared EGL make-current failed.");
        }

        internal override nint Resolve(string name)
        {
            var bytes = Encoding.ASCII.GetBytes(name + '\0');
            nint value;
            fixed (byte* p = bytes)
                value = ((delegate* unmanaged<byte*, nint> )Export(_library, "eglGetProcAddress"))(p);
            if (value == 0)
                value = Export(_gl, name);
            return value;
        }

        public override void Dispose()
        {
            if (Environment.CurrentManagedThreadId != _thread)
                throw new InvalidOperationException("Dispose EGL worker context on its owner.");
            if (_library == 0)
                return;
            if (_make != null)
                _make(_display, 0, 0, 0);
            if (_surface != 0)
                ((delegate* unmanaged<nint, nint, int> )Export(_library, "eglDestroySurface"))(_display, _surface);
            if (_context != 0)
                ((delegate* unmanaged<nint, nint, int> )Export(_library, "eglDestroyContext"))(_display, _context);
            _surface = _context = 0;
            if (_gl != 0)
                Free(_gl);
            Free(_library);
            _gl = _library = 0;
        // Never terminate the borrowed EGLDisplay (GTK/Android/ANGLE owner).
        }
    }

    private sealed class Wgl : NativeGlSharedContext
    {
        private nint _window, _dc, _context, _library;
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly string _class = "Mxui.GlWorker." + Guid.NewGuid().ToString("N");
        private ushort _atom;
        internal Wgl(nint context, int pixel)
        {
            _context = context;
            try
            {
                _library = NativeLibrary.Load("opengl32.dll");
                var user = NativeLibrary.Load("user32.dll");
                try
                {
                    var wc = new WindowClass
                    {
                        Style = 0x20,
                        Procedure = NativeLibrary.GetExport(user, "DefWindowProcW"),
                        Instance = GetModuleHandleW(null),
                        Name = _class
                    };
                    _atom = RegisterClassW(ref wc);
                    if (_atom == 0)
                        throw new InvalidOperationException("Cannot create worker own-DC class.");
                }
                finally
                {
                    NativeLibrary.Free(user);
                }

                _window = CreateWindowExW(0, _class, "", 0, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
                if (_window == 0 || (_dc = GetDC(_window)) == 0)
                    throw new InvalidOperationException("Cannot create independent worker drawable.");
                var format = new PixelFormat
                {
                    Size = 40,
                    Version = 1
                };
                if (DescribePixelFormat(_dc, pixel, 40, ref format) == 0 || !SetPixelFormat(_dc, pixel, ref format))
                    throw new NotSupportedException("Shared WGL pixel format unavailable.");
                MakeCurrent();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal override void MakeCurrent()
        {
            // The worker retains its own binding between jobs. Rebinding the same
            // context and drawable has triggered access violations in the AMD ICD.
            if (_context != 0 && wglGetCurrentContext() == _context && wglGetCurrentDC() == _dc)
                return;
            if (!wglMakeCurrent(_dc, _context))
                throw new InvalidOperationException("Shared WGL make-current failed.");
        }

        internal override nint Resolve(string name)
        {
            var p = wglGetProcAddress(name);
            if (p == 0 || p == 1 || p == 2 || p == 3 || p == -1)
                NativeLibrary.TryGetExport(_library, name, out p);
            return p;
        }

        public override void Dispose()
        {
            if (Environment.CurrentManagedThreadId != _thread)
                throw new InvalidOperationException("Dispose WGL worker context on its owner.");
            if (_context != 0)
            {
                wglMakeCurrent(0, 0);
                wglDeleteContext(_context);
                _context = 0;
            }

            if (_dc != 0)
            {
                ReleaseDC(_window, _dc);
                _dc = 0;
            }

            if (_window != 0)
            {
                DestroyWindow(_window);
                _window = 0;
            }

            if (_atom != 0)
            {
                UnregisterClassW(_class, GetModuleHandleW(null));
                _atom = 0;
            }

            if (_library != 0)
            {
                NativeLibrary.Free(_library);
                _library = 0;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? Menu, Name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PixelFormat
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift, AlphaBits, AlphaShift, AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits, DepthBits, StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassW(ref WindowClass wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool UnregisterClassW(string name, nint instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint extended, string name, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")]
    private static extern int GetPixelFormat(nint dc);
    [DllImport("gdi32.dll")]
    private static extern int DescribePixelFormat(nint dc, int index, uint size, ref PixelFormat format);
    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetPixelFormat(nint dc, int index, ref PixelFormat format);
    [DllImport("opengl32.dll")]
    private static extern nint wglGetCurrentContext();
    [DllImport("opengl32.dll")]
    private static extern nint wglGetCurrentDC();
    [DllImport("opengl32.dll")]
    private static extern nint wglGetProcAddress([MarshalAs(UnmanagedType.LPStr)] string name);
    [DllImport("opengl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32.dll")]
    private static extern bool wglDeleteContext(nint context);
    [DllImport("libdl.so")]
    private static extern nint dlopen(string name, int flags);
    [DllImport("libdl.so")]
    private static extern nint dlsym(nint lib, string name);
    [DllImport("libdl.so")]
    private static extern int dlclose(nint lib);
}
