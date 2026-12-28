using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [ClassInitialize]
    public static void InitializeNativeModules(TestContext _) => Gtk.Module.Initialize();

    static partial void InitializeToolkit()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
    }
    static partial void ShowWindow(Gtk.Window window) => window.Present();
    static partial void HideWindow(Gtk.Window window) => window.SetVisible(false);
    static partial void ClickNavigation(RenderSampleGalleryWindow shell, int index)
        => NavigationSignal.Emit(((Gtk.Button)shell.CategoryNavigation.Children[index].Handler!.PlatformView!.View!).Handle.DangerousGetHandle(), "clicked");
    static partial void Pump()
    {
        for (var i = 0; i < 100 && GLib.MainContext.Default().Pending(); i++) GLib.MainContext.Default().Iteration(false);
    }
    static partial void NativePointerClick(IRenderSurfaceHost host, Gtk.Window window, Point point)
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Native GTK4 Win32 pointer injection requires Windows.");
        var widget = (Gtk.Widget)host.PlatformView.View!;
        Assert.IsTrue(ComputeBounds(widget.Handle.DangerousGetHandle(), window.Handle.DangerousGetHandle(), out var bounds));
        var hwnd = SurfaceHandle(window.GetNative()!.GetSurface()!.Handle.DangerousGetHandle());
        NativeTransform(window.Handle.DangerousGetHandle(), out var offsetX, out var offsetY);
        var scale = widget.GetScaleFactor();
        var dip = MicroSugar.Mxui.GTK4.GtkViewLayout.GetLogicalToGtkScale(widget);
        var x = checked((int)Math.Round((bounds.X + point.X * dip + offsetX) * scale));
        var y = checked((int)Math.Round((bounds.Y + point.Y * dip + offsetY) * scale));
        var coordinates = (nint)((y << 16) | (x & 0xffff));
        var screen = new NativePoint { X = x, Y = y };
        Assert.IsTrue(ClientToScreen(hwnd, ref screen));
        var display = window.GetDisplay().Handle.DangerousGetHandle();
        var translated = 0;
        MessageFilter filter = (_, message, _, _) =>
        {
            var native = Marshal.PtrToStructure<NativeMessage>(message);
            if (native.Window == hwnd && native.LParam == coordinates && native.Message is 0x0200 or 0x0201 or 0x0202)
            {
                // Posted messages otherwise inherit the unrelated desktop pointer
                // position. Keep GDK's crossing/capture coordinates consistent with
                // our test-only HWND without moving the user's real pointer.
                native.Position = screen;
                Marshal.StructureToPtr(native, message, false);
                translated++;
            }
            return 0; // GDK performs its normal native event translation.
        };
        // Submit one click without a pause that lets WM_MOUSELEAVE clear GTK pointer focus.
        AddFilter(display, filter, 0);
        try
        {
            Assert.IsTrue(PostMessage(hwnd, 0x0200, 0, coordinates));
            Assert.IsTrue(PostMessage(hwnd, 0x0201, 1, coordinates));
            Assert.IsTrue(PostMessage(hwnd, 0x0202, 0, coordinates)); Settle();
            Assert.IsTrue(translated >= 3, "GDK must translate the test HWND's native pointer messages.");
        }
        finally { RemoveFilter(display, filter, 0); GC.KeepAlive(filter); }
    }
    private static partial long Snapshot(IRenderSurfaceHost host, Gtk.Window window)
    {
        // Render GTK's actual widget snapshot, including its cached GLArea texture.
        // This readback is restricted to the test; production presentation stays GPU.
        var widget = (Gtk.Widget)host.PlatformView.View!;
        var paintable = NewPaintable(widget.Handle.DangerousGetHandle());
        nint snapshot = 0;
        nint node = 0, texture = 0;
        try
        {
            // A GL frame callback can complete before GTK publishes its cached
            // widget snapshot. Wait for that actual node without forcing Draw,
            // changing layout or replacing the native pixel assertion.
            var readiness = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                snapshot = NewSnapshot();
                PaintableSnapshot(paintable, snapshot, widget.GetWidth(), widget.GetHeight());
                node = SnapshotNode(snapshot); snapshot = 0;
                if (node != 0) break;
                Pump(); System.Threading.Thread.Sleep(1);
            } while (readiness.ElapsedMilliseconds < 2000);
            Assert.AreNotEqual(nint.Zero, node, $"GTK did not publish a snapshot for {widget.GetWidth()}x{widget.GetHeight()} within 2 seconds.");
            var renderer = NativeRenderer(window.Handle.DangerousGetHandle());
            texture = RenderTexture(renderer, node, 0);
            Assert.AreNotEqual(nint.Zero, texture);
            var width = TextureWidth(texture); var height = TextureHeight(texture);
            var pixels = new byte[checked(width * height * 4)];
            DownloadTexture(texture, pixels, checked((nuint)width * 4));
            long hash = 17;
            for (var y = 0; y < height; y += 4)
                for (var x = 0; x < width * 4; x += 4)
                    hash = unchecked(hash * 31 + pixels[y * width * 4 + x]);
            return hash;
        }
        finally
        {
            if (texture != 0) Unref(texture);
            if (node != 0) UnrefNode(node);
            if (snapshot != 0) Unref(snapshot);
            Unref(paintable);
        }
    }
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public float X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct NativeMessage
    {
        public nint Window;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public NativePoint Position;
        public uint Private;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int MessageFilter(nint display, nint message, nint returnValue, nint data);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_display_add_filter", CallingConvention = CallingConvention.Cdecl)] static extern void AddFilter(nint display, MessageFilter filter, nint data);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_display_remove_filter", CallingConvention = CallingConvention.Cdecl)] static extern void RemoveFilter(nint display, MessageFilter filter, nint data);
    private static class NavigationSignal
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate void EmitSignal(nint button, [MarshalAs(UnmanagedType.LPUTF8Str)] string signal);

        private static readonly nint Library = NativeLibrary.Load(OperatingSystem.IsWindows()
            ? "libgobject-2.0-0.dll" : OperatingSystem.IsMacOS() ? "libgobject-2.0.0.dylib" : "libgobject-2.0.so.0");
        internal static readonly EmitSignal Emit = Marshal.GetDelegateForFunctionPointer<EmitSignal>(
            NativeLibrary.GetExport(Library, "g_signal_emit_by_name"));
    }
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_object_unref", CallingConvention = CallingConvention.Cdecl)] static extern void Unref(nint obj);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_widget_compute_bounds", CallingConvention = CallingConvention.Cdecl)] static extern bool ComputeBounds(nint widget, nint target, out Bounds bounds);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_win32_surface_get_handle", CallingConvention = CallingConvention.Cdecl)] static extern nint SurfaceHandle(nint surface);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_native_get_surface_transform", CallingConvention = CallingConvention.Cdecl)] static extern void NativeTransform(nint native, out double x, out double y);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint hwnd, ref NativePoint point);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostMessage(nint hwnd, uint message, nuint wparam, nint lparam);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_widget_paintable_new", CallingConvention = CallingConvention.Cdecl)] static extern nint NewPaintable(nint widget);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_snapshot_new", CallingConvention = CallingConvention.Cdecl)] static extern nint NewSnapshot();
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_paintable_snapshot", CallingConvention = CallingConvention.Cdecl)] static extern void PaintableSnapshot(nint paintable, nint snapshot, double width, double height);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_snapshot_free_to_node", CallingConvention = CallingConvention.Cdecl)] static extern nint SnapshotNode(nint snapshot);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gtk_native_get_renderer", CallingConvention = CallingConvention.Cdecl)] static extern nint NativeRenderer(nint native);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gsk_renderer_render_texture", CallingConvention = CallingConvention.Cdecl)] static extern nint RenderTexture(nint renderer, nint node, nint bounds);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gsk_render_node_unref", CallingConvention = CallingConvention.Cdecl)] static extern void UnrefNode(nint node);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_texture_get_width", CallingConvention = CallingConvention.Cdecl)] static extern int TextureWidth(nint texture);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_texture_get_height", CallingConvention = CallingConvention.Cdecl)] static extern int TextureHeight(nint texture);
    [DllImport("libgtk-4-1.dll", EntryPoint = "gdk_texture_download", CallingConvention = CallingConvention.Cdecl)] static extern void DownloadTexture(nint texture, byte[] pixels, nuint stride);
}
