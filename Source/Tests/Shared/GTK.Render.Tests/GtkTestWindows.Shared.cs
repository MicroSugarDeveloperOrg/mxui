using MicroSugar.Mxui.GTK.Native;
using System.Runtime.InteropServices;
using System.Text;

namespace MicroSugar.Mxui.GTK.Native.Gtk
{
    internal sealed class CssProvider : IDisposable
    {
        internal readonly nint Handle = Abi.gtk_css_provider_new();
        internal unsafe void LoadFromData(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            nint error = 0;
            fixed (byte* p = bytes)
                if (Abi.gtk_css_provider_load_from_data(Handle, (nint)p, bytes.Length, (nint)(&error)) == 0)
                    throw new InvalidOperationException(Callbacks.TakeError(ref error));
        }
        public void Dispose() => Abi.g_object_unref(Handle);
    }
    internal sealed class Settings
    {
        internal static Settings Default { get; } = new();
        internal bool ApplicationPreferDarkTheme
        {
            get { using var state = new Native.Settings(); return state.PreferDark; }
            set { using var state = new Native.Settings(); state.PreferDark = value; }
        }
    }
    internal static class Main { internal static void DoEvent(global::Gdk.Event e) => gtk_main_do_event(e.Handle); }
}

namespace MicroSugar.Mxui.ContractTests.GtkInterop
{
    internal sealed class Adjustment(nint handle)
    {
        internal double Upper => gtk_adjustment_get_upper(handle);
        internal double PageSize => gtk_adjustment_get_page_size(handle);
        internal double Value
        {
            get => Abi.gtk_adjustment_get_value(handle);
            set => Abi.gtk_adjustment_set_value(handle, value);
        }
    }

    internal readonly unsafe struct CssInspection(nint context)
    {
        internal void AddProvider(N3.CssProvider css, uint priority) => Abi.gtk_style_context_add_provider(context, css.Handle, priority);
        internal double BackgroundAlpha(uint flags)
        {
            double* rgba = stackalloc double[4];
            gtk_style_context_get_background_color(context, flags, (nint)rgba);
            return rgba[3];
        }
        internal int BorderBottom(uint flags)
        {
            short* border = stackalloc short[4];
            gtk_style_context_get_border(context, flags, (nint)border);
            return border[3];
        }
        internal string[] ListClasses()
        {
            var result = new List<string>();
            var list = gtk_style_context_list_classes(context);
            try
            {
                for (var link = (nint*)list; link != null; link = (nint*)link[1])
                    result.Add(Marshal.PtrToStringUTF8(link[0])!);
            }
            finally { Abi.g_list_free(list); }
            return result.ToArray();
        }
    }
    internal static unsafe class Inspection
    {
        // Keep a single inspection lease per child until its native destroy.
        private static readonly Dictionary<nint,N3.Widget> Leases = new();
        internal static N3.Widget Inspect(nint handle)
        {
            if (MicroSugar.Mxui.GTK.GtkPeers.Find(handle) is { } host) return host;
            if (Leases.TryGetValue(handle, out var widget)) return widget;
            var child = N3.Widget.FromHandle(handle, NativeOwnership.Borrowed);
            Leases.Add(handle, child);
            child.Connect("destroy", () => { Leases.Remove(handle); child.Dispose(); }, e => Console.Error.WriteLine(e));
            return child;
        }
        extension(N3.Widget view)
        {
            internal N3.Widget Child => Inspect(Abi.gtk_bin_get_child(view.Handle));
            internal N3.Widget? Parent => Abi.gtk_widget_get_parent(view.Handle) is var h && h != 0 ? Inspect(h) : null;
            internal N3.Widget[] Children
            {
                get
                {
                    var widgets = new List<N3.Widget>();
                    N3.ContainerChildren.Visit(view.Handle, handle => widgets.Add(Inspect(handle)));
                    return widgets.ToArray();
                }
            }
            internal uint StateFlags => gtk_widget_get_state_flags(view.Handle);
            internal bool HasWindow { get => Abi.gtk_widget_get_has_window(view.Handle) != 0; set => Abi.gtk_widget_set_has_window(view.Handle, value ? 1 : 0); }
            internal bool Sensitive => Abi.gtk_widget_get_sensitive(view.Handle) != 0;
            internal bool CanFocus => Abi.gtk_widget_get_can_focus(view.Handle) != 0;
            internal int ScaleFactor => Abi.gtk_widget_get_scale_factor(view.Handle);
            internal Gdk.Window Window => new(Abi.gtk_widget_get_window(view.Handle));
            internal Gdk.Display Display => new(Abi.gtk_widget_get_display(view.Handle));
            internal Gdk.Window BinWindow => new(Abi.gtk_viewport_get_bin_window(view.Handle));
            internal Gdk.Window ViewWindow => new(Abi.gtk_viewport_get_view_window(view.Handle));
            internal bool TranslateCoordinates(N3.Widget target, int x,int y,out int left,out int top) =>
                N3.Allocation.Translate(view.Handle,target.Handle,x,y,out left,out top);
            internal bool ProcessEvent(Gdk.Event input) => gtk_widget_event(view.Handle,input.Handle) != 0;
            internal void Draw(MicroSugar.Mxui.GTK.Native.Cairo.Drawing.Context cr) => gtk_widget_draw(view.Handle, cr.Handle);
            internal void Move(N3.Widget child, int x,int y) => Abi.gtk_fixed_move(view.Handle,child.Handle,x,y);
            internal (int X,int Y,int Width,int Height) Clip
            {
                get
                {
                    int* rect = stackalloc int[4];
                    gtk_widget_get_clip(view.Handle,(nint)rect);
                    return (rect[0], rect[1], rect[2], rect[3]);
                }
            }
        }
        extension(N3.Window w)
        {
            internal bool AcceptFocus => gtk_window_get_accept_focus(w.Handle) != 0;
            internal bool FocusOnMap => Abi.gtk_window_get_focus_on_map(w.Handle) != 0;
            internal bool Decorated => Abi.gtk_window_get_decorated(w.Handle) != 0;
            internal bool Modal { get => Abi.gtk_window_get_modal(w.Handle) != 0; set => Abi.gtk_window_set_modal(w.Handle, value ? 1 : 0); }
            internal N3.Widget? Focus => gtk_window_get_focus(w.Handle) is var h && h != 0 ? Inspect(h) : null;
            internal void Present() => Abi.gtk_window_present(w.Handle);
        }
        extension(N3.ScrolledWindow scroller)
        {
            internal Adjustment Vadjustment => new(Abi.gtk_scrolled_window_get_vadjustment(scroller.Handle));
            internal N3.PolicyType HscrollbarPolicy
            {
                set { int y; gtk_scrolled_window_get_policy(scroller.Handle, 0, (nint)(&y)); scroller.SetPolicy((int)value, y); }
            }
            internal N3.PolicyType VscrollbarPolicy
            {
                set { int x; gtk_scrolled_window_get_policy(scroller.Handle, (nint)(&x), 0); scroller.SetPolicy(x, (int)value); }
            }
        }
    }
}
