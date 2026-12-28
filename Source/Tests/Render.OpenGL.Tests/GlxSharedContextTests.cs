using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.Rendering.OpenGL;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.OpenGl.Tests;
// Native ABI and ownership tests, deliberately separate from hardware pixel
// tests: Windows stubs cannot certify a Linux GLX driver/toolkit runtime.
[TestClass, DoNotParallelize]
public sealed unsafe class GlxSharedContextTests
{
    private static readonly ConcurrentQueue<string> Calls = new();
    [ThreadStatic]
    private static nint _current;
    private static nint _extensions, _handler;
    private static bool _reject, _bindingFailure, _queryFailure, _wrongCount, _indirect, _indirectPeer, _missingFunction;
    private static int _asyncError, _releaseCount, _forwarded, _screen, _config, _profile;
    private static nint _share;
    [TestInitialize]
    public void Initialize()
    {
        while (Calls.TryDequeue(out _))
        {
        }

        _current = 31;
        _handler = (nint)(delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )&PreviousError;
        _extensions = Marshal.StringToCoTaskMemAnsi("GLX_ARB_create_context GLX_ARB_create_context_profile GLX_EXT_create_context_es2_profile");
        _reject = _bindingFailure = _queryFailure = _wrongCount = _indirect = _indirectPeer = _missingFunction = false;
        _asyncError = _releaseCount = _forwarded = _screen = _config = _profile = 0;
        _share = 0;
    }

    [TestCleanup]
    public void Cleanup() => Marshal.FreeCoTaskMem(_extensions);
    private static NativeGlSharedContext.GlxApi Api() => new(Resolve, () => _releaseCount++);
    private static bool IsCurrent(nint display, nint context) => display == 11 && _current == context;
    private static nint Resolve(string name) => name switch
    {
        "glXGetCurrentDisplay" => (nint)(delegate* unmanaged<nint> )&Display,
        "glXGetCurrentContext" => (nint)(delegate* unmanaged<nint> )&Current,
        "glXQueryContext" => (nint)(delegate* unmanaged<nint, nint, int, int*, int> )&Query,
        "glXIsDirect" => (nint)(delegate* unmanaged<nint, nint, int> )&Direct,
        "glXQueryExtensionsString" => (nint)(delegate* unmanaged<nint, int, nint> )&Extensions,
        "glXChooseFBConfig" => (nint)(delegate* unmanaged<nint, int, int*, int*, nint> )&Choose,
        "glXMakeContextCurrent" => (nint)(delegate* unmanaged<nint, nuint, nuint, nint, int> )&Bind,
        "glXDestroyContext" => (nint)(delegate* unmanaged<nint, nint, void> )&Destroy,
        "glXGetProcAddressARB" => (nint)(delegate* unmanaged<byte*, nint> )&Proc,
        "XFree" => (nint)(delegate* unmanaged<nint, int> )&Free,
        "XLockDisplay" => (nint)(delegate* unmanaged<nint, void> )&Lock,
        "XUnlockDisplay" => (nint)(delegate* unmanaged<nint, void> )&Unlock,
        "XSync" => (nint)(delegate* unmanaged<nint, int, int> )&Sync,
        "XSetErrorHandler" => (nint)(delegate* unmanaged<nint, nint> )&SetHandler,
        _ => throw new EntryPointNotFoundException(name)};
    [TestMethod]
    public void ActualShareConfigScreenSurfacelessOwnershipAndThreadTransfer()
    {
        var source = NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent);
        Assert.AreEqual((nint)31, _share);
        Assert.AreEqual(47, _config);
        Assert.AreEqual(2, _screen);
        Assert.AreEqual(1, _profile);
        Assert.IsTrue(source.IsCurrent());
        _current = 99;
        Assert.IsFalse(source.IsCurrent());
        _current = 31;
        Exception? failure = null;
        using var bound = new ManualResetEventSlim();
        using var finish = new ManualResetEventSlim();
        NativeGlSharedContext? worker = null;
        var thread = new Thread(() =>
        {
            try
            {
                worker = source.Create();
                bound.Set();
                finish.Wait(TimeSpan.FromSeconds(5));
                worker.MakeCurrent(); // Already current: no extra XSync roundtrip.
                worker.Dispose();
                worker.Dispose();
            }
            catch (Exception error)
            {
                failure = error;
                bound.Set();
            }
        });
        thread.Start();
        try
        {
            Assert.IsTrue(bound.Wait(TimeSpan.FromSeconds(5)));
            Assert.IsNull(failure);
            Assert.ThrowsExactly<InvalidOperationException>(() => worker!.MakeCurrent());
            Assert.ThrowsExactly<InvalidOperationException>(() => worker!.Dispose());
            Assert.ThrowsExactly<InvalidOperationException>(() => source.Create());
            source.Cancel!(); // Claimed by worker: must not delete against UI.
        }
        finally
        {
            finish.Set();
            Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)));
        }

        Assert.IsNull(failure);
        source.Cancel!();
        Assert.AreEqual(1, _releaseCount);
        Assert.IsTrue(source.IsCurrent(), "The consumer context survives worker close.");
        Assert.AreEqual(1, Calls.Count(s => s == "bind:71:0:0"));
        Assert.AreEqual(1, Calls.Count(s => s == "destroy:71"));
        Assert.AreEqual(Calls.Count(s => s == "lock"), Calls.Count(s => s == "unlock"));
    }

    [TestMethod]
    public void CancellationBeforeThreadStartDeletesOnlyPeerAndReleasesLibrariesOnce()
    {
        var source = NativeGlSharedContext.CaptureGlx(Api(), true, IsCurrent);
        Assert.AreEqual(4, _profile);
        source.Cancel!();
        source.Cancel!();
        Assert.ThrowsExactly<InvalidOperationException>(() => source.Create());
        Assert.IsTrue(source.IsCurrent());
        Assert.AreEqual(1, _releaseCount);
        Assert.AreEqual(1, Calls.Count(s => s == "destroy:71"));
        Assert.AreEqual(0, Calls.Count(s => s.StartsWith("bind:")));
    }

    [TestMethod]
    public void DriverCreationFailureFreesConfigRestoresHandlerAndUnlocksDisplay()
    {
        _reject = true;
        Assert.ThrowsExactly<NotSupportedException>(() => NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent));
        Assert.AreEqual(1, _releaseCount);
        Assert.AreEqual(1, Calls.Count(s => s == "free"));
        Assert.AreEqual(0, Calls.Count(s => s.StartsWith("destroy:")));
        Assert.AreEqual((nint)(delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )&PreviousError, _handler);
        Assert.AreEqual(Calls.Count(s => s == "lock"), Calls.Count(s => s == "unlock"));
    }

    [TestMethod]
    public void AsynchronousXErrorDoesNotEscapeIntoProcessDefaultHandler()
    {
        _asyncError = 8;
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent));
        StringAssert.Contains(error.Message, "X11 error 8");
        Assert.AreEqual(0, _forwarded);
        Assert.AreEqual(1, Calls.Count(s => s == "destroy:71"));
        Assert.AreEqual(1, _releaseCount);
    }

    [TestMethod]
    public void UnrelatedDisplayErrorsAreForwardedToTheToolkitHandler()
    {
        var api = Api();
        using (var trap = api.Trap(11))
        {
            var error = new NativeGlSharedContext.XErrorTrap.XError
            {
                Display = 12,
                Error = 9
            };
            ((delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )_handler)(12, &error);
            // Another native thread must retain the toolkit's error policy even
            // when its display matches ours; it is outside our request scope.
            Task.Run(() =>
            {
                var other = new NativeGlSharedContext.XErrorTrap.XError
                {
                    Display = 11,
                    Error = 9
                };
                ((delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )_handler)(11, &other);
            }).GetAwaiter().GetResult();
            trap.Check("unrelated");
        }

        api.Release();
        Assert.AreEqual(2, _forwarded);
    }

    [TestMethod]
    public void FailedWorkerBindingCleansUpPeerAndCompletesTransfer()
    {
        var source = NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent);
        _bindingFailure = true;
        var error = Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => source.Create())).GetAwaiter().GetResult();
        StringAssert.Contains(error.Message, "make-current failed");
        source.Cancel!();
        Assert.AreEqual(1, Calls.Count(s => s == "destroy:71"));
        Assert.AreEqual(1, _releaseCount);
        Assert.IsTrue(source.IsCurrent());
    }

    [TestMethod]
    public void FailedEarlyXlibInitializationRefusesOnlyTheBackgroundTransport()
    {
        const string capability = "MicroSugar.Mxui.X11.ThreadInitializationFailed";
        AppContext.TryGetSwitch(capability, out var previous);
        try
        {
            AppContext.SetSwitch(capability, true);
            var error = Assert.ThrowsExactly<NotSupportedException>(() => NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent));
            StringAssert.Contains(error.Message, "Xlib thread initialization failed");
            Assert.AreEqual((nint)31, _current);
            Assert.AreEqual(1, _releaseCount);
            Assert.AreEqual(0, Calls.Count);
        }
        finally
        {
            AppContext.SetSwitch(capability, previous);
        }
    }

    [TestMethod]
    public void DriverCannotSilentlyDowngradeTheWorkerToIndirectRendering()
    {
        _indirectPeer = true;
        var error = Assert.ThrowsExactly<NotSupportedException>(() => NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent));
        StringAssert.Contains(error.Message, "indirect GLX worker");
        Assert.AreEqual(1, Calls.Count(s => s == "destroy:71"));
        Assert.AreEqual(1, _releaseCount);
        Assert.IsTrue(IsCurrent(11, 31));
    }

    [TestMethod]
    [DataRow("query")]
    [DataRow("config")]
    [DataRow("indirect")]
    [DataRow("function")]
    [DataRow("extension")]
    public void InvalidSourceCapabilitiesFailBeforeWorkerStarts(string failure)
    {
        switch (failure)
        {
            case "query":
                _queryFailure = true;
                break;
            case "config":
                _wrongCount = true;
                break;
            case "indirect":
                _indirect = true;
                break;
            case "function":
                _missingFunction = true;
                break;
            case "extension":
                Marshal.FreeCoTaskMem(_extensions);
                _extensions = Marshal.StringToCoTaskMemAnsi("GLX_ARB_create_context");
                break;
        }

        Assert.ThrowsExactly<NotSupportedException>(() => NativeGlSharedContext.CaptureGlx(Api(), false, IsCurrent));
        Assert.AreEqual(1, _releaseCount);
        Assert.AreEqual(0, Calls.Count(s => s.StartsWith("bind:") || s.StartsWith("destroy:")));
    }

    [UnmanagedCallersOnly]
    private static nint Display() => 11;
    [UnmanagedCallersOnly]
    private static nint Current() => _current;
    [UnmanagedCallersOnly]
    private static int Direct(nint d, nint c) => _indirect || c == 71 && _indirectPeer ? 0 : 1;
    [UnmanagedCallersOnly]
    private static int Query(nint d, nint c, int attribute, int* value)
    {
        *value = attribute == 0x8013 ? 47 : 2;
        return _queryFailure ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    private static nint Extensions(nint d, int s) => _extensions;
    [UnmanagedCallersOnly]
    private static nint Choose(nint d, int s, int* a, int* count)
    {
        _screen = s;
        _config = a[1];
        *count = _wrongCount ? 0 : 1;
        var p = Marshal.AllocCoTaskMem(IntPtr.Size);
        *(nint*)p = 51;
        return p;
    }

    [UnmanagedCallersOnly]
    private static nint Create(nint d, nint config, nint share, int direct, int* a)
    {
        _share = share;
        _profile = a[5];
        return _reject ? 0 : 71;
    }

    [UnmanagedCallersOnly]
    private static int Bind(nint d, nuint draw, nuint read, nint c)
    {
        Calls.Enqueue($"bind:{c}:{draw}:{read}");
        if (_bindingFailure && c != 0)
            return 0;
        _current = c;
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void Destroy(nint d, nint c) => Calls.Enqueue($"destroy:{c}");
    [UnmanagedCallersOnly]
    private static int Free(nint p)
    {
        Calls.Enqueue("free");
        Marshal.FreeCoTaskMem(p);
        return 0;
    }

    [UnmanagedCallersOnly]
    private static void Lock(nint d) => Calls.Enqueue("lock");
    [UnmanagedCallersOnly]
    private static void Unlock(nint d) => Calls.Enqueue("unlock");
    [UnmanagedCallersOnly]
    private static int Sync(nint d, int discard)
    {
        // Deliver an async creation error only once a trap is installed.
        if (_asyncError != 0 && _handler != (nint)(delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )&PreviousError)
        {
            var error = new NativeGlSharedContext.XErrorTrap.XError
            {
                Display = d,
                Error = (byte)_asyncError
            };
            _asyncError = 0;
            ((delegate* unmanaged[Cdecl]<nint, NativeGlSharedContext.XErrorTrap.XError*, int> )_handler)(d, &error);
        }

        return 0;
    }

    [UnmanagedCallersOnly]
    private static nint SetHandler(nint handler)
    {
        var old = _handler;
        _handler = handler;
        return old;
    }

    [UnmanagedCallersOnly]
    private static nint Proc(byte* name) => _missingFunction ? 0 : (nint)(delegate* unmanaged<nint, nint, nint, int, int*, nint> )&Create;
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static int PreviousError(nint d, NativeGlSharedContext.XErrorTrap.XError* error)
    {
        _forwarded++;
        return 0;
    }
}
