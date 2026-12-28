using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gtk;
using Atk = MicroSugar.Mxui.GTK.Native.Atk;

internal static unsafe partial class Program
{
    [LibraryImport("libatk-1.0.so.0")] private static partial int atk_object_get_n_accessible_children(IntPtr obj);
    [LibraryImport("libatk-1.0.so.0")] private static partial IntPtr atk_object_ref_accessible_child(IntPtr obj, int i);
    [LibraryImport("libatk-1.0.so.0")] private static partial int atk_action_do_action(IntPtr obj, int i);
    [LibraryImport("libatk-1.0.so.0")] private static partial IntPtr atk_action_get_name(IntPtr obj, int i);

    private sealed class RootPeer(Atk.Object child) : Atk.Object(true)
    {
        protected override int OnGetNChildren() => 1;
        protected override Atk.Object OnRefChild(int index) => index == 0 ? child : null!;
    }

    private sealed class ButtonPeer : Atk.Object, Atk.IAction, Atk.IComponent
    {
        internal int Clicks;
        protected override int OnGetNChildren() => 0;
        protected override Atk.Object OnRefChild(int index) => null!;
        public int NActions => 1;
        public bool DoAction(int i) { if (i != 0) return false; Clicks++; return true; }
        public string GetName(int i) => "点击";
        public string GetDescription(int i) => "";
        public string GetKeybinding(int i) => "";
        public string GetLocalizedName(int i) => GetName(i);
        public bool Contains(int x, int y, Atk.CoordType coords) => true;
        public Atk.Object RefAccessibleAtPoint(int x, int y, Atk.CoordType coords) => this;
        public void GetExtents(out int x, out int y, out int width, out int height, Atk.CoordType coords)
            => (x, y, width, height) = (1, 2, 100, 30);
        public bool GrabFocus() => true;
        public Atk.Layer Layer => Atk.Layer.Widget;
        public int MdiZorder => 0;
        public double Alpha => 1;
    }

    private static void AccessibleSurface()
    {
        foreach (var gl in new[] { false, true })
        {
            using var area = new SurfaceWidget(gl);
            using var child = new ButtonPeer();
            using var root = new RootPeer(child);
            area.Accessible = () => root.Handle;
            Abi.gtk_accessible_set_widget(root.Handle, area.Handle);
            var accessible = Abi.gtk_widget_get_accessible(area.Handle);
            Check(accessible == root.Handle && atk_object_get_n_accessible_children(accessible) == 1, "ATK root");
            var held = atk_object_ref_accessible_child(accessible, 0);
            Check(held == child.Handle, "ATK child");
            try
            {
                Check(Utf8.Read(atk_action_get_name(held, 0)) == "点击", "ATK name");
                Check(atk_action_do_action(held, 0) != 0 && child.Clicks == 1, "ATK action");
                child.Dispose();
                Check(atk_action_do_action(held, 0) == 0 && child.Clicks == 1, "detached ATK child");
            }
            finally { Abi.g_object_unref(held); }
            area.Detach();
            Console.WriteLine($"ATK GL={gl} native root, child, action, detach OK");
        }
    }
}
