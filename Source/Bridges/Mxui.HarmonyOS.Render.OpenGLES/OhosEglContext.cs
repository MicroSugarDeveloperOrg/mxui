using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS.Rendering.OpenGLES;

/// <summary>
/// Injectable EGL operations enabling full offline verification of context/surface
/// lifecycle and foldable resize-rebuild invariants without a device GPU.
/// </summary>
internal interface IOhosEglOps
{
    nint GetDisplay(nint displayId);
    bool Initialize(nint display, out int major, out int minor);
    bool ChooseConfig(nint display, ReadOnlySpan<int> attribs, out nint config);
    nint CreateContext(nint display, nint config, ReadOnlySpan<int> attribs);
    bool DestroyContext(nint display, nint context);
    nint CreateWindowSurface(nint display, nint config, nint nativeWindow, ReadOnlySpan<int> attribs);
    bool DestroySurface(nint display, nint surface);
    bool MakeCurrent(nint display, nint draw, nint read, nint context);
    bool SwapBuffers(nint display, nint surface);
    int GetError();
    nint GetCurrentDisplay();
    nint GetCurrentContext();
    nint GetCurrentSurface(int readdraw);
}

internal sealed unsafe class NativeOhosEglOps : IOhosEglOps
{
    public static readonly NativeOhosEglOps Instance = new();

    public nint GetDisplay(nint displayId) => Abi.eglGetDisplay(displayId);

    public bool Initialize(nint display, out int major, out int minor)
    {
        int maj = 0, min = 0;
        bool ok = Abi.eglInitialize(display, (nint)(&maj), (nint)(&min)) != 0;
        major = maj;
        minor = min;
        return ok;
    }

    public bool ChooseConfig(nint display, ReadOnlySpan<int> attribs, out nint config)
    {
        nint selected = 0;
        int numConfig = 0;
        fixed (int* a = attribs)
        {
            bool ok = Abi.eglChooseConfig(display, (nint)a, (nint)(&selected), 1, (nint)(&numConfig)) != 0;
            config = selected;
            return ok && numConfig > 0 && selected != 0;
        }
    }

    public nint CreateContext(nint display, nint config, ReadOnlySpan<int> attribs)
    {
        fixed (int* a = attribs)
            return Abi.eglCreateContext(display, config, OhosEglConstants.NoContext, (nint)a);
    }

    public bool DestroyContext(nint display, nint context)
        => Abi.eglDestroyContext(display, context) != 0;

    public nint CreateWindowSurface(nint display, nint config, nint nativeWindow, ReadOnlySpan<int> attribs)
    {
        fixed (int* a = attribs)
            return Abi.eglCreateWindowSurface(display, config, nativeWindow, (nint)a);
    }

    public bool DestroySurface(nint display, nint surface)
        => Abi.eglDestroySurface(display, surface) != 0;

    public bool MakeCurrent(nint display, nint draw, nint read, nint context)
        => Abi.eglMakeCurrent(display, draw, read, context) != 0;

    public bool SwapBuffers(nint display, nint surface)
        => Abi.eglSwapBuffers(display, surface) != 0;

    public int GetError() => Abi.eglGetError();
    public nint GetCurrentDisplay() => Abi.eglGetCurrentDisplay();
    public nint GetCurrentContext() => Abi.eglGetCurrentContext();
    public nint GetCurrentSurface(int readdraw) => Abi.eglGetCurrentSurface(readdraw);
}

/// <summary>
/// Owns this window's EGLSurface and a share of the thread's EGLContext. The process default EGLDisplay
/// is shared and is never terminated on Dispose (matching AndroidEglContext).
///
/// Foldable / resize hard invariant: whenever physical pixel width or height changes,
/// ResizeWindowSurfaceIfNeeded ALWAYS destroys the old EGLSurface and recreates it on
/// the current OHNativeWindow* while preserving EGLContext and GPU textures.
/// </summary>
internal sealed class OhosEglContext : IDisposable
{
    private readonly IOhosEglOps _egl;
    private nint _display;
    private nint _config;
    private nint _context;
    private nint _surface;
    private (int Width, int Height)? _surfaceSize;
    private SharedContext? _shared;

    // dGLES on the HarmonyOS x86_64 emulator corrupts glGetIntegerv replies when two
    // EGLContexts switch on the same thread (returning GL_KEEP / 0x1e00 for state queries).
    // Sharing one EGLContext per thread across surfaces avoids multi-context switching while
    // keeping each surface's own EGLSurface and OpenGlDrawingBackend resources isolated.
    // This is the one new surfaces join. A lost context leaves it at once, but lives until its last owner is gone.
    [ThreadStatic] private static SharedContext? t_shared;

    private sealed class SharedContext(nint display, nint config, nint context)
    {
        public readonly nint Display = display;
        public readonly nint Config = config;
        public readonly nint Context = context;
        public readonly List<OhosEglContext> Owners = [];
        public bool Lost;
    }

    public OhosEglContext(nint nativeWindow, (int Width, int Height) initialSize)
        : this(nativeWindow, initialSize, NativeOhosEglOps.Instance, shareContext: true)
    {
    }

    internal OhosEglContext(nint nativeWindow, (int Width, int Height) initialSize, IOhosEglOps egl, bool shareContext = false)
    {
        _egl = egl ?? throw new ArgumentNullException(nameof(egl));
        if (nativeWindow == 0)
            throw new ArgumentException("OHNativeWindow handle cannot be zero.", nameof(nativeWindow));

        try
        {
            if (shareContext && t_shared is { } existing)
            {
                _display = existing.Display;
                _config = existing.Config;
                _context = existing.Context;
                _shared = existing;
            }
            else
            {
                _display = _egl.GetDisplay(OhosEglConstants.DefaultDisplay);
                if (_display == OhosEglConstants.NoDisplay) throw Error("eglGetDisplay");
                if (!_egl.Initialize(_display, out _, out _)) throw Error("eglInitialize");

                ReadOnlySpan<int> configAttribs =
                [
                    OhosEglConstants.RenderableType, OhosEglConstants.OpenGlEs3Bit,
                    OhosEglConstants.SurfaceType, OhosEglConstants.WindowBit,
                    OhosEglConstants.RedSize, 8,
                    OhosEglConstants.GreenSize, 8,
                    OhosEglConstants.BlueSize, 8,
                    OhosEglConstants.AlphaSize, 8,
                    OhosEglConstants.DepthSize, 0,
                    OhosEglConstants.StencilSize, 0,
                    OhosEglConstants.None,
                ];
                if (!_egl.ChooseConfig(_display, configAttribs, out _config))
                    throw Error("eglChooseConfig ES3");

                ReadOnlySpan<int> contextAttribs = [OhosEglConstants.ContextClientVersion, 3, OhosEglConstants.None];
                _context = _egl.CreateContext(_display, _config, contextAttribs);
                if (_context == OhosEglConstants.NoContext)
                    throw Error("eglCreateContext ES3");

                if (shareContext)
                    t_shared = _shared = new SharedContext(_display, _config, _context);
            }
            _shared?.Owners.Add(this);

            SetWindowSurface(nativeWindow, initialSize);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public nint Context => _context;
    public nint Surface => _surface;
    public (int Width, int Height)? SurfaceSize => _surfaceSize;

    /// <summary>
    /// Recreates EGLSurface whenever pixel dimensions differ, even if the OHNativeWindow*
    /// pointer is reused across foldable inner/outer screen transitions.
    /// </summary>
    internal void ResizeWindowSurfaceIfNeeded(nint nativeWindow, (int Width, int Height) nextSize)
    {
        if (_surfaceSize is { } previous && previous == nextSize)
            return;
        SetWindowSurface(nativeWindow, nextSize);
    }

    internal void SetWindowSurface(nint nativeWindow, (int Width, int Height) size)
    {
        if (nativeWindow == 0)
            throw new ArgumentException("OHNativeWindow handle cannot be zero.", nameof(nativeWindow));

        if (_surface != OhosEglConstants.NoSurface)
        {
            if (_egl.GetCurrentContext() == _context &&
                (_egl.GetCurrentSurface(OhosEglConstants.Draw) == _surface || _egl.GetCurrentSurface(OhosEglConstants.Read) == _surface))
            {
                _egl.MakeCurrent(_display, OhosEglConstants.NoSurface, OhosEglConstants.NoSurface, OhosEglConstants.NoContext);
            }
            if (!_egl.DestroySurface(_display, _surface))
                throw Error("eglDestroySurface");
            _surface = OhosEglConstants.NoSurface;
            _surfaceSize = null;
        }

        ReadOnlySpan<int> attribs = [OhosEglConstants.None];
        nint created = _egl.CreateWindowSurface(_display, _config, nativeWindow, attribs);
        if (created == OhosEglConstants.NoSurface)
            throw Error("eglCreateWindowSurface");

        _surface = created;
        _surfaceSize = size;
    }

    internal IDisposable MakeCurrent(bool restoreWhenEmpty = true)
        => Bind(_surface, restoreWhenEmpty, out var error) ?? throw error!;

    /// <summary>Makes the context current to delete its resources. The system can destroy a window before its renderer
    /// lets go; then another surface of the same context serves. Null when the context cannot be used any more.</summary>
    internal IDisposable? MakeCurrentForRelease()
    {
        // A lost context can still be bound, but has nothing left to delete.
        if (_shared is { Lost: true }) return null;
        if (Bind(_surface, restoreWhenEmpty: true, out var error) is { } own) return own;
        if (_shared is { Lost: false } shared)
            foreach (var other in shared.Owners)
                if (!ReferenceEquals(other, this) && other._surface != OhosEglConstants.NoSurface &&
                    Bind(other._surface, restoreWhenEmpty: true, out _) is { } borrowed) return borrowed;
        HarmonyOSErrors.Log(error!);
        return null;
    }

    private IDisposable? Bind(nint surface, bool restoreWhenEmpty, out Exception? error)
    {
        error = null;
        nint prevDisplay = _egl.GetCurrentDisplay();
        nint prevContext = _egl.GetCurrentContext();
        nint prevDraw = _egl.GetCurrentSurface(OhosEglConstants.Draw);
        nint prevRead = _egl.GetCurrentSurface(OhosEglConstants.Read);
        if (prevDisplay == _display && prevContext == _context && prevDraw == surface && prevRead == surface)
            return NoOpScope.Instance;

        var scope = new CurrentScope(_egl, _display, prevDisplay, prevContext, prevDraw, prevRead, restoreWhenEmpty);
        if (_egl.MakeCurrent(_display, surface, surface, _context)) return scope;
        error = Error("eglMakeCurrent");
        try { scope.Dispose(); } catch (Exception restore) { error = new AggregateException(error, restore); }
        return null;
    }

    internal void Swap()
    {
        if (!_egl.SwapBuffers(_display, _surface))
            throw Error("eglSwapBuffers");
    }

    public void Dispose()
    {
        if (_display == OhosEglConstants.NoDisplay)
            return;

        if (_surface != OhosEglConstants.NoSurface)
        {
            if (_context != OhosEglConstants.NoContext && _egl.GetCurrentContext() == _context &&
                (_egl.GetCurrentSurface(OhosEglConstants.Draw) == _surface || _egl.GetCurrentSurface(OhosEglConstants.Read) == _surface))
            {
                _egl.MakeCurrent(_display, OhosEglConstants.NoSurface, OhosEglConstants.NoSurface, OhosEglConstants.NoContext);
            }
            _egl.DestroySurface(_display, _surface);
            _surface = OhosEglConstants.NoSurface;
            _surfaceSize = null;
        }
        if (_context != OhosEglConstants.NoContext)
        {
            _shared?.Owners.Remove(this);
            bool unused = _shared is not { Owners.Count: > 0 };
            if (unused && ReferenceEquals(_shared, t_shared)) t_shared = null;
            _shared = null;
            if (unused)
            {
                if (_egl.GetCurrentContext() == _context)
                    _egl.MakeCurrent(_display, OhosEglConstants.NoSurface, OhosEglConstants.NoSurface, OhosEglConstants.NoContext);
                _egl.DestroyContext(_display, _context);
            }
            _context = OhosEglConstants.NoContext;
        }
        // Intentionally never call eglTerminate / eglReleaseThread on the shared display.
        _display = OhosEglConstants.NoDisplay;
        _config = 0;
    }

    private Exception Error(string operation)
    {
        int code = _egl.GetError();
        // The next surface must start with a new context, whoever still holds this one.
        if (code == OhosEglConstants.ContextLost && _shared is { } shared)
        {
            shared.Lost = true;
            if (ReferenceEquals(shared, t_shared)) t_shared = null;
        }
        return new InvalidOperationException($"{operation} failed: EGL 0x{code:x}.");
    }

    private sealed class NoOpScope : IDisposable
    {
        public static readonly NoOpScope Instance = new();
        public void Dispose() { }
    }

    private sealed class CurrentScope(
        IOhosEglOps egl,
        nint ownedDisplay,
        nint prevDisplay,
        nint prevContext,
        nint prevDraw,
        nint prevRead,
        bool restoreWhenEmpty) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            bool empty = prevDisplay == OhosEglConstants.NoDisplay || prevContext == OhosEglConstants.NoContext;
            if (empty && !restoreWhenEmpty) return;
            egl.MakeCurrent(
                empty ? ownedDisplay : prevDisplay,
                empty ? OhosEglConstants.NoSurface : prevDraw,
                empty ? OhosEglConstants.NoSurface : prevRead,
                empty ? OhosEglConstants.NoContext : prevContext);
        }
    }
}
