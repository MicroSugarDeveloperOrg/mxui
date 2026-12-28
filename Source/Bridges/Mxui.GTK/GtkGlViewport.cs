using System;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK.Native;
using MicroSugar.Mxui.GTK.Native.Gdk;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.GTK;

// Both 3D backends present into the same kind of GDK-owned GLArea.
/// <summary>Owns a GTK3 GL area and its lifecycle, drawing and pointer callbacks on the GTK thread.</summary>
public sealed class GtkGlViewport : IDisposable
{
    private readonly Native.Gtk.Widget widget;
    private readonly WidgetSignal[] lifecycle;
    private readonly EventSignal[] pointer;
    private readonly Native.Gtk.RenderSignal render;

    /// <summary>Owns a GTK3 GL area and its lifecycle, drawing and pointer callbacks on the GTK thread.</summary>
    public GtkGlViewport(bool depth, bool alpha, Action realize, Action unrealize, Action changed,
        Action allocated, Action draw, Action<double, double, PointerPhase> mouse)
    {
        GtkThread.Initialize();
        widget = Native.Gtk.Widget.FromHandle(Abi.gtk_gl_area_new(), NativeOwnership.Transfer);
        try
        {
            Native.Gtk.GlArea.Configure(Handle, depth, alpha);
            lifecycle = new[]
            {
                new WidgetSignal(Handle, "realize", realize),
                new WidgetSignal(Handle, "unrealize", unrealize),
                new WidgetSignal(Handle, "map", changed),
                new WidgetSignal(Handle, "unmap", changed),
                new WidgetSignal(Handle, _ => allocated())
            };
            render = new Native.Gtk.RenderSignal(Handle, draw);
            // GDK_BUTTON_PRESS_MASK | GDK_BUTTON_RELEASE_MASK | GDK_POINTER_MOTION_MASK
            Abi.gtk_widget_add_events(Handle, (1 << 8) | (1 << 9) | (1 << 2));
            pointer = new[]
            {
                new EventSignal(Handle, "button-press-event", e => Dispatch(e, PointerPhase.Pressed)),
                new EventSignal(Handle, "button-release-event", e => Dispatch(e, PointerPhase.Released)),
                new EventSignal(Handle, "motion-notify-event", e => Dispatch(e, PointerPhase.Moved))
            };
        }
        catch
        {
            widget.Dispose();
            throw;
        }

        bool Dispatch(IntPtr value, PointerPhase phase)
        {
            var e = new PointerEvent(value);
            if (phase != PointerPhase.Moved && e.Button != 1) return false;
            mouse(e.X, e.Y, phase);
            return phase != PointerPhase.Moved;
        }
    }

    /// <summary>Reports a GDK context creation error on the current area.</summary>
    public bool HasContextError => Abi.gtk_gl_area_get_error(Handle) != IntPtr.Zero;
    /// <summary>Makes this realized area current and returns whether the context is usable.</summary>
    public bool MakeCurrent() => Native.Gtk.GlArea.MakeCurrent(Handle);
    /// <summary>Requests a GTK render callback for this area.</summary>
    public void QueueRender() => Abi.gtk_gl_area_queue_render(Handle);
    /// <summary>Queues an action on the GTK main loop without calling it inline.</summary>
    public static void Post(Action action) => Native.MainLoop.Timeout(0, () => { action(); return false; });

    internal IntPtr Handle => widget.Handle;
    /// <summary>Wraps this area for native hosting with the supplied teardown callback.</summary>
    public IPlatformView Platform(Action dispose) => new PlatformView<Native.Gtk.Widget>(widget, Handle, dispose);
    /// <summary>Gets GTK units per logical unit.</summary>
    public double LogicalScale => GtkViewLayout.GetLogicalToGtkScale(widget);
    /// <summary>Gets device pixels per GTK unit.</summary>
    public double DeviceScale => GtkViewLayout.GetGtkToDeviceScale(widget);
    /// <summary>Applies the logical viewport rectangle on the GTK thread.</summary>
    public void ApplyFrame(Rect rect) => GtkViewLayout.ApplyFrame(widget, rect);
    /// <summary>Gets the allocated width and height in GTK units.</summary>
    public (int Width, int Height) Allocation => Native.Gtk.Allocation.Size(Handle);
    /// <summary>Reports whether the viewport is mapped.</summary>
    public bool IsMapped => Abi.gtk_widget_get_mapped(Handle) != 0;
    /// <summary>Reports whether GTK has created native resources for the viewport.</summary>
    public bool IsRealized => Abi.gtk_widget_get_realized(Handle) != 0;

    /// <summary>Requests keyboard focus and reports whether GTK granted it.</summary>
    public bool RequestFocus()
    {
        Abi.gtk_widget_grab_focus(Handle);
        return Abi.gtk_widget_has_focus(Handle) != 0;
    }

    /// <summary>Disconnects all viewport callbacks before host teardown.</summary>
    public void Disconnect()
    {
        foreach (var signal in lifecycle) signal.Disconnect(Handle);
        render.Disconnect(Handle);
        foreach (var signal in pointer) signal.Disconnect(Handle);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            // GDK 3.24 on Windows may recursively unref the current GL context
            // during window destruction. Detach only our context while the area
            // still owns it, before GTK releases its reference on unrealize.
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) && IsRealized)
            {
                var context = Abi.gtk_gl_area_get_context(Handle);
                if (context != IntPtr.Zero && context == Abi.gdk_gl_context_get_current())
                    Abi.gdk_gl_context_clear_current();
            }
            Abi.gtk_widget_destroy(Handle);
        }
        finally
        {
            widget.Dispose();
        }
    }
}
