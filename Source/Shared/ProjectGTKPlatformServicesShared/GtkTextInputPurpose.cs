using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.PlatformPreferences;

/// <summary>Standard TextInputContentType as the GTK input purpose (on-screen keyboard layout and IM behaviour). Shared by the
/// GTK3 and GTK4 bridges, whose bindings use the same member names; used by native entries and drawn surfaces.</summary>
internal static class GtkTextInputPurpose
{
    internal static Gtk.InputPurpose For(TextInputContentType type) => type switch
    {
        TextInputContentType.Alpha => Gtk.InputPurpose.Alpha,
        TextInputContentType.Digits => Gtk.InputPurpose.Digits,
        TextInputContentType.Pin => Gtk.InputPurpose.Pin,
        TextInputContentType.Number => Gtk.InputPurpose.Number,
        TextInputContentType.Email => Gtk.InputPurpose.Email,
        TextInputContentType.Url => Gtk.InputPurpose.Url,
        TextInputContentType.Name => Gtk.InputPurpose.Name,
        TextInputContentType.Password => Gtk.InputPurpose.Password,
        _ => Gtk.InputPurpose.FreeForm
    };
}
