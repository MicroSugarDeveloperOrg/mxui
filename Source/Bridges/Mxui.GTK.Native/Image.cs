using System;

namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>A GTK3 image widget. GTK retains its own reference to the displayed pixbuf.</summary>
public sealed class Image : Widget
{
    public Image() : base(Create(Abi.gtk_image_new), NativeOwnership.Transfer) { }
    internal void Clear() => Abi.gtk_image_clear(Handle);
    internal Pixbuf Pixbuf { set => Abi.gtk_image_set_from_pixbuf(Handle, value.Handle); }
}
