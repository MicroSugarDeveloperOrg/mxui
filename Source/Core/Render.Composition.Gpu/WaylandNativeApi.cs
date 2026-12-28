using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.Rendering.IndependentGpu;

// Fixed Wayland protocol ABI, not a runtime object/type parser. Keep libraries and interface
// metadata alive for the process: libwayland proxies retain these pointers until disconnect.
internal sealed unsafe partial class WaylandNativeApi
{
    internal static readonly Lazy<WaylandNativeApi> Shared = new(() => new());
    private readonly nint _client, _egl;
    [DllImport("libdl.so.2", EntryPoint = "dlopen")] private static extern nint Open(string name, int flags);
    [DllImport("libdl.so.2", EntryPoint = "dlsym")] private static extern nint Symbol(nint library, string name);
    [StructLayout(LayoutKind.Explicit)] internal struct Argument
    {
        [FieldOffset(0)] internal nint Pointer;
        [FieldOffset(0)] internal int Integer;
        [FieldOffset(0)] internal uint Unsigned;
    }
    [StructLayout(LayoutKind.Sequential)] private struct Interface
    { internal nint Name; internal int Version, MethodCount; internal nint Methods; internal int EventCount; internal nint Events; }
    [StructLayout(LayoutKind.Sequential)] private struct Message
    { internal nint Name, Signature, Types; }
    internal readonly nint RegistryInterface, CompositorInterface, SubcompositorInterface, SurfaceInterface, SubsurfaceInterface, RegionInterface, ViewporterInterface, ViewportInterface;
    internal readonly delegate* unmanaged[Cdecl]<nint, uint, nint, uint, uint, Argument*, nint> Marshal;
    internal readonly delegate* unmanaged[Cdecl]<nint, uint> Version;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint> CreateQueue, Wrapper;
    internal readonly delegate* unmanaged[Cdecl]<nint, void> DestroyQueue, DestroyProxy, DestroyWrapper;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, void> SetQueue;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint*, nint, int> AddListener;
    internal readonly delegate* unmanaged[Cdecl]<nint, nint, int> Roundtrip, DispatchPending;
    internal readonly delegate* unmanaged[Cdecl]<nint, int> Flush, DisplayError;
    internal readonly delegate* unmanaged[Cdecl]<nint, int, int, nint> CreateEglWindow;
    internal readonly delegate* unmanaged[Cdecl]<nint, int, int, int, int, void> ResizeEglWindow;
    internal readonly delegate* unmanaged[Cdecl]<nint, void> DestroyEglWindow;
    private WaylandNativeApi()
    {
        _client = Open("libwayland-client.so.0", 2); _egl = Open("libwayland-egl.so.1", 2);
        if (_client == 0 || _egl == 0) throw new NotSupportedException("System Wayland client/EGL libraries are unavailable.");
        Marshal = (delegate* unmanaged[Cdecl]<nint, uint, nint, uint, uint, Argument*, nint>)C("wl_proxy_marshal_array_flags");
        Version = (delegate* unmanaged[Cdecl]<nint, uint>)C("wl_proxy_get_version");
        CreateQueue = (delegate* unmanaged[Cdecl]<nint, nint>)C("wl_display_create_queue");
        Wrapper = (delegate* unmanaged[Cdecl]<nint, nint>)C("wl_proxy_create_wrapper");
        DestroyWrapper = (delegate* unmanaged[Cdecl]<nint, void>)C("wl_proxy_wrapper_destroy");
        SetQueue = (delegate* unmanaged[Cdecl]<nint, nint, void>)C("wl_proxy_set_queue");
        DestroyQueue = (delegate* unmanaged[Cdecl]<nint, void>)C("wl_event_queue_destroy");
        DestroyProxy = (delegate* unmanaged[Cdecl]<nint, void>)C("wl_proxy_destroy");
        AddListener = (delegate* unmanaged[Cdecl]<nint, nint*, nint, int>)C("wl_proxy_add_listener");
        Roundtrip = (delegate* unmanaged[Cdecl]<nint, nint, int>)C("wl_display_roundtrip_queue");
        DispatchPending = (delegate* unmanaged[Cdecl]<nint, nint, int>)C("wl_display_dispatch_queue_pending");
        Flush = (delegate* unmanaged[Cdecl]<nint, int>)C("wl_display_flush");
        DisplayError = (delegate* unmanaged[Cdecl]<nint, int>)C("wl_display_get_error");
        CreateEglWindow = (delegate* unmanaged[Cdecl]<nint, int, int, nint>)E("wl_egl_window_create");
        ResizeEglWindow = (delegate* unmanaged[Cdecl]<nint, int, int, int, int, void>)E("wl_egl_window_resize");
        DestroyEglWindow = (delegate* unmanaged[Cdecl]<nint, void>)E("wl_egl_window_destroy");
        RegistryInterface = C("wl_registry_interface"); CompositorInterface = C("wl_compositor_interface");
        SubcompositorInterface = C("wl_subcompositor_interface"); SurfaceInterface = C("wl_surface_interface");
        SubsurfaceInterface = C("wl_subsurface_interface"); RegionInterface = C("wl_region_interface");
        // wp_viewporter v1 is a stable protocol. Its two interfaces have no events.
        ViewportInterface = AllocateInterface("wp_viewport", 3); ViewporterInterface = AllocateInterface("wp_viewporter", 2);
        SetMessage(ViewportInterface, 0, "destroy", "", null);
        SetMessage(ViewportInterface, 1, "set_source", "ffff", null);
        SetMessage(ViewportInterface, 2, "set_destination", "ii", null);
        SetMessage(ViewporterInterface, 0, "destroy", "", null);
        SetMessage(ViewporterInterface, 1, "get_viewport", "no", new[] { ViewportInterface, SurfaceInterface });
    }
    private nint C(string name) => Lookup(_client, name);
    private nint E(string name) => Lookup(_egl, name);
    private static nint Lookup(nint library, string name) => Symbol(library, name) is var p && p != 0 ? p : throw new EntryPointNotFoundException(name);
    private static nint AllocateInterface(string name, int count, int eventCount = 0)
    {
        var p = (Interface*)System.Runtime.InteropServices.Marshal.AllocHGlobal(sizeof(Interface));
        *p = new() { Name = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi(name), Version = 1, MethodCount = count,
            Methods = count == 0 ? 0 : System.Runtime.InteropServices.Marshal.AllocHGlobal(sizeof(Message) * count), EventCount = eventCount,
            Events = eventCount == 0 ? 0 : System.Runtime.InteropServices.Marshal.AllocHGlobal(sizeof(Message) * eventCount) };
        return (nint)p;
    }
    private static void SetMessage(nint type, int opcode, string name, string signature, nint[]? types, bool isEvent = false)
    {
        var p = (Message*)(isEvent ? ((Interface*)type)->Events : ((Interface*)type)->Methods) + opcode;
        *p = new() { Name = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi(name), Signature = System.Runtime.InteropServices.Marshal.StringToHGlobalAnsi(signature) };
        if (types is null) return;
        p->Types = System.Runtime.InteropServices.Marshal.AllocHGlobal(types.Length * sizeof(nint));
        for (var i = 0; i < types.Length; i++) ((nint*)p->Types)[i] = types[i];
    }
    internal nint New(nint proxy, uint opcode, nint type, uint version, Argument* args) => Marshal(proxy, opcode, type, version, 0, args);
    internal void Request(nint proxy, uint opcode, Argument* args = null) => Marshal(proxy, opcode, 0, Version(proxy), 0, args);
    internal void Destroy(nint proxy) { if (proxy != 0) Marshal(proxy, 0, 0, Version(proxy), 1, null); }
    internal nint Bind(nint registry, uint name, nint type, uint version)
    {
        Argument* a = stackalloc Argument[4]; a[0].Unsigned = name; a[1].Pointer = ((Interface*)type)->Name; a[2].Unsigned = version; a[3].Pointer = 0;
        return New(registry, 0, type, version, a);
    }
}
