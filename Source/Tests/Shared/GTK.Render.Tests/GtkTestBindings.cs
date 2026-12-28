global using Atk = MicroSugar.Mxui.GTK.Native.Atk;
global using Gtk = MicroSugar.Mxui.GTK.Native.Gtk;
global using N3 = MicroSugar.Mxui.GTK.Native.Gtk;
global using A3 = MicroSugar.Mxui.GTK.Native.Abi;
global using MicroSugar.Mxui.ContractTests.GtkInterop;
using MicroSugar.Mxui.GTK.Native;

namespace MicroSugar.Mxui.GTK.Native.Gtk
{
    internal static class Application
    {
        internal static void Init() => GtkThread.Initialize();
        internal static void Run() => Abi.gtk_main();
        internal static void Quit() => Abi.gtk_main_quit();
        internal static bool EventsPending() => Abi.gtk_events_pending() != 0;
        internal static bool RunIteration(bool blocking) => Abi.gtk_main_iteration_do(blocking ? 1 : 0) != 0;
    }
}

namespace GLib
{
    internal static class Idle { internal static uint Add(Func<bool> action) => MainLoop.Idle(action); }
    internal static class Timeout { internal static uint Add(uint interval, Func<bool> action) => MainLoop.Timeout(interval, action); }
    internal static class Source { internal static void Remove(uint id) => MainLoop.Remove(id); }
}

namespace MicroSugar.Mxui.ContractTests.GtkInterop
{
    internal static unsafe class WidgetInspection
    {
        extension(N3.Widget view)
        {
            internal N3.Accessible Accessible => new(Abi.gtk_widget_get_accessible(view.Handle), false);
            internal void Destroy() { if (view.LiveHandle is var h && h != 0) Abi.gtk_widget_destroy(h); }
            internal void Hide() => Abi.gtk_widget_hide(view.Handle);
            internal void Show() => Abi.gtk_widget_show(view.Handle);
            internal bool IsMapped => Abi.gtk_widget_get_mapped(view.Handle) != 0;
            internal bool IsRealized => Abi.gtk_widget_get_realized(view.Handle) != 0;
            internal bool Visible => Abi.gtk_widget_get_visible(view.Handle) != 0;
            internal void Add(N3.Widget child) => Abi.gtk_container_add(view.Handle, child.Handle);
            internal void Remove(N3.Widget child) => Abi.gtk_container_remove(view.Handle, child.Handle);
            internal void QueueDraw() => Abi.gtk_widget_queue_draw(view.Handle);
            internal void GrabFocus() => Abi.gtk_widget_grab_focus(view.Handle);
            internal CssInspection StyleContext => new(Abi.gtk_widget_get_style_context(view.Handle));
            internal (int X, int Y, int Width, int Height) Allocation => N3.Allocation.Bounds(view.Handle);
            internal void Put(N3.Widget child, int x, int y) => Abi.gtk_fixed_put(view.Handle, child.Handle, x, y);
        }
        extension(N3.Window window)
        {
            internal void Close() => Abi.gtk_window_close(window.Handle);
            internal void Move(int x,int y) => Abi.gtk_window_move(window.Handle,x,y);
            internal void Resize(int w,int h) => Abi.gtk_window_resize(window.Handle,w,h);
            internal void Maximize() => Abi.gtk_window_maximize(window.Handle);
            internal void Unmaximize() => Abi.gtk_window_unmaximize(window.Handle);
            internal void SetPosition(N3.WindowPosition pos) => Abi.gtk_window_set_position(window.Handle,(int)pos);
            internal void GetPosition(out int x,out int y)
            {
                int a,b; Abi.gtk_window_get_position(window.Handle,(IntPtr)(&a),(IntPtr)(&b)); x=a; y=b;
            }
            internal void GetSize(out int width,out int height)
            {
                int a,b; Abi.gtk_window_get_size(window.Handle,(IntPtr)(&a),(IntPtr)(&b)); width=a; height=b;
            }
        }
    }
}
