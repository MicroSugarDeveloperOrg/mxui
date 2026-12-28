using System;

namespace MicroSugar.Mxui.GTK.Native.Cairo
{
    /// <summary>Borrowed cairo_t. Its owner invalidates it at the end of the render callback.</summary>
    public sealed class Context
    {
        private IntPtr handle;
        internal Context(IntPtr handle) => this.handle = handle;
        internal void Invalidate() => handle = IntPtr.Zero;
        public IntPtr Handle => handle != IntPtr.Zero ? handle : throw new ObjectDisposedException(nameof(Context));
    }
}

namespace MicroSugar.Mxui.GTK.Native.Gtk
{
    // GDK owns the context and its framebuffer. No retained context across unrealize.
    internal static class GlArea
    {
        internal static void Configure(IntPtr area, bool depth, bool alpha)
        {
            Abi.gtk_gl_area_set_auto_render(area, 0);
            Abi.gtk_gl_area_set_has_depth_buffer(area, depth ? 1 : 0);
            Abi.gtk_gl_area_set_has_alpha(area, alpha ? 1 : 0);
            Abi.gtk_gl_area_set_use_es(area, 0);
            Abi.gtk_gl_area_set_required_version(area, 3, 3);
        }

        internal static bool MakeCurrent(IntPtr area)
        {
            Abi.gtk_gl_area_make_current(area);
            return Abi.gtk_gl_area_get_error(area) == IntPtr.Zero;
        }
    }
}
