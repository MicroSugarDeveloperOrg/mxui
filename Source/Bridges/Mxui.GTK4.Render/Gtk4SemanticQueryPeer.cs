using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4.Rendering;

[GObject.Subclass<Gtk.Button>(qualifiedName: "MxuiGtk4SemanticQueryPeer")]
internal partial class Gtk4SemanticQueryPeer
{
    internal Gtk4RenderSurfaceHost? QueryOwner;
    internal int SemanticId;
    private static bool _interfaceInstalled;
    internal static unsafe Gtk4SemanticQueryPeer NewQuery(Gtk4RenderSurfaceHost owner, int id)
    {
        // Register an interface implementation on our own GType before class initialization.
        // Never patch the inherited GtkButton/GtkWidget interface shared by unrelated widgets.
        if (!_interfaceInstalled && Gtk.Functions.GetMinorVersion() >= 10)
        {
            var info = new GObject.InterfaceInfo();
            using var infoHandle = info.Handle;
            Marshal.WriteIntPtr(info.Handle.DangerousGetHandle(), (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&InitInterface);
            GObject.Functions.TypeAddInterfaceStatic(GetGType(), GObject.Functions.TypeFromName("GtkAccessible"), info);
            _interfaceInstalled = true;
        }
        var peer = NewWithProperties([]); peer.QueryOwner = owner; peer.SemanticId = id;
        return peer;
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe void InitInterface(IntPtr data, IntPtr unused)
    {
        // GTK 4.10 added these stable interface slots. GirCore supplies their ABI layout.
        Marshal.WriteIntPtr(data, (int)Marshal.OffsetOf<Gtk.Internal.AccessibleInterfaceData>(nameof(Gtk.Internal.AccessibleInterfaceData.GetFirstAccessibleChild)),
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)&FirstChild);
        Marshal.WriteIntPtr(data, (int)Marshal.OffsetOf<Gtk.Internal.AccessibleInterfaceData>(nameof(Gtk.Internal.AccessibleInterfaceData.GetNextAccessibleSibling)),
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)&NextSibling);
        Marshal.WriteIntPtr(data, (int)Marshal.OffsetOf<Gtk.Internal.AccessibleInterfaceData>(nameof(Gtk.Internal.AccessibleInterfaceData.GetAccessibleParent)),
            (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)&QueryParent);
    }
    private static Gtk4SemanticQueryPeer? From(IntPtr instance) =>
        GObject.Internal.InstanceCache.TryGetObject(instance, out var peer) ? peer as Gtk4SemanticQueryPeer : null;
    private static IntPtr ReturnOwned(Gtk.Widget? peer) => peer is null ? IntPtr.Zero : GObject.Internal.Object.Ref(peer.Handle.DangerousGetHandle());
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static IntPtr FirstChild(IntPtr instance)
    {
        try { var peer = From(instance); return ReturnOwned(peer?.QueryOwner?.QueryFirstSemanticChild(peer.SemanticId)); }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); return IntPtr.Zero; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static IntPtr NextSibling(IntPtr instance)
    {
        try { var peer = From(instance); return ReturnOwned(peer?.QueryOwner?.QueryNextSemanticSibling(peer.SemanticId)); }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); return IntPtr.Zero; }
    }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static IntPtr QueryParent(IntPtr instance)
    {
        try
        {
            var peer = From(instance);
            var parent = ReturnOwned(peer?.QueryOwner?.QuerySemanticParent(peer.SemanticId));
            if (parent != IntPtr.Zero) return parent;
            // GTK's accessibility backend asks for a parent during widget unmap,
            // after the drawing tree may have already released this peer.
            var nativeParent = Gtk.Internal.Widget.GetParent(instance);
            return nativeParent == IntPtr.Zero ? IntPtr.Zero : GObject.Internal.Object.Ref(nativeParent);
        }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); return IntPtr.Zero; }
    }
    partial void Initialize() { }
}
