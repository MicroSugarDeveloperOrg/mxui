namespace MicroSugar.Mxui.GTK.Native.Gtk;

/// <summary>GTK3 fixed-position container used by the canvas handler.</summary>
public sealed class Fixed : Widget
{
    public Fixed() : base(Create(Abi.gtk_fixed_new), NativeOwnership.Transfer) { }
}
