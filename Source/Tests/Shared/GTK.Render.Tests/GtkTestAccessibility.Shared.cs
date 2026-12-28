using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Gtk
{
    internal sealed class Accessible(nint handle, bool owned = true) : IDisposable
    {
        internal nint Handle => handle;
        internal Widget Widget => Inspection.Inspect(gtk_accessible_get_widget(handle));
        internal Accessible RefAccessibleChild(int i) => new(atk_object_ref_accessible_child(handle,i));
        internal Accessible RefStateSet() => new(atk_object_ref_state_set(handle));
        internal bool ContainsState(Atk.StateType state) => atk_state_set_contains_state(handle,(int)state) != 0;
        internal string? Name => Marshal.PtrToStringUTF8(atk_object_get_name(handle));
        internal Atk.Role Role => (Atk.Role)atk_object_get_role(handle);
        public void Dispose() { if (owned) Abi.g_object_unref(handle); }
    }
}

namespace MicroSugar.Mxui.GTK.Native.Atk
{
    internal sealed class TextAdapter(nint handle)
    {
        internal static TextAdapter? GetObject(nint h,bool owned) =>
            Abi.g_type_check_instance_is_a(h,Abi.atk_text_get_type()) != 0 ? new(h) : null;
        static string? Read(nint p)
        {
            try { return Marshal.PtrToStringUTF8(p); }
            finally { Abi.g_free(p); }
        }
        internal string? GetText(int start,int end) => Read(atk_text_get_text(handle,start,end));
        internal unsafe string? GetStringAtOffset(int offset,TextGranularity granularity,out int start,out int end)
        {
            int a,b;
            var value = Read(atk_text_get_string_at_offset(handle,offset,(int)granularity,(nint)(&a),(nint)(&b)));
            start = a; end = b;
            return value;
        }
    }
    internal sealed class SelectionAdapter(nint handle)
    {
        internal static SelectionAdapter? GetObject(nint h,bool owned) =>
            Abi.g_type_check_instance_is_a(h,Abi.atk_selection_get_type()) != 0 ? new(h) : null;
        internal int SelectionCount => atk_selection_get_selection_count(handle);
        internal Gtk.Accessible RefSelection(int index) => new(atk_selection_ref_selection(handle,index));
    }
    internal sealed class EditableTextAdapter(nint handle)
    {
        internal static EditableTextAdapter? GetObject(nint h,bool owned) =>
            Abi.g_type_check_instance_is_a(h,Abi.atk_editable_text_get_type()) != 0 ? new(h) : null;
        internal string TextContents { set => atk_editable_text_set_text_contents(handle,value); }
    }
}
